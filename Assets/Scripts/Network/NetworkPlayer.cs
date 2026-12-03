using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Sits on the root of the Player prefab.
// Makes sure you only control your own player and that
// other players are only followed over the network.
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

    // Index into SoldierLook.Palette, chosen by the host.
    private readonly NetworkVariable<int> skinColor = new NetworkVariable<int>();

    // How far the owner looks up/down. Left/right is already in the rotation
    // of the player itself (ClientNetworkTransform).
    private readonly NetworkVariable<float> lookPitch = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    // Only send when the angle really changed, saves network traffic.
    private const float PitchSendThreshold = 1f;

    // The owner decides whether they crouch; everyone sees it and the host adjusts the hitbox.
    private readonly NetworkVariable<bool> crouching = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    // --------------------
    // Lag compensation: position history, host only
    // --------------------

    private struct Pose
    {
        public double Time;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Height;
    }

    // 64 samples at 60 per second = just over 1 second back.
    private const int HistorySize = 64;
    private const double RecordInterval = 1.0 / 60.0;

    private readonly Pose[] history = new Pose[HistorySize];
    private int historyHead;
    private int historyCount;
    private Pose savedPose;

    // Number of players in the game, for the stats overlay.
    public static int SpawnedCount { get; private set; }

    // All players in the game, for the scoreboard.
    public static readonly List<NetworkPlayer> All = new List<NetworkPlayer>();

    // --------------------
    // Match: first to X kills or until time runs out, then a winner and a new round.
    // On a listen server the host's player exists as long as the game does,
    // so the match state lives on that player (no extra object needed in the scene).
    // --------------------

    [Header("Match (only the host's values count)")]
    [SerializeField] private int killsToWin = 15;
    [SerializeField] private float matchLength = 300f;
    [SerializeField] private float endScreenTime = 8f;

    private readonly NetworkVariable<double> matchEndTime = new NetworkVariable<double>();
    private readonly NetworkVariable<double> restartTime = new NetworkVariable<double>();
    private readonly NetworkVariable<bool> matchOver = new NetworkVariable<bool>();
    private readonly NetworkVariable<FixedString32Bytes> winnerName = new NetworkVariable<FixedString32Bytes>();
    private readonly NetworkVariable<int> matchKillsToWin = new NetworkVariable<int>();

    // The host's player, which holds the match state.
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

    // Host only, every frame.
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
        winner.CopyFromTruncated(best != null && best.Kills > 0 ? best.DisplayName : "Nobody");

        winnerName.Value = winner;
        matchOver.Value = true;
        restartTime.Value = now + endScreenTime;
    }

    // Reset scores, everyone to a spawnpoint with full health and ammo.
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

    // The owner moves itself (ClientNetworkTransform) and gets a full kit.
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
    // Spawn protection: briefly invulnerable after (re)spawning, until you shoot or time runs out
    // --------------------

    [SerializeField] private float spawnProtectionTime = 2f;

    private readonly NetworkVariable<bool> spawnProtected = new NetworkVariable<bool>();
    private float protectedUntil;

    public bool IsSpawnProtected => spawnProtected.Value;

    // Host only.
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
        // You can't see your own soldier, so only flicker for others.
        if (soldier != null && !IsOwner)
            soldier.SetFlicker(current);
    }

    // Name per client, even after the player is gone (for "X left the game").
    public static readonly Dictionary<ulong, string> LastKnownNames = new Dictionary<ulong, string>();

    // --------------------
    // Score: only the host changes this
    // --------------------

    private readonly NetworkVariable<int> kills = new NetworkVariable<int>();
    private readonly NetworkVariable<int> deaths = new NetworkVariable<int>();

    // The host measures every client's ping and shares it with everyone.
    private readonly NetworkVariable<int> pingMs = new NetworkVariable<int>();
    private float nextPingUpdate;

    // Name from the menu. The owner sends it, the host checks it and shares it.
    private readonly NetworkVariable<FixedString32Bytes> playerName =
        new NetworkVariable<FixedString32Bytes>();

    public const int MaxNameLength = 16;

    // What the player entered in the menu (set on Host/Join).
    public static string LocalName = "";

    // Your own player, e.g. for the name tags.
    public static NetworkPlayer Local { get; private set; }

    public int Kills => kills.Value;
    public int Deaths => deaths.Value;
    public int PingMs => pingMs.Value;
    public int SkinColor => skinColor.Value;
    public Camera Camera => playerCamera;
    public float Height => controller.height;

    public string DisplayName =>
        playerName.Value.Length > 0 ? playerName.Value.ToString() : "Player " + OwnerClientId;

    [Rpc(SendTo.Server)]
    private void SetNameRpc(string requested)
    {
        string name = CleanName(requested);

        // Same name twice: add a number, otherwise nobody knows who is who.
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

        // The host sees who joins (not itself).
        if (!IsOwner && ConnectionMenu.Instance != null)
        {
            ConnectionMenu.Instance.AddNotice(DisplayName + " joined");
        }
    }

    // No empty, very long or weird names (visible characters only).
    private string CleanName(string requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return "Player " + OwnerClientId;

        System.Text.StringBuilder clean = new System.Text.StringBuilder();

        foreach (char c in requested.Trim())
        {
            if (!char.IsControl(c))
                clean.Append(c);

            if (clean.Length >= MaxNameLength)
                break;
        }

        return clean.Length > 0 ? clean.ToString() : "Player " + OwnerClientId;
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

            // The host starts the first match as soon as its own player exists.
            if (IsOwner)
            {
                StartMatch();
            }
        }

        spawnProtected.OnValueChanged += OnSpawnProtectedChanged;
        OnSpawnProtectedChanged(false, spawnProtected.Value);

        health.DeathStateChanged += OnDeathStateChanged;

        // The host hands out the colours, so everyone sees the same colour.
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

            // Own player: move to a spawnpoint and hook up the HUD/menus.
            MoveToRandomSpawn(false);

            if (LocalPlayerBinder.Instance != null)
            {
                LocalPlayerBinder.Instance.Bind(this);
            }

            return;
        }

        // Other players: no input, camera or audio listener.
        // Their position comes in through the ClientNetworkTransform.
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

    // Put the weapon in the soldier's hands (again after a kit or weapon change).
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

    // The host itself has no ping; for clients the host asks the transport.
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

    // The host remembers where every player stood, for lag compensation.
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

    // Puts the hitbox in its pose at the given time (between two samples).
    public bool RewindTo(double time)
    {
        if (historyCount == 0 || !controller.enabled)
            return false;

        // Search from new to old for the first sample from before that time.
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

        // The owner does this itself in PlayerMovement. For everyone else (including
        // the host, which checks the hits) scale the hitbox along.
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

        // Netcode removes the player before the disconnect callback, so remember the name.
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

    // Renderers we turned off on death, so on respawn we turn exactly
    // those back on (and not, say, the tracer by accident).
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    private void OnDeathStateChanged(bool isDead)
    {
        // Briefly protected after a respawn.
        if (IsServer && !isDead)
        {
            StartSpawnProtection();
        }

        // The owner sees their death screen, so only hide for others.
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

        // No collider, otherwise an invisible corpse catches the bullets.
        controller.enabled = !isDead;
    }

    public void MoveToRandomSpawn(bool teleport = true)
    {
        // Spawnpoints are objects in the scene with the tag "Respawn".
        GameObject[] spawnPoints =
            GameObject.FindGameObjectsWithTag("Respawn");

        if (spawnPoints.Length == 0)
        {
            Debug.LogWarning("No spawnpoints with tag Respawn found.");
            return;
        }

        Transform spawn =
            spawnPoints[Random.Range(0, spawnPoints.Length)].transform;

        controller.enabled = false;

        // Teleport keeps other players from seeing you "slide" across the map.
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
