using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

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
    private Coroutine reloadRoutine;

    // For other players the weapon is put in the soldier's hands.
    public Transform WeaponModelParent => weaponModelParent;
    public GameObject CurrentModel => currentSlot != null ? currentSlot.model : null;

    // For NetworkWeapon: which kit and weapon you are holding.
    public KitData ActiveKit => activeKit;
    public KitData PendingKit => pendingKit;
    public int CurrentSlotIndex => currentSlotIndex;

    private int currentSlotIndex;

    public int CurrentAmmo => currentAmmo;
    public int ReserveAmmo => reserveAmmo;

    private NetworkWeapon networkWeapon;
    private CameraFeel cameraFeel;
    private PlayerMovement movement;

    // Like in CoD: shooting stops a sprint, and the first shot comes a moment later.
    private const float SprintToFireTime = 0.12f;
    private const float SprintBlockAfterShot = 0.35f;

    // The "Muzzle" point on the barrel of the current weapon.
    private Transform currentMuzzle;

    private void Awake()
    {
        networkWeapon = GetComponentInParent<NetworkWeapon>();
        cameraFeel = playerCamera.GetComponent<CameraFeel>();
        movement = GetComponentInParent<PlayerMovement>();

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

        GameObject model = Instantiate(
            prefab,
            weaponModelParent
        );

        return model;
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

        Debug.Log(
            "Equipped: " +
            weaponData.weaponName
        );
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

        bool wantsToShoot;

        if (weaponData.automatic)
        {
            wantsToShoot =
                Mouse.current.leftButton.isPressed;
        }
        else
        {
            wantsToShoot =
                Mouse.current.leftButton.wasPressedThisFrame;
        }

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

        // Heavier weapons kick harder.
        if (cameraFeel != null)
        {
            cameraFeel.Kick(
                Mathf.Clamp(weaponData.damage * 0.04f, 0.4f, 3f)
            );
        }

        nextFireTime =
            Time.time +
            (1f / weaponData.fireRate);

        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        Vector3 endPoint =
            ray.origin +
            ray.direction * weaponData.range;

        if (Physics.Raycast(
                ray,
                out RaycastHit hit,
                weaponData.range))
        {
            // The local raycast is only for the tracer.
            endPoint = hit.point;
        }

        // The host decides whether the shot hits, and looks up
        // this weapon's damage and range itself.
        networkWeapon.RequestShot(
            ray.origin,
            ray.direction,
            activeKit,
            currentSlotIndex
        );

        PlayShotEffects(endPoint);

        Debug.Log(
            "Ammo: " +
            currentAmmo +
            " / " +
            reserveAmmo
        );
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
    public void PlayShotEffects(Vector3 endPoint)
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

        if (tracer != null &&
            muzzlePoint != null)
        {
            StartCoroutine(
                ShowTracer(
                    muzzlePoint.position,
                    endPoint
                )
            );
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

        Debug.Log("Reloading...");

        yield return new WaitForSeconds(
            weaponData.reloadTime
        );

        int ammoNeeded =
            weaponData.magazineSize -
            currentAmmo;

        int ammoToLoad =
            Mathf.Min(
                ammoNeeded,
                reserveAmmo
            );

        currentAmmo += ammoToLoad;
        reserveAmmo -= ammoToLoad;

        SaveCurrentAmmo();

        isReloading = false;
        reloadRoutine = null;

        Debug.Log(
            "Reload complete: " +
            currentAmmo +
            " / " +
            reserveAmmo
        );
    }

    private IEnumerator ShowTracer(
        Vector3 startPoint,
        Vector3 endPoint
    )
    {
        tracer.enabled = true;

        tracer.SetPosition(
            0,
            startPoint
        );

        tracer.SetPosition(
            1,
            endPoint
        );

        yield return new WaitForSeconds(
            tracerDuration
        );

        tracer.enabled = false;
    }
}