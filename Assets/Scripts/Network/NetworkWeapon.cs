using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Sits on the root of the Player prefab, next to NetworkPlayer.
// The owner shoots locally (recoil, tracer, ammo), but the host
// decides whether the shot hits and deals the damage.
public class NetworkWeapon : NetworkBehaviour
{
    [Header("Checks on the host")]
    // How far from where the host sees the player a shot may start.
    // Generous, because the host sees the player a few hundred ms late.
    [SerializeField] private float maxOriginOffset = 3f;

    // How many shots may arrive at once (network jitter sometimes bundles packets).
    [SerializeField] private float maxShotBurst = 3f;

    // For the stats overlay on the host.
    public static int RejectedShots { get; private set; }

    // Which kit and weapon the owner is holding, so other players
    // see the right weapon in the soldier's hands.
    private readonly NetworkVariable<int> kitIndex = new NetworkVariable<int>(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    private readonly NetworkVariable<int> slotIndex = new NetworkVariable<int>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    private WeaponManager weaponManager;
    private NetworkPlayer networkPlayer;
    private Health health;

    // Host only: track fire rate per player.
    private float shotTokens;
    private float lastTokenTime;

    private void Awake()
    {
        weaponManager = GetComponentInChildren<WeaponManager>();
        networkPlayer = GetComponent<NetworkPlayer>();
        health = GetComponent<Health>();
    }

    public override void OnNetworkSpawn()
    {
        shotTokens = maxShotBurst;
        lastTokenTime = Time.time;

        if (IsServer && !NetworkStatsOverlay.ExtraLines.Contains(RejectedLine))
        {
            NetworkStatsOverlay.ExtraLines.Add(RejectedLine);
        }

        if (!IsOwner)
        {
            kitIndex.OnValueChanged += OnLoadoutChanged;
            slotIndex.OnValueChanged += OnLoadoutChanged;
            ShowRemoteLoadout();
        }
    }

    public override void OnNetworkDespawn()
    {
        kitIndex.OnValueChanged -= OnLoadoutChanged;
        slotIndex.OnValueChanged -= OnLoadoutChanged;
    }

    private static string RejectedLine()
    {
        return RejectedShots > 0 ? "Rejected shots: " + RejectedShots : null;
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner)
            return;

        int kit = KitRegistry.IndexOf(weaponManager.ActiveKit);

        if (kitIndex.Value != kit)
            kitIndex.Value = kit;

        if (slotIndex.Value != weaponManager.CurrentSlotIndex)
            slotIndex.Value = weaponManager.CurrentSlotIndex;
    }

    private void OnLoadoutChanged(int previous, int current)
    {
        ShowRemoteLoadout();
    }

    private void ShowRemoteLoadout()
    {
        KitData kit = KitRegistry.Get(kitIndex.Value);

        if (kit == null)
            return;

        weaponManager.ShowLoadout(kit, slotIndex.Value);
        networkPlayer.AttachRemoteWeapon();
    }

    // The client only sends where it shoots, with which weapon, and the seed
    // for the shotgun pellets. The host looks up damage, range and pellets itself.
    public void RequestShot(
        Vector3 origin,
        Vector3 direction,
        int seed,
        KitData kit,
        int slot)
    {
        // Other players lag behind on your screen because of interpolation.
        // Send along which moment you saw on your screen.
        double viewTime =
            NetworkManager.ServerTime.Time -
            NetworkTransform.GetTickLatencyInSeconds();

        ShootServerRpc(origin, direction, seed, KitRegistry.IndexOf(kit), slot, viewTime);
    }

    // Runs on the host only.
    [Rpc(SendTo.Server)]
    private void ShootServerRpc(
        Vector3 origin,
        Vector3 direction,
        int seed,
        int kit,
        int slot,
        double viewTime)
    {
        // Match over: nobody can deal damage until the new round.
        if (MatchManager.IsMatchOver)
            return;

        WeaponData weapon = KitRegistry.GetWeapon(kit, slot);

        if (!ValidateShot(weapon, origin, ref direction))
            return;

        // Shooting ends your protection (otherwise you could get kills from your spawn).
        networkPlayer.EndSpawnProtection();

        int pellets = Mathf.Clamp(weapon.pellets, 1, 32);
        Vector3[] endPoints = new Vector3[pellets];

        // Damage per target: all pellets that hit the same player count as one hit.
        Dictionary<Health, TargetHit> damage = new Dictionary<Health, TargetHit>();

        // The host also sees the other players with interpolation, so the
        // moment in the history is viewTime + its own interpolation time.
        // For the host itself this comes out exactly at "now" (no rewind).
        double now = NetworkManager.ServerTime.Time;
        double rewindTime = viewTime + NetworkTransform.GetTickLatencyInSeconds();

        LagCompensation.Rewind(rewindTime, now, networkPlayer);

        try
        {
            for (int i = 0; i < pellets; i++)
            {
                // Same pellet pattern as the client calculated (same seed).
                Vector3 pelletDirection = Ballistics.PelletDirection(
                    direction, seed, i, pellets, weapon.pelletSpread);

                endPoints[i] = TraceBullet(weapon, origin, pelletDirection, damage);
            }
        }
        finally
        {
            LagCompensation.Restore();
        }

        foreach (KeyValuePair<Health, TargetHit> hit in damage)
        {
            ApplyDamage(weapon, hit.Key, hit.Value, direction);
        }

        ShowShotRpc(endPoints);
    }

