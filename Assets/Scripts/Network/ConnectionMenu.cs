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
        GetTransport().SetConnectionData("127.0.0.1", port, "0.0.0.0");

        networkManager.StartHost();
    }

    // Dedicated server: the server runs the game, but nobody plays on it.
    // Everyone (you too) joins as a client, so everyone has the same delay to the server.
    public void StartServerOnly()
    {
        if (networkManager == null || networkManager.IsListening)
            return;

        menuMessage = null;
        LagSimulator.Apply();

        GetTransport().SetConnectionData("0.0.0.0", port, "0.0.0.0");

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

        Debug.Log("Dedicated server listening on UDP port " + port +
                  " (tick rate " + networkManager.NetworkConfig.TickRate + " Hz, " +
                  "lag compensation " + (LagCompensation.Enabled ? "on" : "off") + ")");

        if (ServerSettings.IsDedicated)
        {
            NetworkStatsOverlay stats = GetComponent<NetworkStatsOverlay>();

            if (stats != null)
                stats.StartRecording(ServerSettings.StatsDir);
        }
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
        LagSimulator.Apply();

        GetTransport().SetConnectionData(address, port);

        networkManager.StartClient();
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
        else if (!wasConnected)
        {
            menuMessage =
                "Could not connect to " + address + ":" + port + ".\n" +
                "Is the IP correct, is the other player hosting, and does the firewall allow the game?";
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

        float height = 126f + addresses.Count * 22f;
        GUILayout.BeginArea(new Rect(10f, Screen.height / scale - height - 10f, 260f, height), GUI.skin.box);
        GUILayout.Label("Dedicated server  -  UDP port " + port);
        GUILayout.Label("Players: " + NetworkPlayer.SpawnedCount);
        GUILayout.Label("Join from this PC:  127.0.0.1");
        GUILayout.Label("Join from another PC:");

        foreach (string address in addresses)
            GUILayout.Label("   " + address);

        if (GUILayout.Button("Stop server"))
            Leave();

        GUILayout.EndArea();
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
