using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Connection logic: hosting, joining, leaving and what happens on a disconnect.
// Sits next to the NetworkManager. The screens themselves are MainMenu and InGameMenu.
// Also adds all the UI that builds itself, so the scene doesn't need changes.
public class ConnectionMenu : MonoBehaviour
{
    public static ConnectionMenu Instance { get; private set; }

    [SerializeField] private string address = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    // A full lobby refuses new players (the -maxPlayers option overrides this).
    [SerializeField] private int maxPlayers = 8;

    // How long notices like "player 2 left" stay on screen.
    [SerializeField] private float noticeDuration = 4f;

    // Kept when the scene reloads after a disconnect.
    private static string lastAddress;
    private static string menuMessage;

    private const string PlayerNameKey = "PlayerName";
    private const string AddressKey = "LastHostAddress";

    private NetworkManager networkManager;
    private bool wasConnected;
    private string disconnectReason;
    private bool returningToMenu;

    private readonly List<string> notices = new List<string>();
    private readonly List<float> noticeTimes = new List<float>();
    private GUIStyle noticeStyle;

    // --------------------
    // For the menus
    // --------------------

    public string Address { get => address; set => address = value; }
    public string PlayerName { get; set; } = "";
    public ushort Port => port;

    public int MaxPlayers => ServerSettings.MaxPlayers > 0 ? ServerSettings.MaxPlayers : maxPlayers;

    public string LobbyName =>
        !string.IsNullOrEmpty(ServerSettings.LobbyName) ? ServerSettings.LobbyName : "Lobby " + port;

    // What Join game is connecting to, as typed (IP or ws:// / wss:// address).
    public string DisplayAddress { get; private set; } = "";

    // Message after a disconnect or failed join, for the main menu.
    public static string MenuMessage => menuMessage;
    public static void ClearMenuMessage() => menuMessage = null;

    public bool IsInGame =>
        networkManager != null &&
        networkManager.IsListening &&
        (networkManager.IsServer || networkManager.IsConnectedClient);

    public bool IsConnecting =>
        networkManager != null &&
        networkManager.IsClient &&
        !networkManager.IsServer &&
        !networkManager.IsConnectedClient;

    public bool IsHost => networkManager != null && networkManager.IsServer;

    // Server without its own player: dedicated server, or "server only" from the menu.
    public bool IsServerOnly => networkManager != null && networkManager.IsServer && !networkManager.IsHost;

    private void Awake()
    {
        Instance = this;

        // Otherwise a build pauses when you alt-tab, and if the host does that
        // the game freezes for everyone.
        Application.runInBackground = true;

        GameSettings.Load();

        address = !string.IsNullOrEmpty(lastAddress)
            ? lastAddress
            : PlayerPrefs.GetString(AddressKey, address);

        PlayerName = PlayerPrefs.GetString(PlayerNameKey, "");

        if (ServerSettings.Port != 0)
            port = ServerSettings.Port;

        if (ServerSettings.LagCompensationOff)
            LagCompensation.Enabled = false;

        // A headless server has no screen: only the stats (for the CSV recording).
        if (ServerSettings.IsDedicated)
        {
            AddIfMissing<NetworkStatsOverlay>();
            return;
        }

        GameObject sceneCamera = GameObject.Find("SceneCamera");

        if (sceneCamera != null && sceneCamera.GetComponent<MenuCamera>() == null)
        {
            sceneCamera.AddComponent<MenuCamera>();
        }

        AddIfMissing<MainMenu>();
        AddIfMissing<InGameMenu>();
        AddIfMissing<NameTags>();
        AddIfMissing<NetworkStatsOverlay>();
        AddIfMissing<Scoreboard>();
        AddIfMissing<MatchHud>();
        AddIfMissing<KillFeed>();

        if (!NetworkStatsOverlay.ExtraLines.Contains(LagCompensation.StatusLine))
        {
            NetworkStatsOverlay.ExtraLines.Add(LagCompensation.StatusLine);
        }

        if (!NetworkStatsOverlay.ExtraLines.Contains(LagSimulator.StatusLine))
        {
            NetworkStatsOverlay.ExtraLines.Add(LagSimulator.StatusLine);
        }
    }

