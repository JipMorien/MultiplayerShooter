using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Zit op de root van de Player prefab.
// Zorgt ervoor dat je alleen je eigen speler bestuurt en dat
// andere spelers alleen gevolgd worden via het netwerk.
public class NetworkPlayer : NetworkBehaviour
{
    private PlayerMovement playerMovement;
    private PlayerLook playerLook;
    private WeaponManager weaponManager;
    private PlayerRespawn playerRespawn;
    private Health health;
    private Camera playerCamera;
    private AudioListener audioListener;
    private CharacterController controller;
    private NetworkTransform networkTransform;
    private SoldierLook soldier;

    // Index in SoldierLook.Palette, bepaald door de host.
    private readonly NetworkVariable<int> skinColor = new NetworkVariable<int>();

    // Hoe ver de eigenaar omhoog/omlaag kijkt. Links/rechts zit al in de rotatie
    // van de speler zelf (ClientNetworkTransform).
    private readonly NetworkVariable<float> lookPitch = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    // Pas versturen als de hoek echt veranderd is, scheelt netwerkverkeer.
    private const float PitchSendThreshold = 1f;

    // De eigenaar bepaalt of hij hurkt; iedereen ziet het en de host past de hitbox aan.
    private readonly NetworkVariable<bool> crouching = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    // --------------------
    // Lag compensation: positie-geschiedenis, alleen op de host
    // --------------------

    private struct Pose
    {
        public double Time;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Height;
    }

    // 64 standen op 60 per seconde = ruim 1 seconde terug.
    private const int HistorySize = 64;
    private const double RecordInterval = 1.0 / 60.0;

    private readonly Pose[] history = new Pose[HistorySize];
    private int historyHead;
    private int historyCount;
    private Pose savedPose;

    // Aantal spelers in het spel, voor het stats-overlay.
    public static int SpawnedCount { get; private set; }

    // Alle spelers in het spel, voor het scoreboard.
    public static readonly List<NetworkPlayer> All = new List<NetworkPlayer>();

    // --------------------
    // Match: eerste tot X kills of tot de tijd op is, dan een winnaar en een nieuwe ronde.
    // Bij een listen server bestaat de speler van de host zolang het spel bestaat,
    // dus de match-stand staat op die speler (geen extra object in de scene nodig).
    // --------------------

    [Header("Match (alleen de waarden op de host tellen)")]
    [SerializeField] private int killsToWin = 15;
    [SerializeField] private float matchLength = 300f;
    [SerializeField] private float endScreenTime = 8f;

    private readonly NetworkVariable<double> matchEndTime = new NetworkVariable<double>();
    private readonly NetworkVariable<double> restartTime = new NetworkVariable<double>();
    private readonly NetworkVariable<bool> matchOver = new NetworkVariable<bool>();
    private readonly NetworkVariable<FixedString32Bytes> winnerName = new NetworkVariable<FixedString32Bytes>();
    private readonly NetworkVariable<int> matchKillsToWin = new NetworkVariable<int>();

    // De speler van de host, waar de match-stand op staat.
    public static NetworkPlayer Host
    {
        get
        {
            foreach (NetworkPlayer player in All)
            {
                if (player != null && player.OwnerClientId == NetworkManager.ServerClientId)
                    return player;
            }

            return null;
        }
    }

    public static bool IsMatchOver => Host != null && Host.matchOver.Value;

    public bool MatchOver => matchOver.Value;
    public string WinnerName => winnerName.Value.ToString();
    public int KillsToWin => matchKillsToWin.Value;
    public float MatchTimeLeft => Mathf.Max(0f, (float)(matchEndTime.Value - NetworkManager.ServerTime.Time));
    public float RestartIn => Mathf.Max(0f, (float)(restartTime.Value - NetworkManager.ServerTime.Time));

    private void StartMatch()
    {
        matchKillsToWin.Value = killsToWin;
        matchEndTime.Value = NetworkManager.ServerTime.Time + matchLength;
        matchOver.Value = false;
        winnerName.Value = default;
    }

    // Alleen op de host, elke frame.
    private void UpdateMatch()
    {
        double now = NetworkManager.ServerTime.Time;

        if (matchOver.Value)
        {
            if (now >= restartTime.Value)
                RestartMatch();

            return;
        }

        NetworkPlayer best = null;

        foreach (NetworkPlayer player in All)
        {
            if (player == null)
                continue;

            if (best == null ||
                player.Kills > best.Kills ||
                (player.Kills == best.Kills && player.Deaths < best.Deaths))
            {
                best = player;
            }
        }

        bool reachedKills = best != null && best.Kills >= killsToWin;

        if (!reachedKills && now < matchEndTime.Value)
            return;

        FixedString32Bytes winner = default;
        winner.CopyFromTruncated(best != null && best.Kills > 0 ? best.DisplayName : "Niemand");

        winnerName.Value = winner;
        matchOver.Value = true;
        restartTime.Value = now + endScreenTime;
    }

