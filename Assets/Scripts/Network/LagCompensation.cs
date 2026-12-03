using System.Collections.Generic;
using UnityEngine;

// Lag compensation on the host.
// A client sees other players slightly in the past (ping + interpolation).
// When their shot arrives, the host briefly moves all other players back
// to where the shooter saw them, does the raycast, then puts them back.
// F4 (on the host) toggles it, so the difference can be measured.
public static class LagCompensation
{
    public static bool Enabled = true;

    // Never further back than this, otherwise a client with high ping
    // (or a cheater) could hit people who took cover long ago.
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

    // Moves everyone except the shooter back to the given (server) time.
    // Always finish with Restore().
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

        // Move colliders right away, not at the next physics step.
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
            ? "Lag comp: on (F4), rewind " + Mathf.RoundToInt((float)LastRewindMs) + " ms"
            : "Lag comp: OFF (F4)";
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