    private void AddIfMissing<T>() where T : Component
    {
        if (GetComponent<T>() == null)
        {
            gameObject.AddComponent<T>();
        }
    }

    private void Start()
    {
        networkManager = NetworkManager.Singleton;

        if (networkManager == null)
            return;

        networkManager.OnClientConnectedCallback += OnClientConnected;
        networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        networkManager.OnClientStopped += OnClientStopped;
        networkManager.OnServerStopped += OnServerStopped;

        if (ServerSettings.IsDedicated && !networkManager.IsListening)
        {
            StartServerOnly();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (networkManager == null)
            return;

        networkManager.OnClientConnectedCallback -= OnClientConnected;
        networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        networkManager.OnClientStopped -= OnClientStopped;
        networkManager.OnServerStopped -= OnServerStopped;
    }

    private void Update()
    {
        // F4: lag compensation on/off. The host does the hit checks, so only there.
        if (Keyboard.current != null &&
            Keyboard.current.f4Key.wasPressedThisFrame &&
            networkManager != null &&
            networkManager.IsServer)
        {
            LagCompensation.Enabled = !LagCompensation.Enabled;
            Debug.Log("Lag compensation: " + (LagCompensation.Enabled ? "on" : "off"));
        }

        // Remove old notices.
        for (int i = notices.Count - 1; i >= 0; i--)
        {
            if (Time.unscaledTime > noticeTimes[i])
            {
                notices.RemoveAt(i);
                noticeTimes.RemoveAt(i);
            }
        }
    }

    // --------------------
    // Hosting, joining, leaving
    // --------------------

    public void Host()
    {
        if (networkManager == null || networkManager.IsListening)
            return;

        menuMessage = null;
        SaveName();
        LagSimulator.Apply();

        // Listen on all network adapters so other PCs can join.
        ConfigureTransport("127.0.0.1", port, "0.0.0.0", false, false, "/");
        EnableApproval();

        networkManager.StartHost();
    }

    // Dedicated server: the server runs the game, but nobody plays on it.
    // Everyone (you too) joins as a client, so everyone has the same delay to the server.
    public void StartServerOnly()
    {
        StartServerOnly(ServerSettings.UseWebSockets);
    }

    // webSockets: listen for WebSockets instead of UDP. Cloudflare Tunnel only carries
    // web traffic, so lobbies that are reachable without the VPN must use this.
    public void StartServerOnly(bool webSockets)
    {
        if (networkManager == null || networkManager.IsListening)
            return;

        menuMessage = null;
        LagSimulator.Apply();

        // No encryption on the server: Cloudflare handles the TLS (wss://) part.
        ConfigureTransport("0.0.0.0", port, "0.0.0.0", webSockets, false, ServerSettings.WebSocketPath);
        EnableApproval();

        if (ServerSettings.IsDedicated)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = ServerSettings.TargetFps;
        }

        if (!networkManager.StartServer())
        {
            Debug.LogError("Could not start the server on port " + port + ". Is the port already in use?");

            if (Application.isBatchMode)
                Application.Quit(1);

            return;
        }

        Debug.Log("Dedicated server \"" + LobbyName + "\" listening on " +
                  (webSockets ? "WebSocket port " + port + " path " + ServerSettings.WebSocketPath : "UDP port " + port) +
                  " (max " + MaxPlayers + " players, tick rate " + networkManager.NetworkConfig.TickRate + " Hz, " +
                  "lag compensation " + (LagCompensation.Enabled ? "on" : "off") + ")");

        PublishLobby(webSockets);

        if (ServerSettings.IsDedicated)
        {
            NetworkStatsOverlay stats = GetComponent<NetworkStatsOverlay>();

            if (stats != null)
                stats.StartRecording(ServerSettings.StatsDir);
        }
    }

