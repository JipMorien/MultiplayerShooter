using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The main menu at startup: name, hosting, joining, options, quit.
// A dark panel on the left, with the arena (SceneCamera) visible behind it on the right.
// Added automatically by ConnectionMenu and builds itself in code.
public class MainMenu : MonoBehaviour
{
    private enum Page { Main, Lobbies, Host, Join, Connecting, Options }

    private Canvas canvas;
    private GameObject mainPage;
    private GameObject lobbiesPage;
    private GameObject hostPage;
    private GameObject joinPage;
    private GameObject connectingPage;
    private GameObject optionsPage;

    private GameObject messageBox;
    private TMP_Text messageText;
    private TMP_Text connectingText;
    private TMP_Text hostLagLabel;
    private TMP_Text joinLagLabel;
    private OptionsPanel options;
    private LobbyBrowser lobbies;

    private Page page = Page.Main;
    private bool wasVisible;

    private ConnectionMenu Connection => ConnectionMenu.Instance;

    private void Start()
    {
        Build();
        ShowPage(Page.Main);
    }

    private void Update()
    {
        if (Connection == null)
            return;

        bool visible = !Connection.IsInGame;

        if (visible != wasVisible)
        {
            canvas.gameObject.SetActive(visible);
            // Server without a player: nothing to show health or ammo for.
            SetHudVisible(!visible && !Connection.IsServerOnly);
            wasVisible = visible;
        }

        if (!visible)
            return;

        // The mouse is always free in the menu.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (Connection.IsConnecting && page != Page.Connecting)
        {
            ShowPage(Page.Connecting);
        }
        else if (!Connection.IsConnecting && page == Page.Connecting)
        {
            ShowPage(Page.Main);
        }

        if (page == Page.Lobbies)
        {
            lobbies.Tick();
        }

        if (Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame &&
            page != Page.Main &&
            page != Page.Connecting)
        {
            ShowPage(Page.Main);
        }
    }

    // The HUD (health, ammo, crosshair) doesn't belong in the main menu.
    private static void SetHudVisible(bool visible)
    {
        if (LocalPlayerBinder.Instance == null)
            return;

        Canvas hud = LocalPlayerBinder.Instance.GetComponent<Canvas>();

        if (hud != null)
            hud.enabled = visible;
    }

    private void ShowPage(Page newPage)
    {
        page = newPage;

        mainPage.SetActive(page == Page.Main);
        lobbiesPage.SetActive(page == Page.Lobbies);
        hostPage.SetActive(page == Page.Host);
        joinPage.SetActive(page == Page.Join);
        connectingPage.SetActive(page == Page.Connecting);
        optionsPage.SetActive(page == Page.Options);

        string message = ConnectionMenu.MenuMessage;
        messageBox.SetActive(page == Page.Main && !string.IsNullOrEmpty(message));
        messageText.text = message;

        if (page == Page.Connecting && Connection != null)
        {
            connectingText.text = "Connecting to " + Connection.DisplayAddress + "...";
        }

        if (page == Page.Options)
        {
            options.Refresh();
        }

        if (page == Page.Lobbies)
        {
            lobbies.OnOpened();
        }

        UpdateLagLabels();
    }

    private void UpdateLagLabels()
    {
        hostLagLabel.text = LagSimulator.Current.Name;
        joinLagLabel.text = LagSimulator.Current.Name;
    }

    private void CycleLag(int direction)
    {
        LagSimulator.SetPreset(LagSimulator.PresetIndex + direction);
        UpdateLagLabels();
    }

    // --------------------
    // Building
    // --------------------

    private void Build()
    {
        canvas = UIFactory.CreateCanvas("MainMenu", 100, transform);

        Image dim = UIFactory.Image(canvas.transform, "Dim", new Color(0f, 0f, 0f, 0.25f));
        UIFactory.Stretch(dim.rectTransform);

        // Dark panel on the left, with a gold edge.
        Image panel = UIFactory.Image(canvas.transform, "Panel", UIFactory.PanelColor);
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0f, 0f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 0.5f);
        panelRect.sizeDelta = new Vector2(760f, 0f);
        panelRect.anchoredPosition = Vector2.zero;