    // Scores op nul, iedereen naar een spawnpoint met volle health en ammo.
    private void RestartMatch()
    {
        foreach (NetworkPlayer player in All)
        {
            if (player == null)
                continue;

            player.kills.Value = 0;
            player.deaths.Value = 0;
            player.health.RestoreFullHealth();
            player.StartSpawnProtection();
            player.NewRoundRpc();
        }

        StartMatch();
    }

    // De eigenaar verplaatst zichzelf (ClientNetworkTransform) en krijgt een volle kit.
    [Rpc(SendTo.Owner)]
    private void NewRoundRpc()
    {
        MoveToRandomSpawn();

        if (!health.IsDead)
        {
            weaponManager.ApplyPendingKit();
        }
    }

    // --------------------
    // Spawnbescherming: even onkwetsbaar na (re)spawnen, tot je schiet of de tijd om is
    // --------------------

    [SerializeField] private float spawnProtectionTime = 2f;

    private readonly NetworkVariable<bool> spawnProtected = new NetworkVariable<bool>();
    private float protectedUntil;

    public bool IsSpawnProtected => spawnProtected.Value;

    // Alleen op de host.
    private void StartSpawnProtection()
    {
        protectedUntil = Time.time + spawnProtectionTime;
        spawnProtected.Value = true;
    }

    public void EndSpawnProtection()
    {
        if (IsServer && spawnProtected.Value)
            spawnProtected.Value = false;
    }

    private void OnSpawnProtectedChanged(bool previous, bool current)
    {
        // Je eigen soldaat zie je niet, dus alleen bij anderen knipperen.
        if (soldier != null && !IsOwner)
            soldier.SetFlicker(current);
    }

    // Naam per client, ook nadat de speler weg is (voor "X heeft het spel verlaten").
    public static readonly Dictionary<ulong, string> LastKnownNames = new Dictionary<ulong, string>();

    // --------------------
    // Score: alleen de host past dit aan
    // --------------------

    private readonly NetworkVariable<int> kills = new NetworkVariable<int>();
    private readonly NetworkVariable<int> deaths = new NetworkVariable<int>();

    // De host meet de ping van elke client en deelt die met iedereen.
    private readonly NetworkVariable<int> pingMs = new NetworkVariable<int>();
    private float nextPingUpdate;

    // Naam uit het menu. De eigenaar stuurt hem, de host controleert hem en deelt hem.
    private readonly NetworkVariable<FixedString32Bytes> playerName =
        new NetworkVariable<FixedString32Bytes>();

    public const int MaxNameLength = 16;

    // Wat de speler in het menu heeft ingevuld (wordt bij Host/Join gezet).
    public static string LocalName = "";

    // Je eigen speler, voor o.a. de naamlabels.
    public static NetworkPlayer Local { get; private set; }

    public int Kills => kills.Value;
    public int Deaths => deaths.Value;
    public int PingMs => pingMs.Value;
    public int SkinColor => skinColor.Value;
    public Camera Camera => playerCamera;
    public float Height => controller.height;

    public string DisplayName =>
        playerName.Value.Length > 0 ? playerName.Value.ToString() : "Speler " + OwnerClientId;

    [Rpc(SendTo.Server)]
    private void SetNameRpc(string requested)
    {
        string name = CleanName(requested);

        // Twee keer dezelfde naam: nummer erachter, anders weet niemand wie wie is.
        foreach (NetworkPlayer other in All)
        {
            if (other != this && other.DisplayName == name)
            {
                name = name + " (" + OwnerClientId + ")";
                break;
            }
        }

        FixedString32Bytes value = default;
        value.CopyFromTruncated(name);
        playerName.Value = value;
    }

    // Geen lege, superlange of rare namen (alleen zichtbare tekens).
    private string CleanName(string requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return "Speler " + OwnerClientId;

        System.Text.StringBuilder clean = new System.Text.StringBuilder();

        foreach (char c in requested.Trim())
        {
            if (!char.IsControl(c))
                clean.Append(c);

            if (clean.Length >= MaxNameLength)
                break;
        }

        return clean.Length > 0 ? clean.ToString() : "Speler " + OwnerClientId;
    }

    public void AddKill()
    {
        if (IsServer)
            kills.Value++;
    }

    public void AddDeath()
    {
        if (IsServer)
            deaths.Value++;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        LastKnownNames.Clear();
        SpawnedCount = 0;
        Local = null;
    }

