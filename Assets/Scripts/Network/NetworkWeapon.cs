using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Zit op de root van de Player prefab, naast NetworkPlayer.
// De eigenaar schiet lokaal (recoil, tracer, ammo), maar de host
// beslist of het schot raak is en deelt de damage uit.
public class NetworkWeapon : NetworkBehaviour
{
    [Header("Controle op de host")]
    // Hoe ver het schot mag beginnen van waar de host de speler ziet.
    // Ruim, want de host ziet de speler een paar honderd ms later.
    [SerializeField] private float maxOriginOffset = 3f;

    // Zoveel schoten mogen tegelijk binnenkomen (netwerk-jitter bundelt soms pakketjes).
    [SerializeField] private float maxShotBurst = 3f;

    // Voor het stats-overlay op de host.
    public static int RejectedShots { get; private set; }

    // Welke kit en welk wapen de eigenaar vasthoudt, zodat andere spelers
    // het juiste wapen in de handen van de soldaat zien.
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

    // Alleen op de host: fire rate bijhouden per speler.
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

        if (IsServer && IsHost && !NetworkStatsOverlay.ExtraLines.Contains(RejectedLine))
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
        return RejectedShots > 0 ? "Geweigerde schoten: " + RejectedShots : null;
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

    // De client stuurt alleen waar hij schiet en met welk wapen.
    // Damage, range en fire rate zoekt de host zelf op.
    public void RequestShot(
        Vector3 origin,
        Vector3 direction,
        KitData kit,
        int slot)
    {
        // Andere spelers lopen bij jou achter door de interpolatie.
        // Stuur mee welk moment je op je scherm zag.
        double viewTime =
            NetworkManager.ServerTime.Time -
            NetworkTransform.GetTickLatencyInSeconds();

        ShootServerRpc(origin, direction, KitRegistry.IndexOf(kit), slot, viewTime);
    }

    // Draait alleen op de host.
    [Rpc(SendTo.Server)]
    private void ShootServerRpc(
        Vector3 origin,
        Vector3 direction,
        int kit,
        int slot,
        double viewTime)
    {
        // Match afgelopen: niemand kan nog damage doen tot de nieuwe ronde.
        if (NetworkPlayer.IsMatchOver)
            return;

        WeaponData weapon = KitRegistry.GetWeapon(kit, slot);

        if (!ValidateShot(weapon, origin, ref direction))
            return;

        // Wie schiet, is niet meer beschermd (anders kun je vanaf je spawn kills halen).
        networkPlayer.EndSpawnProtection();

        Vector3 endPoint = origin + direction * weapon.range;

        // De host ziet de andere spelers zelf ook met interpolatie, dus het
        // moment in de geschiedenis is viewTime + de eigen interpolatietijd.
        // Voor de host zelf komt dit precies op "nu" uit (geen rewind).
        double now = NetworkManager.ServerTime.Time;
        double rewindTime = viewTime + NetworkTransform.GetTickLatencyInSeconds();

        RaycastHit[] hits;

        LagCompensation.Rewind(rewindTime, now, networkPlayer);

        try
        {
            hits = Physics.RaycastAll(origin, direction, weapon.range);
        }
        finally
        {
            LagCompensation.Restore();
        }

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

            Health target =
                hit.collider.GetComponentInParent<Health>();

            NetworkPlayer victim =
                target != null ? target.GetComponent<NetworkPlayer>() : null;

            // Net gerespawnd: de kogel stopt wel, maar doet geen damage.
            if (victim != null && victim.IsSpawnProtected)
                break;

            if (target != null)
            {
                bool wasAlive = !target.IsDead;

                target.TakeDamage(weapon.damage);

                if (wasAlive)
                {
                    HitConfirmedRpc();
                }

                if (wasAlive && target.IsDead)
                {
                    KillConfirmedRpc();

                    // Alleen kills op spelers tellen voor het scoreboard, niet op de dummy.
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

            break;
        }

        ShowShotRpc(endPoint);
    }

    // Weigert schoten die niet kunnen kloppen: onbekend wapen, dood,
    // vanaf een andere plek dan de speler, of sneller dan de fire rate.
    private bool ValidateShot(WeaponData weapon, Vector3 origin, ref Vector3 direction)
    {
        if (weapon == null)
            return Reject("onbekend wapen");

        if (health != null && health.IsDead)
            return Reject("schutter is dood");

        if (direction.sqrMagnitude < 0.0001f)
            return Reject("geen richting");

        direction.Normalize();

        Vector3 eye = transform.position + Vector3.up * networkPlayer.PlayerMovement.StandingHeight * 0.8f;

        if (Vector3.Distance(origin, eye) > maxOriginOffset)
            return Reject("schot van te ver weg");

        // Token bucket: vult bij met de fire rate van het wapen.
        float now = Time.time;
        shotTokens = Mathf.Min(maxShotBurst, shotTokens + (now - lastTokenTime) * weapon.fireRate);
        lastTokenTime = now;

        if (shotTokens < 1f)
            return Reject("sneller dan de fire rate");

        shotTokens -= 1f;
        return true;
    }

    private bool Reject(string reason)
    {
        RejectedShots++;
        Debug.LogWarning("Schot van client " + OwnerClientId + " geweigerd: " + reason);
        return false;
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

    // Iedereen ziet de kill in de kill feed. De host stuurt de namen mee,
    // zodat de dummy (geen speler) ook gewoon een naam heeft.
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

    // De schutter heeft het effect al lokaal gezien.
    [Rpc(SendTo.NotOwner)]
    private void ShowShotRpc(Vector3 endPoint)
    {
        weaponManager.PlayShotEffects(endPoint);
    }
}