        Image edge = UIFactory.Image(panel.transform, "Edge", UIFactory.Accent);
        edge.rectTransform.anchorMin = new Vector2(1f, 0f);
        edge.rectTransform.anchorMax = new Vector2(1f, 1f);
        edge.rectTransform.pivot = new Vector2(1f, 0.5f);
        edge.rectTransform.sizeDelta = new Vector2(4f, 0f);

        RectTransform content = UIFactory.Rect("Content", panel.transform);
        UIFactory.Stretch(content);
        UIFactory.Vertical(content.gameObject, 14f, new RectOffset(80, 80, 80, 50));

        TMP_Text title = UIFactory.Text(content, "MULTIPLAYER\nSHOOTER", 68f, UIFactory.Accent,
            TextAlignmentOptions.TopLeft, FontStyles.Bold);
        title.lineSpacing = -18f;
        UIFactory.Size(title.gameObject, 150f);

        TMP_Text subtitle = UIFactory.Text(content, "Listen server prototype", 22f, UIFactory.TextDim);
        UIFactory.Size(subtitle.gameObject, 30f);

        UIFactory.Spacer(content, 30f);

        mainPage = BuildMainPage(content);
        lobbiesPage = BuildLobbiesPage(content);
        hostPage = BuildHostPage(content);
        joinPage = BuildJoinPage(content);
        connectingPage = BuildConnectingPage(content);
        optionsPage = BuildOptionsPage(content);

        // Pushes the footer to the bottom.
        RectTransform filler = UIFactory.Rect("Filler", content);
        filler.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;

        TMP_Text footer = UIFactory.Text(content, "Esc: back    F3: network stats    F4: lag compensation (host)",
            16f, UIFactory.TextDim);
        UIFactory.Size(footer.gameObject, 24f);

