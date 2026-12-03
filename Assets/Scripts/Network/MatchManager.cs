using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Match: first to X kills or until time runs out, then a winner and a new round.
// Lives on its own NetworkObject in the scene, owned by the server, so the match
// keeps going no matter which players join or leave. That is what makes a
// dedicated server possible: there is no host player to keep the state on.
public class MatchManager : NetworkBehaviour
{
    public static MatchManager Instance { get; private set; }

    [SerializeField] private int killsToWin = 15;
    [SerializeField] private float matchLength = 300f;
    [SerializeField] private float endScreenTime = 8f;

    private readonly NetworkVariable<double> matchEndTime = new NetworkVariable<double>();
    private readonly NetworkVariable<double> restartTime = new NetworkVariable<double>();
    private readonly NetworkVariable<bool> matchOver = new NetworkVariable<bool>();
    private readonly NetworkVariable<FixedString32Bytes> winnerName = new NetworkVariable<FixedString32Bytes>();
    private readonly NetworkVariable<int> matchKillsToWin = new NetworkVariable<int>();

    public static bool IsMatchOver => Instance != null && Instance.IsSpawned && Instance.matchOver.Value;

    public bool MatchOver => matchOver.Value;
    public string WinnerName => winnerName.Value.ToString();
    public int KillsToWin => matchKillsToWin.Value;
    public float MatchTimeLeft => Mathf.Max(0f, (float)(matchEndTime.Value - NetworkManager.ServerTime.Time));
    public float RestartIn => Mathf.Max(0f, (float)(restartTime.Value - NetworkManager.ServerTime.Time));

    private void Awake()
    {
        Instance = this;
    }

    public override void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        // Values from the command line win over the ones in the scene.
        if (ServerSettings.KillsToWin > 0)
            killsToWin = ServerSettings.KillsToWin;

        if (ServerSettings.MatchLength > 0f)
            matchLength = ServerSettings.MatchLength;

        StartMatch();
    }

    private void StartMatch()
    {
        matchKillsToWin.Value = killsToWin;
        matchEndTime.Value = NetworkManager.ServerTime.Time + matchLength;
        matchOver.Value = false;
        winnerName.Value = default;

        Debug.Log("Match started: first to " + killsToWin + " kills, " + matchLength + " s.");
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer)
            return;

        double now = NetworkManager.ServerTime.Time;

        if (matchOver.Value)
        {
            if (now >= restartTime.Value)
                RestartMatch();

            return;
        }

        // Empty server: keep the clock at full time, so the first player
        // doesn't join a match that is almost over.
        if (NetworkPlayer.All.Count == 0)
        {
            if (matchEndTime.Value - now < matchLength - 1f)
                matchEndTime.Value = now + matchLength;

            return;
        }

        NetworkPlayer best = null;

        foreach (NetworkPlayer player in NetworkPlayer.All)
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

        string winner = best != null && best.Kills > 0 ? best.DisplayName : "Nobody";

        FixedString32Bytes value = default;
        value.CopyFromTruncated(winner);

        winnerName.Value = value;
        matchOver.Value = true;
        restartTime.Value = now + endScreenTime;

        Debug.Log("Match over, winner: " + winner);
    }

    // Reset scores, everyone to a spawnpoint with full health and ammo.
    private void RestartMatch()
    {
        foreach (NetworkPlayer player in NetworkPlayer.All)
        {
            if (player != null)
                player.ResetForNewRound();
        }

        StartMatch();
    }
}