    // One bullet (or pellet): where it stops, and how much damage it does to whom.
    private Vector3 TraceBullet(WeaponData weapon, Vector3 origin, Vector3 direction, Dictionary<Health, TargetHit> damage)
    {
        // On the host the shooter can stand slightly differently than on
        // the client, so Trace skips the shooter's own player.
        if (!Ballistics.Trace(origin, direction, weapon.range, transform, out RaycastHit hit))
            return origin + direction * weapon.range;

        Health target = hit.collider.GetComponentInParent<Health>();
        NetworkPlayer victim = target != null ? target.GetComponent<NetworkPlayer>() : null;

        // Just respawned: the bullet stops, but deals no damage.
        if (victim != null && victim.IsSpawnProtected)
            return hit.point;

        if (target != null)
        {
            float amount = weapon.DamageAt(hit.distance);

            // Head hitbox (head + helmet of the soldier model).
            bool head = Ballistics.IsHeadshot(hit);

            if (head)
                amount *= weapon.headshotMultiplier;

            // Several pellets on one player: one hit, at the first pellet's spot.
            if (!damage.TryGetValue(target, out TargetHit total))
                total.Point = hit.point;

            total.Damage += amount;
            total.Head |= head;
            damage[target] = total;
        }

        return hit.point;
    }

    // Everything the pellets of one shot did to one target.
    private struct TargetHit
    {
        public float Damage;
        public Vector3 Point;
        public bool Head;
    }

    private void ApplyDamage(WeaponData weapon, Health target, TargetHit hit, Vector3 direction)
    {
        NetworkPlayer victim = target.GetComponent<NetworkPlayer>();
        bool wasAlive = !target.IsDead;

        target.TakeDamage(hit.Damage);

        if (wasAlive)
        {
            HitConfirmedRpc();

            NetworkObject targetObject = target.GetComponent<NetworkObject>();

            if (targetObject != null)
                HitReactionRpc(targetObject, hit.Point, direction, hit.Head);
        }

        if (wasAlive && target.IsDead)
        {
            KillConfirmedRpc();

            // Only kills on players count for the scoreboard, not on the dummy.
            if (victim != null)
            {
                victim.AddDeath();
                networkPlayer.AddKill();
            }

            KillFeedRpc(
                networkPlayer.DisplayName,
                weapon.weaponName,
                victim != null ? victim.DisplayName : target.name,
                OwnerClientId,
                victim != null ? victim.OwnerClientId : ulong.MaxValue);
        }
    }

    // Rejects shots that can't be right: unknown weapon, dead,
    // from somewhere other than the player, or faster than the fire rate.
    private bool ValidateShot(WeaponData weapon, Vector3 origin, ref Vector3 direction)
    {
        if (weapon == null)
            return Reject("unknown weapon");

        if (health != null && health.IsDead)
            return Reject("shooter is dead");

        if (direction.sqrMagnitude < 0.0001f)
            return Reject("no direction");

        direction.Normalize();

        Vector3 eye = transform.position + Vector3.up * networkPlayer.PlayerMovement.StandingHeight * 0.8f;

        if (Vector3.Distance(origin, eye) > maxOriginOffset)
            return Reject("shot from too far away");

        // Token bucket: refills at the weapon's fire rate.
        float now = Time.time;
        shotTokens = Mathf.Min(maxShotBurst, shotTokens + (now - lastTokenTime) * weapon.fireRate);
        lastTokenTime = now;

        if (shotTokens < 1f)
            return Reject("faster than the fire rate");

        shotTokens -= 1f;
        return true;
    }

    private bool Reject(string reason)
    {
        RejectedShots++;
        Debug.LogWarning("Shot from client " + OwnerClientId + " rejected: " + reason);
        return false;
    }

    // Hitmarker: the host confirms that you hit.
    [Rpc(SendTo.Owner)]
    private void HitConfirmedRpc()
    {
        if (LocalPlayerBinder.Instance != null)
        {
            LocalPlayerBinder.Instance.ShowHit();
        }
    }

    // Everyone sees the hit player flinch. The shooter already played it
    // locally when firing, so that it shows without delay.
    [Rpc(SendTo.NotOwner)]
    private void HitReactionRpc(NetworkObjectReference target, Vector3 point, Vector3 direction, bool head)
    {
        // A dedicated server has nobody looking.
        if (!IsClient)
            return;

        if (target.TryGet(out NetworkObject targetObject))
            HitEffects.Play(targetObject.GetComponent<Health>(), point, direction, head);
    }

    // Only the shooter gets to see that they got a kill.
    [Rpc(SendTo.Owner)]
    private void KillConfirmedRpc()
    {
        if (LocalPlayerBinder.Instance != null)
        {
            LocalPlayerBinder.Instance.ShowKill();
        }
    }

    // Everyone sees the kill in the kill feed. The host sends the names along,
    // so the dummy (not a player) also has a name.
    [Rpc(SendTo.Everyone)]
    private void KillFeedRpc(
        string killer,
        string weaponName,
        string victim,
        ulong killerId,
        ulong victimId)
    {
        ulong me = NetworkManager.LocalClientId;
        KillFeed.Add(killer, weaponName, victim, me == killerId || me == victimId);
    }

    // The shooter already saw the effect locally.
    [Rpc(SendTo.NotOwner)]
    private void ShowShotRpc(Vector3[] endPoints)
    {
        weaponManager.PlayShotEffects(endPoints);
    }
}
