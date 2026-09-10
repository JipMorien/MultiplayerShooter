using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class WeaponManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private LineRenderer tracer;

    [Header("Weapon")]
    [SerializeField] private float damage = 25f;
    [SerializeField] private float range = 100f;
    [SerializeField] private float fireRate = 3f;

    [Header("Ammo")]
    [SerializeField] private int magazineSize = 12;
    [SerializeField] private int reserveAmmo = 48;
    [SerializeField] private float reloadTime = 1.5f;

    [Header("Tracer")]
    [SerializeField] private float tracerDuration = 0.08f;
    [SerializeField] private WeaponRecoil weaponRecoil;
    [SerializeField] private ParticleSystem muzzleFlash;
    private int currentAmmo;
    private float nextFireTime;
    private bool isReloading;

    private void Awake()
    {
        currentAmmo = magazineSize;

        if (tracer != null)
        {
            tracer.enabled = false;
        }
    }

    private void Update()
    {
        if (Mouse.current == null || Keyboard.current == null)
            return;

        if (isReloading)
            return;

        if (Keyboard.current.rKey.wasPressedThisFrame)
        {
            StartReload();
            return;
        }

        if (
            Mouse.current.leftButton.wasPressedThisFrame &&
            Time.time >= nextFireTime
        )
        {
            Shoot();
        }
    }

    private void Shoot()
    {
        if (currentAmmo <= 0)
        {
            StartReload();
            return;
        }

        currentAmmo--;
        
        if (weaponRecoil != null)
        {
            weaponRecoil.Recoil();
        }
        
        if (muzzleFlash != null)
        {
            muzzleFlash.Play();
        }

        nextFireTime = Time.time + (1f / fireRate);

        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        Vector3 endPoint =
            ray.origin + ray.direction * range;

        if (Physics.Raycast(ray, out RaycastHit hit, range))
        {
            endPoint = hit.point;

            Debug.Log(
                "Hit: " +
                hit.collider.name +
                " | Damage: " +
                damage
            );
        }

        if (tracer != null && muzzlePoint != null)
        {
            StartCoroutine(
                ShowTracer(
                    muzzlePoint.position,
                    endPoint
                )
            );
        }

        Debug.Log(
            "Ammo: " +
            currentAmmo +
            " / " +
            reserveAmmo
        );
    }

    private void StartReload()
    {
        if (isReloading)
            return;

        if (currentAmmo >= magazineSize)
            return;

        if (reserveAmmo <= 0)
            return;

        StartCoroutine(Reload());
    }

    private IEnumerator Reload()
    {
        isReloading = true;

        Debug.Log("Reloading...");

        yield return new WaitForSeconds(
            reloadTime
        );

        int ammoNeeded =
            magazineSize - currentAmmo;

        int ammoToLoad =
            Mathf.Min(ammoNeeded, reserveAmmo);

        currentAmmo += ammoToLoad;
        reserveAmmo -= ammoToLoad;

        isReloading = false;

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

        tracer.SetPosition(0, startPoint);
        tracer.SetPosition(1, endPoint);

        yield return new WaitForSeconds(
            tracerDuration
        );

        tracer.enabled = false;
    }
}