    public PlayerMovement PlayerMovement => playerMovement;
    public PlayerLook PlayerLook => playerLook;
    public WeaponManager WeaponManager => weaponManager;
    public PlayerRespawn PlayerRespawn => playerRespawn;
    public Health Health => health;

    private void Awake()
    {
        playerMovement = GetComponentInChildren<PlayerMovement>();
        playerLook = GetComponentInChildren<PlayerLook>();
        weaponManager = GetComponentInChildren<WeaponManager>();
        playerRespawn = GetComponentInChildren<PlayerRespawn>();
        health = GetComponent<Health>();
        playerCamera = GetComponentInChildren<Camera>();
        audioListener = GetComponentInChildren<AudioListener>();
        controller = GetComponent<CharacterController>();
        networkTransform = GetComponent<NetworkTransform>();
        soldier = GetComponentInChildren<SoldierLook>(true);
    }

    public override void OnNetworkSpawn()
    {
        SpawnedCount++;
        All.Add(this);

        if (IsServer)
        {
            LagCompensation.Register(this);
            StartSpawnProtection();

            // De host start de eerste match zodra zijn eigen speler er is.
            if (IsOwner)
            {
                StartMatch();
            }
        }

        spawnProtected.OnValueChanged += OnSpawnProtectedChanged;
        OnSpawnProtectedChanged(false, spawnProtected.Value);

        health.DeathStateChanged += OnDeathStateChanged;

        // De host deelt de kleuren uit, zodat iedereen dezelfde kleur ziet.
        if (IsServer)
        {
            skinColor.Value = (int)(OwnerClientId % (ulong)SoldierLook.Palette.Length);
        }

        if (soldier != null)
        {
            skinColor.OnValueChanged += OnSkinColorChanged;
            soldier.SetColor(skinColor.Value);
        }

        crouching.OnValueChanged += OnCrouchingChanged;
        OnCrouchingChanged(false, crouching.Value);

        if (IsOwner)
        {
            Local = this;
            SetNameRpc(LocalName);

            if (soldier != null)
            {
                soldier.SetFirstPerson();
            }

            // Eigen speler: naar een spawnpoint en de HUD/menu's koppelen.
            MoveToRandomSpawn(false);

            if (LocalPlayerBinder.Instance != null)
            {
                LocalPlayerBinder.Instance.Bind(this);
            }

            return;
        }

        // Andere spelers: geen input, camera of geluid luisteren.
        // Hun positie komt binnen via de ClientNetworkTransform.
        playerMovement.enabled = false;
        playerLook.enabled = false;
        weaponManager.enabled = false;
        playerRespawn.enabled = false;
        playerCamera.enabled = false;

        if (audioListener != null)
        {
            audioListener.enabled = false;
        }

        AttachRemoteWeapon();
    }

    // Het wapen in de handen van de soldaat zetten (opnieuw bij een andere kit of wapenwissel).
    public void AttachRemoteWeapon()
    {
        if (IsOwner || soldier == null || weaponManager.WeaponModelParent == null)
            return;

        soldier.AttachWeapon(
            weaponManager.WeaponModelParent.parent,
            weaponManager.CurrentModel
        );
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsServer && IsOwner)
        {
            UpdateMatch();
        }

        if (IsServer && spawnProtected.Value && Time.time >= protectedUntil)
        {
            spawnProtected.Value = false;
        }

        if (IsServer && Time.unscaledTime >= nextPingUpdate)
        {
            UpdatePing();
            nextPingUpdate = Time.unscaledTime + 1f;
        }

        if (IsOwner)
        {
            if (crouching.Value != playerMovement.IsCrouching)
            {
                crouching.Value = playerMovement.IsCrouching;
            }

            if (Mathf.Abs(lookPitch.Value - playerLook.Pitch) > PitchSendThreshold)
            {
                lookPitch.Value = playerLook.Pitch;
            }
        }