    // Port of the lobby list when you start "server only" from the menu, so you
    // can test the lobby list on one PC: http://127.0.0.1:7780/lobbies
    public const int TestLobbyListPort = 7780;

    // Puts this server in the lobby list (and serves the list itself if asked to).
    private void PublishLobby(bool webSockets)
    {
        string publicAddress = ServerSettings.PublicAddress;

        if (string.IsNullOrEmpty(publicAddress))
        {
            publicAddress = webSockets
                ? "ws://127.0.0.1:" + port + ServerSettings.WebSocketPath
                : "127.0.0.1:" + port;
        }

        int listPort = ServerSettings.LobbyListPort;

        if (listPort == 0 && !ServerSettings.IsDedicated)
            listPort = TestLobbyListPort;

        LobbyStatus status = gameObject.AddComponent<LobbyStatus>();
        status.Begin(LobbyName, publicAddress, webSockets, port, listPort);
    }

    // From the lobby list: join with the address the server gave, show its name.
    public void JoinLobby(LobbyInfo lobby)
    {
        if (networkManager == null || networkManager.IsListening || lobby == null)
            return;

        SaveName();
        JoinAddress(lobby.address);
        DisplayAddress = lobby.name;
    }

    public void Join()
    {
        if (networkManager == null || networkManager.IsListening)
            return;

        menuMessage = null;
        address = address.Trim();
        lastAddress = address;
        PlayerPrefs.SetString(AddressKey, address);
        SaveName();

        JoinAddress(address);
    }

