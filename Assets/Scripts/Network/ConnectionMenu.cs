using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Simpel menu om te hosten of te joinen. Zit naast de NetworkManager.
// Later vervangen door het echte lobbyscherm.
public class ConnectionMenu : MonoBehaviour
{
    [SerializeField] private string address = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    // Hoe lang meldingen als "speler 2 is weggegaan" in beeld blijven.
    [SerializeField] private float noticeDuration = 4f;

    // Blijven bewaard als de scene opnieuw geladen wordt na een disconnect.
    private static string lastAddress;
    private static string menuMessage;

    private const string PlayerNameKey = "PlayerName";
    private string playerName = "";

    private NetworkManager networkManager;
    private bool wasConnected;
    private string disconnectReason;
    private bool returningToMenu;

    private readonly List<string> notices = new List<string>();
    private readonly List<float> noticeTimes = new List<float>();

    private void Awake()
    {
        // Anders pauzeert een build als je alt-tabt, en als de host dat doet
        // bevriest het spel voor iedereen.
        Application.runInBackground = true;

        if (!string.IsNullOrEmpty(lastAddress))
        {
            address = lastAddress;
        }

        playerName = PlayerPrefs.GetString(PlayerNameKey, "");

        // Naamlabels boven andere spelers.
        if (GetComponent<NameTags>() == null)
        {
            gameObject.AddComponent<NameTags>();
        }

        // Stats-overlay (F3) en CSV-opname (F5), zonder dat de scene aangepast hoeft.
        if (GetComponent<NetworkStatsOverlay>() == null)
        {
            gameObject.AddComponent<NetworkStatsOverlay>();
        }

        // Scoreboard (Tab).
        if (GetComponent<Scoreboard>() == null)
        {
            gameObject.AddComponent<Scoreboard>();
        }

        // Timer en eindscherm van de match.
        if (GetComponent<MatchHud>() == null)
        {
            gameObject.AddComponent<MatchHud>();
        }

        // Kill feed rechtsboven.
        if (GetComponent<KillFeed>() == null)
        {
            gameObject.AddComponent<KillFeed>();
        }

        if (!NetworkStatsOverlay.ExtraLines.Contains(LagCompensation.StatusLine))
        {
            NetworkStatsOverlay.ExtraLines.Add(LagCompensation.StatusLine);
        }

        if (!NetworkStatsOverlay.ExtraLines.Contains(LagSimulator.StatusLine))
        {
            NetworkStatsOverlay.ExtraLines.Add(LagSimulator.StatusLine);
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
        if (networkManager == null)
            return;

        networkManager.OnClientConnectedCallback -= OnClientConnected;
        networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        networkManager.OnClientStopped -= OnClientStopped;
    }

    private void Update()
    {
        // F4: lag compensation aan/uit. De host doet de hit-controle, dus alleen daar.
        if (Keyboard.current != null &&
            Keyboard.current.f4Key.wasPressedThisFrame &&
            networkManager != null &&
            networkManager.IsServer)
        {
            LagCompensation.Enabled = !LagCompensation.Enabled;
            Debug.Log("Lag compensation: " + (LagCompensation.Enabled ? "aan" : "uit"));
        }

        // Oude meldingen weghalen.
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
    // Verbinding
    // --------------------

    private void OnClientConnected(ulong clientId)
    {
        if (clientId == networkManager.LocalClientId)
        {
            wasConnected = true;
        }
        else if (networkManager.IsServer)
        {
            AddNotice("Speler " + clientId + " is gejoind");
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        // Op de host: iemand anders is weggegaan. Netcode ruimt zijn speler zelf op.
        if (networkManager.IsServer && clientId != NetworkManager.ServerClientId)
        {
            AddNotice(NameOf(clientId) + " heeft het spel verlaten");
            return;
        }

        // Op de client: de reden bewaren voordat Netcode afsluit.
        disconnectReason = networkManager.DisconnectReason;
    }

    // Gaat af als deze pc stopt met hosten of de verbinding kwijt is.
    private void OnClientStopped(bool wasHost)
    {
        if (returningToMenu)
            return;

        if (wasHost)
        {
            menuMessage = "Je bent gestopt met hosten.";
        }
        else if (!wasConnected)
        {
            menuMessage =
                "Kon niet verbinden met " + address + ":" + port + ".\n" +
                "Klopt het IP, host de ander al, en laat de firewall het spel door?";
        }
        else
        {
            menuMessage = string.IsNullOrEmpty(disconnectReason)
                ? "De verbinding met de host is verbroken."
                : "Verbinding verbroken: " + disconnectReason;
        }

        ReturnToMenu();
    }

    // De scene opnieuw laden is de simpelste manier om alles netjes te resetten
    // (HUD, camera, spelers). De NetworkManager overleeft een scene load, dus die
    // eerst weggooien, anders staan er straks twee.
    private void ReturnToMenu()
    {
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

    // Naam van een speler die (nog) in het spel is, anders zijn nummer.
    private static string NameOf(ulong clientId)
    {
        foreach (NetworkPlayer player in NetworkPlayer.All)
        {
            if (player != null && player.OwnerClientId == clientId)
                return player.DisplayName;
        }

        if (NetworkPlayer.LastKnownNames.TryGetValue(clientId, out string name))
            return name;

        return "Speler " + clientId;
    }

    // De naam blijft bewaard voor de volgende keer dat je het spel opent.
    private void SaveName()
    {
        playerName = playerName.Trim();
        NetworkPlayer.LocalName = playerName;
        PlayerPrefs.SetString(PlayerNameKey, playerName);
        PlayerPrefs.Save();
    }

    private void AddNotice(string text)
    {
        Debug.Log(text);
        notices.Add(text);
        noticeTimes.Add(Time.unscaledTime + noticeDuration);
    }

    // --------------------
    // Menu
    // --------------------

    private void OnGUI()
    {
        if (networkManager == null)
            return;

        // Groter maken op hoge resoluties.
        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        GUILayout.BeginArea(new Rect(10f, 10f, 320f, 400f));

        if (networkManager.IsServer)
        {
            GUILayout.Label("Host op poort " + port);

            // Zodat de host weet welk IP hij aan vrienden moet geven.
            foreach (string ip in GetLocalAddresses())
            {
                GUILayout.Label("Deel: " + ip);
            }

            DrawLeaveButton("Stop met hosten");
        }
        else if (networkManager.IsClient)
        {
            GUILayout.Label(
                networkManager.IsConnectedClient
                    ? "Verbonden met " + address
                    : "Verbinden met " + address + "..."
            );

            DrawLeaveButton(networkManager.IsConnectedClient ? "Verlaten" : "Annuleren");
        }
        else
        {
            if (!string.IsNullOrEmpty(menuMessage))
            {
                GUILayout.Box(menuMessage);
            }

            GUILayout.Label("Listen server prototype");

            GUILayout.Label("Naam:");
            playerName = GUILayout.TextField(playerName, NetworkPlayer.MaxNameLength);

            GUILayout.Label("Host IP:");
            address = GUILayout.TextField(address);

            // Slechte verbinding nabootsen, om te meten op een lokaal netwerk.
            GUILayout.BeginHorizontal();
            GUILayout.Label("Lag simulator:", GUILayout.Width(95f));

            if (GUILayout.Button("<", GUILayout.Width(25f)))
                LagSimulator.SetPreset(LagSimulator.PresetIndex - 1);

            GUILayout.Label(LagSimulator.Current.Name, GUILayout.Width(150f));

            if (GUILayout.Button(">", GUILayout.Width(25f)))
                LagSimulator.SetPreset(LagSimulator.PresetIndex + 1);

            GUILayout.EndHorizontal();

            if (GUILayout.Button("Host"))
            {
                menuMessage = null;
                SaveName();
                LagSimulator.Apply();

                // Luister op alle netwerkkaarten zodat andere pc's kunnen joinen.
                GetTransport()
                    .SetConnectionData("127.0.0.1", port, "0.0.0.0");

                networkManager.StartHost();
            }

            if (GUILayout.Button("Join"))
            {
                menuMessage = null;
                lastAddress = address;
                SaveName();
                LagSimulator.Apply();

                GetTransport()
                    .SetConnectionData(address, port);

                networkManager.StartClient();
            }
        }

        foreach (string notice in notices)
        {
            GUILayout.Box(notice);
        }

        GUILayout.EndArea();
    }

    // Alleen zichtbaar als de muis vrij is (pauzemenu open of nog aan het verbinden).
    private void DrawLeaveButton(string label)
    {
        if (Cursor.lockState == CursorLockMode.Locked)
            return;

        if (GUILayout.Button(label, GUILayout.Width(140f)))
        {
            ReturnToMenu();
        }
    }

    private List<string> localAddresses;

    // IPv4-adressen van alle actieve netwerkkaarten (Wi-Fi, ethernet, Tailscale/Radmin).
    private List<string> GetLocalAddresses()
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

            foreach (UnicastIPAddressInformation address in adapter.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    localAddresses.Add(address.Address + "  (" + adapter.Name + ")");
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