        canvas.gameObject.SetActive(false);
        wasVisible = false;
    }

    private GameObject CreatePage(Transform parent, string name)
    {
        RectTransform page = UIFactory.Rect(name, parent);
        UIFactory.Vertical(page.gameObject, 14f);
        return page.gameObject;
    }

    private GameObject BuildMainPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "MainPage");
        Transform t = page.transform;

        UIFactory.Text(t, "PLAYER NAME", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);
        UIFactory.InputField(t, Connection != null ? Connection.PlayerName : "", "Enter your name...",
            NetworkPlayer.MaxNameLength, value =>
            {
                if (Connection != null)
                    Connection.PlayerName = value;
            });

        UIFactory.Spacer(t, 16f);

        // Red box with the reason for a disconnect or failed join.
        Image box = UIFactory.Image(t, "Message", new Color(0.4f, 0.12f, 0.08f, 0.9f));
        UIFactory.Vertical(box.gameObject, 0f, new RectOffset(18, 18, 12, 12));
        messageText = UIFactory.Text(box.transform, "", 20f, UIFactory.TextColor);
        messageBox = box.gameObject;

        UIFactory.Button(t, "PLAY ONLINE", () => ShowPage(MainMenu.Page.Lobbies), true);
        UIFactory.Button(t, "HOST GAME", () => ShowPage(MainMenu.Page.Host));
        UIFactory.Button(t, "JOIN BY ADDRESS", () => ShowPage(MainMenu.Page.Join));
        UIFactory.Button(t, "OPTIONS", () => ShowPage(MainMenu.Page.Options));
        UIFactory.Button(t, "QUIT", Quit);

        return page;
    }

    private GameObject BuildLobbiesPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "LobbiesPage");
        Transform t = page.transform;

        UIFactory.Header(t, "PLAY ONLINE");

        lobbies = new LobbyBrowser(t, this);

        UIFactory.Spacer(t, 6f);

        RectTransform buttons = UIFactory.Rect("Buttons", t);
        UIFactory.Horizontal(buttons.gameObject, 14f).childForceExpandWidth = true;
        UIFactory.Size(buttons.gameObject, 60f);
        UIFactory.Size(UIFactory.Button(buttons, "REFRESH", () => lobbies.Refresh()).gameObject, 60f, -1f, 1f);
        UIFactory.Size(UIFactory.Button(buttons, "BACK", () => ShowPage(MainMenu.Page.Main)).gameObject, 60f, -1f, 1f);

        return page;
    }

    private GameObject BuildHostPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "HostPage");
        Transform t = page.transform;

        UIFactory.Header(t, "HOST GAME");

        UIFactory.Text(t, "Your PC becomes the server. Friends on the same network join with one of these addresses:",
            20f, UIFactory.TextDim);

        StringBuilder addresses = new StringBuilder();

        if (Connection != null)
        {
            foreach (string address in Connection.GetLocalAddresses())
            {
                addresses.AppendLine(address);
            }
        }

        UIFactory.Text(t, addresses.Length > 0 ? addresses.ToString().TrimEnd() : "No network found",
            24f, UIFactory.Accent, TextAlignmentOptions.Left, FontStyles.Bold);

        UIFactory.Text(t, "Port " + (Connection != null ? Connection.Port : 7777), 18f, UIFactory.TextDim);

        UIFactory.Spacer(t, 10f);
        UIFactory.Text(t, "LAG SIMULATOR (FOR MEASUREMENTS)", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);
        hostLagLabel = UIFactory.Cycler(t, "", () => CycleLag(-1), () => CycleLag(1));

        UIFactory.Spacer(t, 10f);
        UIFactory.Button(t, "START", () => Connection?.Host(), true);

        // For testing a dedicated server on your own PC: this window only runs
        // the server, and you join it from a second window.
        UIFactory.Button(t, "SERVER ONLY - UDP", () => Connection?.StartServerOnly(false), false, 44f, 20f);
        UIFactory.Button(t, "SERVER ONLY - WEBSOCKET", () => Connection?.StartServerOnly(true), false, 44f, 20f);
        UIFactory.Button(t, "BACK", () => ShowPage(MainMenu.Page.Main));

        return page;
    }

    private GameObject BuildJoinPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "JoinPage");
        Transform t = page.transform;

        UIFactory.Header(t, "JOIN BY ADDRESS");

        UIFactory.Text(t, "ADDRESS", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);
        UIFactory.InputField(t, Connection != null ? Connection.Address : "", "e.g. 192.168.0.12  or  ws://127.0.0.1:7777/", 80, value =>
        {
            if (Connection != null)
                Connection.Address = value;
        });

        UIFactory.Text(t, "An IP address joins over UDP (LAN or VPN). A ws:// or wss:// address joins over WebSockets. The host or server shows its address on screen.", 18f, UIFactory.TextDim);

        UIFactory.Spacer(t, 10f);
        UIFactory.Text(t, "LAG SIMULATOR (FOR MEASUREMENTS)", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);
        joinLagLabel = UIFactory.Cycler(t, "", () => CycleLag(-1), () => CycleLag(1));

        UIFactory.Spacer(t, 10f);
        UIFactory.Button(t, "CONNECT", () => Connection?.Join(), true);
        UIFactory.Button(t, "BACK", () => ShowPage(MainMenu.Page.Main));

        return page;
    }

    private GameObject BuildConnectingPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "ConnectingPage");
        Transform t = page.transform;

        UIFactory.Header(t, "CONNECTING");
        connectingText = UIFactory.Text(t, "", 22f, UIFactory.TextColor);

        UIFactory.Spacer(t, 10f);
        UIFactory.Button(t, "CANCEL", () => Connection?.Leave());

        return page;
    }

    private GameObject BuildOptionsPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "OptionsPage");
        Transform t = page.transform;

        options = new OptionsPanel(t);

        UIFactory.Spacer(t, 10f);
        UIFactory.Button(t, "BACK", () => ShowPage(MainMenu.Page.Main));

        return page;
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
