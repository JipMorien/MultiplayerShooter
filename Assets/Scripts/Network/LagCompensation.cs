using System.Collections.Generic;
using UnityEngine;

// Lag compensation op de host.
// Een client ziet andere spelers een stukje in het verleden (ping + interpolatie).
// Als zijn schot binnenkomt, zet de host alle andere spelers even terug
// naar waar de schutter ze zag, doet de raycast, en zet ze daarna terug.
// F4 (op de host) zet het aan/uit, om het verschil te kunnen meten.
public static class LagCompensation
{
    public static bool Enabled = true;

    // Nooit verder terug dan dit, anders kan een client met hoge ping
    // (of een valsspeler) mensen raken die allang dekking hebben.
    public const double MaxRewindSeconds = 0.4;

    private static readonly List<NetworkPlayer> players = new List<NetworkPlayer>();
    private static readonly List<NetworkPlayer> rewound = new List<NetworkPlayer>();

    public static double LastRewindMs { get; private set; }

    public static void Register(NetworkPlayer player)
    {
        if (!players.Contains(player))
            players.Add(player);
    }

    public static void Unregister(NetworkPlayer player)
    {
        players.Remove(player);
    }

    // Zet iedereen behalve de schutter terug naar het gegeven (server)tijdstip.
    // Altijd afsluiten met Restore().
    public static void Rewind(double time, double now, NetworkPlayer shooter)
    {
        rewound.Clear();

        if (!Enabled)
        {
            LastRewindMs = 0;
            return;
        }

        time = System.Math.Max(time, now - MaxRewindSeconds);
        time = System.Math.Min(time, now);
        LastRewindMs = (now - time) * 1000.0;

        foreach (NetworkPlayer player in players)
        {
            if (player == null || player == shooter)
                continue;

            if (player.RewindTo(time))
                rewound.Add(player);
        }

        // Colliders direct verplaatsen, niet pas bij de volgende physics stap.
        Physics.SyncTransforms();
    }

    public static void Restore()
    {
        foreach (NetworkPlayer player in rewound)
        {
            if (player != null)
                player.RestorePose();
        }

        rewound.Clear();
        Physics.SyncTransforms();
    }

    public static string StatusLine()
    {
        Unity.Netcode.NetworkManager nm = Unity.Netcode.NetworkManager.Singleton;

        if (nm == null || !nm.IsServer)
            return null;

        return Enabled
            ? "Lag comp: aan (F4), rewind " + Mathf.RoundToInt((float)LastRewindMs) + " ms"
            : "Lag comp: UIT (F4)";
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Enabled = true;
        players.Clear();
        rewound.Clear();
        LastRewindMs = 0;
    }
}
