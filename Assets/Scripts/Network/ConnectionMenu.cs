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
