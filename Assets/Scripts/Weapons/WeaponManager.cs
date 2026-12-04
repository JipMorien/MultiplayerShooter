using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Your weapons: switching, shooting, reloading and the effects.
// The host decides whether a shot hits (NetworkWeapon); this side only aims,
// counts ammo and shows the effects. Aiming down sights and the weapon
// animations are in WeaponAim.
public class WeaponManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform weaponModelParent;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private LineRenderer tracer;
    [SerializeField] private WeaponRecoil weaponRecoil;
    [SerializeField] private ParticleSystem muzzleFlash;
    [SerializeField] private AudioSource weaponAudioSource;
    [SerializeField] private AudioClip gunshotSound;

    [Header("Loadout")]
    [SerializeField] private KitData activeKit;

    private KitData pendingKit;

    [Header("Weapons")]
    [SerializeField] private WeaponSlot[] weaponSlots;

    private WeaponSlot currentSlot;
    private WeaponData weaponData;

    [Header("Tracer")]
    [SerializeField] private float tracerDuration = 0.08f;

    private int currentAmmo;
    private int reserveAmmo;

    private float nextFireTime;
    private bool isReloading;
    private float reloadStartTime;
    private Coroutine reloadRoutine;

    // For other players the weapon is put in the soldier's hands.
    public Transform WeaponModelParent => weaponModelParent;
    public GameObject CurrentModel => currentSlot != null ? currentSlot.model : null;
    public WeaponData CurrentWeapon => weaponData;

    // For NetworkWeapon: which kit and weapon you are holding.
    public KitData ActiveKit => activeKit;
    public KitData PendingKit => pendingKit;
    public int CurrentSlotIndex => currentSlotIndex;

    private int currentSlotIndex;

    public int CurrentAmmo => currentAmmo;
    public int ReserveAmmo => reserveAmmo;

    // For the reload animation (WeaponAim): 0 at the start, 1 when done.
    public bool IsReloading => isReloading;
    public float ReloadProgress =>
        isReloading && weaponData != null && weaponData.reloadTime > 0f
            ? Mathf.Clamp01((Time.time - reloadStartTime) / weaponData.reloadTime)
            : 0f;

    private NetworkWeapon networkWeapon;
    private CameraFeel cameraFeel;
    private PlayerMovement movement;
    private WeaponAim aim;

    // Like in CoD: shooting stops a sprint, and the first shot comes a moment later.
    private const float SprintToFireTime = 0.12f;
    private const float SprintBlockAfterShot = 0.35f;

    // Moving and jumping make hip fire less accurate.
    private const float MovingSpreadBonus = 0.6f;
    private const float AirborneSpreadBonus = 1f;

    // The "Muzzle" point on the barrel of the current weapon.
    private Transform currentMuzzle;

    // For first-shot accuracy while aiming.
    private const float FirstShotDelay = 0.3f;
    private float lastShotTime = -10f;

    private void Awake()
    {
        networkWeapon = GetComponentInParent<NetworkWeapon>();
        cameraFeel = playerCamera.GetComponent<CameraFeel>();
        movement = GetComponentInParent<PlayerMovement>();

        aim = GetComponent<WeaponAim>();

        if (aim == null)
            aim = gameObject.AddComponent<WeaponAim>();

        aim.Init(this, weaponModelParent != null ? weaponModelParent.parent : null, playerCamera, movement);

        ApplyKit(activeKit);

        if (tracer != null)
        {
            tracer.enabled = false;
        }
    }

    public void SelectKit(KitData newKit)
    {
        if (newKit == null)
            return;

        pendingKit = newKit;

        Debug.Log(
            "Selected kit for next respawn: " +
            newKit.kitName
        );
    }

    // A full kit on every respawn: the newly chosen kit,
    // or otherwise the same kit again with full ammo.
    public void ApplyPendingKit()
    {
        if (pendingKit != null)
        {
            activeKit = pendingKit;
            pendingKit = null;
        }

        ApplyKit(activeKit);
    }

    // For other players: show the weapon the owner is holding.
    public void ShowLoadout(KitData kit, int slot)
    {
        if (kit != activeKit)
        {
            activeKit = kit;
            ApplyKit(kit);
        }

        if (slot != currentSlotIndex)
        {
            EquipWeapon(slot);
        }
    }

    private void ApplyKit(KitData kit)
    {
        if (kit == null)
            return;

        // A reload that was still running when you died must not finish.
        if (reloadRoutine != null)
        {
            StopCoroutine(reloadRoutine);
            reloadRoutine = null;
        }

        isReloading = false;

        if (weaponSlots == null || weaponSlots.Length < 2)
            return;

        // Remove old weapon models from the RecoilPivot
        foreach (Transform child in weaponModelParent)
        {
            Destroy(child.gameObject);
        }

        // Set the data
        weaponSlots[0].data = kit.mainWeapon;
        weaponSlots[1].data = kit.secondaryWeapon;

        // Create new models
        weaponSlots[0].model = CreateWeaponModel(kit.mainWeaponModel);
        weaponSlots[1].model = CreateWeaponModel(kit.secondaryWeaponModel);

        // Initialise ammo and hide the models
        foreach (WeaponSlot slot in weaponSlots)
        {
            slot.Initialize();

            if (slot.model != null)
            {
                slot.model.SetActive(false);
            }
        }

        currentSlot = null;

        // Always start with the main weapon
        EquipWeapon(0);
    }

    private GameObject CreateWeaponModel(GameObject prefab)
    {
        if (prefab == null || weaponModelParent == null)
            return null;

        return Instantiate(prefab, weaponModelParent);
    }

    private void EquipWeapon(int index)
    {
        if (index < 0 || index >= weaponSlots.Length)
            return;

        WeaponSlot newSlot = weaponSlots[index];

        if (newSlot == null || newSlot.data == null)
            return;

        SaveCurrentAmmo();

        if (currentSlot != null &&
            currentSlot.model != null)
        {
            currentSlot.model.SetActive(false);
        }

        currentSlot = newSlot;
        currentSlotIndex = index;
        weaponData = currentSlot.data;

        currentAmmo = currentSlot.currentAmmo;
        reserveAmmo = currentSlot.reserveAmmo;

        currentMuzzle = null;

        if (currentSlot.model != null)
        {
            currentSlot.model.SetActive(true);
            currentMuzzle = currentSlot.model.transform.Find("Muzzle");
        }

        SyncMuzzlePoint();
    }

    private void SaveCurrentAmmo()
    {
        if (currentSlot == null)
            return;

        currentSlot.currentAmmo = currentAmmo;
        currentSlot.reserveAmmo = reserveAmmo;
    }

    private void Update()
    {
        if (Mouse.current == null ||
            Keyboard.current == null)
        {
            return;
        }

        if (isReloading)
            return;

        if (Keyboard.current.digit1Key.wasPressedThisFrame)
        {
            EquipWeapon(0);
        }

        if (Keyboard.current.digit2Key.wasPressedThisFrame)
        {
            EquipWeapon(1);
        }

        if (Keyboard.current.rKey.wasPressedThisFrame)
        {
            StartReload();
            return;
        }

        if (weaponData == null)
            return;

        bool wantsToShoot = weaponData.automatic
            ? Mouse.current.leftButton.isPressed
            : Mouse.current.leftButton.wasPressedThisFrame;

        if (wantsToShoot && movement != null && movement.IsSprinting)
        {
            movement.BlockSprint(SprintBlockAfterShot);
            nextFireTime = Mathf.Max(nextFireTime, Time.time + SprintToFireTime);
        }
        else if (wantsToShoot && movement != null)
        {
            // Keep the sprint off while you keep shooting.
            movement.BlockSprint(SprintBlockAfterShot);
        }

        if (wantsToShoot &&
            Time.time >= nextFireTime)
        {
            Shoot();
        }
    }

    // How wide the cone of this shot is: accurate when aiming, worse when
    // shooting from the hip while moving or jumping.
    private float CurrentSpread()
    {
        float hip = weaponData.hipSpread;

        if (movement != null)
        {
            float moving = Mathf.Clamp01(movement.HorizontalSpeed / Mathf.Max(0.1f, movement.SprintingSpeed));
            hip *= 1f + moving * MovingSpreadBonus;

            if (!movement.IsGrounded)
                hip *= 1f + AirborneSpreadBonus;
        }

        float aimed = aim != null ? aim.AimAmount : 0f;

        // The first shot while fully aimed goes exactly where the sights point;
        // the ADS spread only counts during a burst.
        if (aimed > 0.95f && Time.time - lastShotTime > FirstShotDelay)
            return 0f;

        return Mathf.Lerp(hip, weaponData.adsSpread, aimed);
    }

    private void Shoot()
    {
        if (weaponData == null)
            return;

        if (currentAmmo <= 0)
        {
            StartReload();
            return;
        }

        currentAmmo--;
        SaveCurrentAmmo();

        if (weaponRecoil != null)
        {
            weaponRecoil.Recoil();
        }

        int pellets = Mathf.Max(1, weaponData.pellets);

        // Heavier weapons kick harder (a shotgun counts all its pellets).
        if (cameraFeel != null)
        {
            float aimed = aim != null ? aim.AimAmount : 0f;
            float kick = Mathf.Clamp(weaponData.damage * pellets * 0.04f, 0.4f, 3f);
            cameraFeel.Kick(kick * Mathf.Lerp(1f, 0.6f, aimed));
        }

        nextFireTime = Time.time + 1f / weaponData.fireRate;

        Vector3 origin = playerCamera.transform.position;
        Vector3 direction = Ballistics.ApplySpread(playerCamera.transform.forward, CurrentSpread());
        lastShotTime = Time.time;
        int seed = Random.Range(0, int.MaxValue);

        // Local raycasts are for the tracers and the hit reaction (shown right
        // away); the host does the real hits with the same pellet directions (same seed).
        Vector3[] endPoints = new Vector3[pellets];
        Health predictedTarget = null;
        Vector3 predictedPoint = Vector3.zero;
        bool predictedHead = false;

        for (int i = 0; i < pellets; i++)
        {
            Vector3 pelletDirection = Ballistics.PelletDirection(
                direction, seed, i, pellets, weaponData.pelletSpread);

            if (!Ballistics.Trace(origin, pelletDirection, weaponData.range, transform.root, out RaycastHit hit))
            {
                endPoints[i] = origin + pelletDirection * weaponData.range;
                continue;
            }

            endPoints[i] = hit.point;

            Health target = hit.collider.GetComponentInParent<Health>();

            if (target == null || target.IsDead)
                continue;

            // Just respawned: no damage, so no reaction either.
            NetworkPlayer victim = target.GetComponent<NetworkPlayer>();

            if (victim != null && victim.IsSpawnProtected)
                continue;

            if (predictedTarget == null)
            {
                predictedTarget = target;
                predictedPoint = hit.point;
            }

            if (target == predictedTarget && Ballistics.IsHeadshot(hit))
                predictedHead = true;
        }

        if (predictedTarget != null)
            HitEffects.Play(predictedTarget, predictedPoint, direction, predictedHead);

        // The host decides whether the shot hits, and looks up
        // this weapon's damage and range itself.
        networkWeapon.RequestShot(origin, direction, seed, activeKit, currentSlotIndex);

        PlayShotEffects(endPoints);
    }

    // Flash and tracer start at the barrel of the weapon you are holding,
    // even when recoil briefly pushes the weapon back.
    private void LateUpdate()
    {
        SyncMuzzlePoint();
    }

    private void SyncMuzzlePoint()
    {
        if (currentMuzzle != null && muzzlePoint != null)
        {
            muzzlePoint.position = currentMuzzle.position;
        }
    }

    // Also called through NetworkWeapon, so you see other players shoot.
    public void PlayShotEffects(Vector3[] endPoints)
    {
        SyncMuzzlePoint();

        if (muzzleFlash != null)
        {
            muzzleFlash.Play();
        }

        if (weaponAudioSource != null && gunshotSound != null)
        {
            weaponAudioSource.PlayOneShot(gunshotSound);
        }

        if (tracer == null || muzzlePoint == null || endPoints == null)
            return;

        for (int i = 0; i < endPoints.Length; i++)
        {
            // The first tracer is the one from the prefab, the others (shotgun) are copies.
            LineRenderer line = i == 0
                ? tracer
                : Instantiate(tracer, tracer.transform.parent);

            StartCoroutine(ShowTracer(line, muzzlePoint.position, endPoints[i], i > 0));
        }
    }

    private void StartReload()
    {
        if (weaponData == null)
            return;

        if (isReloading)
            return;

        if (currentAmmo >= weaponData.magazineSize)
            return;

        if (reserveAmmo <= 0)
            return;

        reloadRoutine = StartCoroutine(Reload());
    }

    private IEnumerator Reload()
    {
        isReloading = true;
        reloadStartTime = Time.time;

        yield return new WaitForSeconds(weaponData.reloadTime);

        int ammoNeeded = weaponData.magazineSize - currentAmmo;
        int ammoToLoad = Mathf.Min(ammoNeeded, reserveAmmo);

        currentAmmo += ammoToLoad;
        reserveAmmo -= ammoToLoad;

        SaveCurrentAmmo();

        isReloading = false;
        reloadRoutine = null;
    }

    private IEnumerator ShowTracer(LineRenderer line, Vector3 startPoint, Vector3 endPoint, bool destroyAfter)
    {
        line.enabled = true;
        line.SetPosition(0, startPoint);
        line.SetPosition(1, endPoint);

        yield return new WaitForSeconds(tracerDuration);

        if (destroyAfter)
            Destroy(line.gameObject);
        else
            line.enabled = false;
    }
}
