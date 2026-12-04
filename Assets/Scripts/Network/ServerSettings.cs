using System;
using System.Globalization;
using System.IO;
using UnityEngine;

// Settings for a dedicated server, read from the command line. Example:
//   ./server.x86_64 -port 8001 -transport ws -path /lobby1 -name "Lobby 1" -maxPlayers 8
//       -publicAddress wss://play.gamedoc.tech/lobby1 -lobbyList 7780
// A Dedicated Server build always runs in batch mode (no window), and then
// the game starts as a server by itself. -server does the same in a normal build.
public static class ServerSettings
{
    private static bool parsed;

    private static bool server;
    private static ushort port;
    private static int killsToWin;
    private static float matchLength;
    private static int targetFps = 60;
    private static string statsDir;
    private static bool lagCompOff;
    private static bool webSockets;
    private static string webSocketPath = "/";
    private static string lobbyName;
    private static int maxPlayers;
    private static string publicAddress;
    private static int lobbyListPort;
    private static string lobbyDir;

    // Start as a dedicated server (no player, no menus).
    public static bool IsDedicated { get { Parse(); return server; } }

    // -transport ws: listen for WebSockets instead of UDP (needed behind Cloudflare Tunnel).
    public static bool UseWebSockets { get { Parse(); return webSockets; } }

    // -path /lobby1: the WebSocket path, so one hostname can serve several lobbies.
    public static string WebSocketPath { get { Parse(); return webSocketPath; } }

    // -name "Lobby 1": shown in the lobby list. Empty = "Lobby <port>".
    public static string LobbyName { get { Parse(); return lobbyName; } }

    // -maxPlayers 8: 0 = use the value from ConnectionMenu in the scene.
    public static int MaxPlayers { get { Parse(); return maxPlayers; } }

    // -publicAddress wss://play.gamedoc.tech/lobby1: what players type (or click) to join
    // this lobby. Empty = this PC (127.0.0.1), only useful for testing.
    public static string PublicAddress { get { Parse(); return publicAddress; } }

    // -lobbyList 7780: this server also serves the lobby list over HTTP on that port.
    // Only one server per machine needs this. 0 = off.
    public static int LobbyListPort { get { Parse(); return lobbyListPort; } }

    // Folder where every server on this machine writes its status for the lobby list.
    // All servers and the lobby list must use the same folder.
    public static string LobbyDir
    {
        get
        {
            Parse();

            if (!string.IsNullOrEmpty(lobbyDir))
                return lobbyDir;

            return Path.Combine(Application.persistentDataPath, "lobbies");
        }
    }

    // 0 = use the port from the scene.
    public static ushort Port { get { Parse(); return port; } }

    // 0 = use the value from MatchManager in the scene.
    public static int KillsToWin { get { Parse(); return killsToWin; } }
    public static float MatchLength { get { Parse(); return matchLength; } }

    // Without a cap a headless server runs as fast as it can and eats a whole CPU core.
    public static int TargetFps { get { Parse(); return targetFps; } }

    public static bool LagCompensationOff { get { Parse(); return lagCompOff; } }

    // Where the server writes its CSV measurements: next to the executable by default.
    public static string StatsDir
    {
        get
        {
            Parse();

            if (!string.IsNullOrEmpty(statsDir))
                return statsDir;

            return Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "stats");
        }
    }

    private static void Parse()
    {
        if (parsed)
            return;

        parsed = true;
        server = Application.isBatchMode;

        string[] args = Environment.GetCommandLineArgs();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i].ToLowerInvariant();
            string next = i + 1 < args.Length ? args[i + 1] : null;

            switch (arg)
            {
                case "-server":
                    server = true;
                    break;

                case "-port":
                    if (ushort.TryParse(next, out ushort p))
                        port = p;
                    break;

                case "-killstowin":
                    if (int.TryParse(next, out int k))
                        killsToWin = Mathf.Max(1, k);
                    break;

                case "-matchlength":
                    if (float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float m))
                        matchLength = Mathf.Max(10f, m);
                    break;

                case "-fps":
                    if (int.TryParse(next, out int f))
                        targetFps = Mathf.Clamp(f, 10, 1000);
                    break;

                case "-statsdir":
                    statsDir = next;
                    break;

                case "-nolagcomp":
                    lagCompOff = true;
                    break;

                case "-transport":
                    webSockets = string.Equals(next, "ws", StringComparison.OrdinalIgnoreCase);
                    break;

                case "-path":
                    if (!string.IsNullOrEmpty(next))
                        webSocketPath = next.StartsWith("/") ? next : "/" + next;
                    break;

                case "-name":
                    lobbyName = next;
                    break;

                case "-maxplayers":
                    if (int.TryParse(next, out int mp))
                        maxPlayers = Mathf.Clamp(mp, 1, 64);
                    break;

                case "-publicaddress":
                    publicAddress = next;
                    break;

                case "-lobbylist":
                    if (int.TryParse(next, out int lp))
                        lobbyListPort = Mathf.Clamp(lp, 1, 65535);
                    break;

                case "-lobbydir":
                    lobbyDir = next;
                    break;
            }
        }
    }
}