    // Accepts three kinds of address:
    //   192.168.0.12 (or 192.168.0.12:7778)  -> UDP, LAN or VPN
    //   ws://127.0.0.1:8001/lobby1           -> WebSocket without TLS (testing)
    //   wss://play.gamedoc.tech/lobby1       -> WebSocket with TLS (through Cloudflare)
    public void JoinAddress(string target)
    {
        if (networkManager == null || networkManager.IsListening)
            return;

        menuMessage = null;
        DisplayAddress = target;
        LagSimulator.Apply();

        if (target.StartsWith("ws://", System.StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("wss://", System.StringComparison.OrdinalIgnoreCase))
        {
            if (!System.Uri.TryCreate(target, System.UriKind.Absolute, out System.Uri uri))
            {
                FailJoin("\"" + target + "\" is not a valid address.");
                return;
            }

            bool secure = uri.Scheme == "wss";
            ushort wsPort = (ushort)(uri.IsDefaultPort ? (secure ? 443 : 80) : uri.Port);
            string path = string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath;

            ConfigureTransport(uri.Host, wsPort, null, true, secure, path);
        }
        else
        {
            string host = target;
            ushort udpPort = port;
            int colon = target.LastIndexOf(':');

            // "ip:port", but not an IPv6 address (which has several colons).
            if (colon > 0 && target.IndexOf(':') == colon &&
                ushort.TryParse(target.Substring(colon + 1), out ushort parsedPort))
            {
                host = target.Substring(0, colon);
                udpPort = parsedPort;
            }

            ConfigureTransport(host, udpPort, null, false, false, "/");
        }

        // Client and server must have the same NetworkConfig: with approval on,
        // the connection request has an extra field, and the server rejects a
        // request without it ("NetworkConfig mismatch").
        EnableApproval();
        networkManager.StartClient();
    }

    private void FailJoin(string message)
    {
        menuMessage = message;
        ReturnToMenu();
    }

    // The transport keeps its settings between sessions, so set everything every time.
    private void ConfigureTransport(string connectAddress, ushort connectPort, string listenAddress,
        bool webSockets, bool secure, string webSocketPath)
    {
        UnityTransport transport = GetTransport();

        transport.UseWebSockets = webSockets;
        transport.UseEncryption = secure;

        // The certificate must belong to this hostname (Cloudflare's certificate for the domain).
        if (secure)
            transport.SetClientSecrets(connectAddress);

        transport.SetConnectionData(true, connectAddress, connectPort, listenAddress);

        // SetConnectionData clears the WebSocket path, so set it afterwards.
        UnityTransport.ConnectionAddressData data = transport.ConnectionData;
        data.WebSocketPath = string.IsNullOrEmpty(webSocketPath) ? "/" : webSocketPath;
        transport.ConnectionData = data;
    }

    // --------------------
    // Player limit
    // --------------------

    private void EnableApproval()
    {
        networkManager.NetworkConfig.ConnectionApproval = true;
        networkManager.ConnectionApprovalCallback = ApproveConnection;
    }

    // Runs on the server for every player that wants to join (the host's own player too).
    private void ApproveConnection(
        NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response)
    {
        int players = networkManager.ConnectedClientsIds.Count;

        response.Approved = players < MaxPlayers;
        response.CreatePlayerObject = true;
        response.Pending = false;

        if (!response.Approved)
        {
            response.Reason = "This lobby is full (" + players + "/" + MaxPlayers + " players).";
            Debug.Log("Refused a player: lobby full (" + players + "/" + MaxPlayers + ")");
        }
    }

    // Back to the main menu (also cancels a connection attempt).
    public void Leave()
    {
        ReturnToMenu();
    }

    // The name is saved for the next time you open the game.
    private void SaveName()
    {
        PlayerName = (PlayerName ?? "").Trim();
        NetworkPlayer.LocalName = PlayerName;
        PlayerPrefs.SetString(PlayerNameKey, PlayerName);
        PlayerPrefs.Save();
    }

    // --------------------
    // Connection
    // --------------------

    private void OnClientConnected(ulong clientId)
    {
        if (clientId == networkManager.LocalClientId)
        {
            wasConnected = true;
        }

        // The join notice comes once the name has arrived (NetworkPlayer.SetNameRpc).
    }

    private void OnClientDisconnected(ulong clientId)
    {
        // On the host: someone else left. Netcode cleans up their player itself.
        if (networkManager.IsServer && clientId != NetworkManager.ServerClientId)
        {
            AddNotice(NameOf(clientId) + " left the game");
            return;
        }

        // On the client: store the reason before Netcode shuts down.
        disconnectReason = networkManager.DisconnectReason;
    }

    // Fires when this PC stops hosting or loses the connection.
    private void OnClientStopped(bool wasHost)
    {
        if (returningToMenu)
            return;

        if (wasHost)
        {
            menuMessage = "You stopped hosting.";
        }
        else if (!wasConnected && !string.IsNullOrEmpty(disconnectReason))
        {
            // Refused by the server, e.g. a full lobby.
            menuMessage = disconnectReason;
        }
        else if (!wasConnected)
        {
            menuMessage =
                "Could not connect to " + DisplayAddress + ".\n" +
                "Is the address correct, is the server running, and does the firewall allow the game?";
        }
        else
        {
            menuMessage = string.IsNullOrEmpty(disconnectReason)
                ? "The connection to the host was lost."
                : "Disconnected: " + disconnectReason;
        }

        ReturnToMenu();
    }

    // Only for a server without its own player (with a player, OnClientStopped handles it).
    private void OnServerStopped(bool wasHost)
    {
        if (wasHost || returningToMenu)
            return;

        Debug.Log("Server stopped.");

        if (Application.isBatchMode)
        {
            Application.Quit();
            return;
        }

        menuMessage = "You stopped the server.";
        ReturnToMenu();
    }

    // Reloading the scene is the simplest way to reset everything cleanly
    // (HUD, camera, players). The NetworkManager survives a scene load, so
    // destroy it first, otherwise there will be two.
    private void ReturnToMenu()
    {
        if (returningToMenu)
            return;

        returningToMenu = true;

        if (networkManager != null && networkManager.IsListening)
        {
            networkManager.Shutdown();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (networkManager != null)
        {
            Destroy(networkManager.gameObject);
        }

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // Name of a player who is (still) in the game, otherwise their number.
    private static string NameOf(ulong clientId)
    {
        foreach (NetworkPlayer player in NetworkPlayer.All)
        {
            if (player != null && player.OwnerClientId == clientId)
                return player.DisplayName;
        }

        if (NetworkPlayer.LastKnownNames.TryGetValue(clientId, out string name))
            return name;

        return "Player " + clientId;
    }

    public void AddNotice(string text)
    {
        Debug.Log(text);
        notices.Add(text);
        noticeTimes.Add(Time.unscaledTime + noticeDuration);
    }

    // Notices top left, only while playing.
    private void OnGUI()
    {
        if (IsServerOnly)
            DrawServerPanel();

        if (notices.Count == 0 || !IsInGame)
            return;

        if (noticeStyle == null)
        {
            noticeStyle = new GUIStyle(GUI.skin.box) { fontSize = 13, alignment = TextAnchor.MiddleLeft };
            noticeStyle.padding = new RectOffset(10, 10, 6, 6);
        }

        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        GUILayout.BeginArea(new Rect(10f, 10f, 320f, 200f));

        foreach (string notice in notices)
        {
            GUILayout.Label(notice, noticeStyle);
        }

        GUILayout.EndArea();
    }

    // Small panel bottom left when this window is a server without a player.
    private void DrawServerPanel()
    {
        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        // Which address to type in Join game: this PC itself, or this PC on the network.
        List<string> addresses = GetLocalAddresses();

        UnityTransport transport = GetTransport();
        bool webSockets = transport != null && transport.UseWebSockets;
        string path = webSockets ? transport.ConnectionData.WebSocketPath : "";

        float height = 126f + addresses.Count * 22f;
        GUILayout.BeginArea(new Rect(10f, Screen.height / scale - height - 10f, 300f, height), GUI.skin.box);
        GUILayout.Label("Dedicated server  -  " + (webSockets ? "WebSocket" : "UDP") + " port " + port);
        GUILayout.Label("Players: " + NetworkPlayer.SpawnedCount + " / " + MaxPlayers);
        GUILayout.Label("Join from this PC:  " + JoinString("127.0.0.1", webSockets, path));
        GUILayout.Label("Join from another PC:");

        foreach (string address in addresses)
            GUILayout.Label("   " + JoinString(address, webSockets, path));

        if (GUILayout.Button("Stop server"))
            Leave();

        GUILayout.EndArea();
    }

    // What to type in Join game for this server. A WebSocket server needs the full address.
    // host may be "ip  (adapter name)" from GetLocalAddresses.
    private string JoinString(string host, bool webSockets, string path)
    {
        if (!webSockets)
            return host;

        int space = host.IndexOf(' ');
        string ip = space > 0 ? host.Substring(0, space) : host;
        string adapter = space > 0 ? host.Substring(space) : "";

        return "ws://" + ip + ":" + port + path + adapter;
    }

    // --------------------
    // Network
    // --------------------

    private List<string> localAddresses;

    // IPv4 addresses of all active network adapters, so the host knows
    // which IP to give to friends.
    public List<string> GetLocalAddresses()
    {
        if (localAddresses != null)
            return localAddresses;

        localAddresses = new List<string>();

        foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (UnicastIPAddressInformation info in adapter.GetIPProperties().UnicastAddresses)
            {
                if (info.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    localAddresses.Add(info.Address + "  (" + adapter.Name + ")");
                }
            }
        }

        return localAddresses;
    }

    private UnityTransport GetTransport()
    {
        return networkManager.GetComponent<UnityTransport>();
    }
}
