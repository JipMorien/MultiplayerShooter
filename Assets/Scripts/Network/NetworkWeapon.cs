using Unity.Netcode;
using UnityEngine;

// Zit op de root van de Player prefab, naast NetworkPlayer.
// De eigenaar schiet lokaal (recoil, tracer, ammo), maar de host
// beslist of het schot raak is en deelt de damage uit.
public class NetworkWeapon : NetworkBehaviour
{
    private WeaponManager weaponManager;

    private void Awake()
    {
        weaponManager = GetComponentInChildren<WeaponManager>();
    }

    public void RequestShot(
        Vector3 origin,
        Vector3 direction,
        float damage,
        float range)
    {
        ShootServerRpc(origin, direction, damage, range);
    }

    // Draait alleen op de host.
    // Let op: damage en range komen nu van de client, dus een
    // valsspeler zou die kunnen aanpassen. Voor het prototype prima.
    [Rpc(SendTo.Server)]
    private void ShootServerRpc(
        Vector3 origin,
        Vector3 direction,
        float damage,
        float range)
    {
        direction.Normalize();

        Vector3 endPoint = origin + direction * range;

        RaycastHit[] hits =
            Physics.RaycastAll(origin, direction, range);

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        foreach (RaycastHit hit in hits)
        {
            // Op de host kan de schutter net iets anders staan dan bij
            // de client, dus negeer de eigen collider.
            if (hit.collider.transform.IsChildOf(transform))
                continue;

            endPoint = hit.point;

            Health health =
                hit.collider.GetComponentInParent<Health>();

            if (health != null)
            {
                bool wasAlive = !health.IsDead;

                health.TakeDamage(damage);

                if (wasAlive)
                {
                    HitConfirmedRpc();
                }

                if (wasAlive && health.IsDead)
                {
                    KillConfirmedRpc();
                }
            }

            break;
        }

        ShowShotRpc(endPoint);
    }

    // Hitmarker: de host bevestigt dat je raak schoot.
    [Rpc(SendTo.Owner)]
    private void HitConfirmedRpc()
    {
        if (LocalPlayerBinder.Instance != null)
        {
            LocalPlayerBinder.Instance.ShowHit();
        }
    }

    // Alleen de schutter krijgt te zien dat hij een kill heeft.
    [Rpc(SendTo.Owner)]
    private void KillConfirmedRpc()
    {
        if (LocalPlayerBinder.Instance != null)
        {
            LocalPlayerBinder.Instance.ShowKill();
        }
    }

    // De schutter heeft het effect al lokaal gezien.
    [Rpc(SendTo.NotOwner)]
    private void ShowShotRpc(Vector3 endPoint)
    {
        weaponManager.PlayShotEffects(endPoint);
    }
}