        if (soldier != null)
        {
            soldier.SetAimPitch(lookPitch.Value);
        }
    }

    // De host zelf heeft geen ping; voor clients vraagt de host het aan de transport.
    private void UpdatePing()
    {
        int ping = 0;

        if (OwnerClientId != NetworkManager.ServerClientId &&
            NetworkManager.NetworkConfig.NetworkTransport is Unity.Netcode.Transports.UTP.UnityTransport transport)
        {
            ping = (int)transport.GetCurrentRtt(OwnerClientId);
        }

        if (pingMs.Value != ping)
            pingMs.Value = ping;
    }

    // De host onthoudt waar elke speler stond, voor lag compensation.
    private void LateUpdate()
    {
        if (!IsSpawned || !IsServer)
            return;

        double now = NetworkManager.ServerTime.Time;

        if (historyCount > 0 && now - history[historyHead].Time < RecordInterval)
            return;

        historyHead = (historyHead + 1) % HistorySize;
        historyCount = Mathf.Min(historyCount + 1, HistorySize);

        history[historyHead] = CurrentPose(now);
    }

    private Pose CurrentPose(double time)
    {
        return new Pose
        {
            Time = time,
            Position = transform.position,
            Rotation = transform.rotation,
            Height = controller.height
        };
    }

    // Zet de hitbox op de stand van het gegeven tijdstip (tussen twee opnames in).
    public bool RewindTo(double time)
    {
        if (historyCount == 0 || !controller.enabled)
            return false;

        // Van nieuw naar oud zoeken naar de eerste opname van voor dat tijdstip.
        Pose newer = history[historyHead];

        if (time >= newer.Time)
            return false;

        Pose older = newer;

        for (int i = 1; i < historyCount; i++)
        {
            older = history[(historyHead - i + HistorySize) % HistorySize];

            if (older.Time <= time)
                break;

            newer = older;
        }

        double span = newer.Time - older.Time;
        float t = span > 0.0 ? (float)((time - older.Time) / span) : 0f;
        t = Mathf.Clamp01(t);

        savedPose = CurrentPose(0);

        ApplyPose(
            Vector3.Lerp(older.Position, newer.Position, t),
            Quaternion.Slerp(older.Rotation, newer.Rotation, t),
            t < 0.5f ? older.Height : newer.Height
        );

        return true;
    }

    public void RestorePose()
    {
        ApplyPose(savedPose.Position, savedPose.Rotation, savedPose.Height);
    }

    private void ApplyPose(Vector3 position, Quaternion rotation, float height)
    {
        transform.SetPositionAndRotation(position, rotation);
        controller.height = height;
        controller.center = new Vector3(0f, height / 2f, 0f);
    }

    private void OnCrouchingChanged(bool previous, bool current)
    {
        if (soldier != null)
        {
            soldier.SetCrouching(current);
        }

        // De eigenaar doet dit zelf in PlayerMovement. Voor de rest (en dus ook
        // op de host, die de hits controleert) de hitbox meeschalen.
        if (!IsOwner)
        {
            controller.height = current
                ? playerMovement.CrouchingHeight
                : playerMovement.StandingHeight;

            controller.center = new Vector3(0f, controller.height / 2f, 0f);
        }
    }

    public override void OnNetworkDespawn()
    {
        SpawnedCount--;
        All.Remove(this);

        // Netcode ruimt de speler op vóór de disconnect-melding, dus naam onthouden.
        LastKnownNames[OwnerClientId] = DisplayName;

        if (Local == this)
            Local = null;

        LagCompensation.Unregister(this);

        spawnProtected.OnValueChanged -= OnSpawnProtectedChanged;

        health.DeathStateChanged -= OnDeathStateChanged;
        skinColor.OnValueChanged -= OnSkinColorChanged;
        crouching.OnValueChanged -= OnCrouchingChanged;
    }

    private void OnSkinColorChanged(int previous, int current)
    {
        soldier.SetColor(current);
    }

    // Renderers die we bij de death hebben uitgezet, zodat we bij de respawn
    // precies die weer aanzetten (en bijv. de tracer niet per ongeluk).
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    private void OnDeathStateChanged(bool isDead)
    {
        // Na een respawn even beschermd.
        if (IsServer && !isDead)
        {
            StartSpawnProtection();
        }

        // De eigenaar ziet zijn death screen, dus alleen bij anderen verbergen.
        if (IsOwner)
            return;

        if (isDead)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r.enabled)
                {
                    r.enabled = false;
                    hiddenRenderers.Add(r);
                }
            }
        }
        else
        {
            foreach (Renderer r in hiddenRenderers)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }

            hiddenRenderers.Clear();
        }

        // Geen collider, anders vangt een onzichtbaar lijk de kogels op.
        controller.enabled = !isDead;
    }

    public void MoveToRandomSpawn(bool teleport = true)
    {
        // Spawnpoints zijn objecten in de scene met de tag "Respawn".
        GameObject[] spawnPoints =
            GameObject.FindGameObjectsWithTag("Respawn");

        if (spawnPoints.Length == 0)
        {
            Debug.LogWarning("Geen spawnpoints met tag Respawn gevonden.");
            return;
        }

        Transform spawn =
            spawnPoints[Random.Range(0, spawnPoints.Length)].transform;

        controller.enabled = false;

        // Teleport voorkomt dat andere spelers je over de map zien "schuiven".
        if (teleport && networkTransform != null && IsSpawned)
        {
            networkTransform.Teleport(
                spawn.position,
                spawn.rotation,
                transform.localScale
            );
        }
        else
        {
            transform.SetPositionAndRotation(
                spawn.position,
                spawn.rotation
            );
        }

        controller.enabled = true;
    }
}
