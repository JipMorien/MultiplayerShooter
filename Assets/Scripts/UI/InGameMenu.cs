using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The Esc menu while playing: resume, choose kit, options, leave.
// The game keeps running (multiplayer), only your input is off.
// Opening/closing goes through PauseMenuController; this script is only the screen.
// Added automatically by ConnectionMenu and builds itself in code.
public class InGameMenu : MonoBehaviour
{
    public static InGameMenu Instance { get; private set; }

    private enum Page { Main, Kits, Options }

    private Canvas canvas;
    private GameObject mainPage;
    private GameObject kitsPage;
    private GameObject optionsPage;

    private TMP_Text hostInfo;
    private TMP_Text leaveLabel;
    private TMP_Text kitInfo;
    private OptionsPanel options;

    private readonly List<KeyValuePair<KitData, Button>> kitButtons = new List<KeyValuePair<KitData, Button>>();

    private Page page = Page.Main;

    public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        Build();
        canvas.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void Show()
    {
        if (canvas == null)
            return;

        canvas.gameObject.SetActive(true);
        ShowPage(Page.Main);
    }

    public void Hide()
    {
        if (canvas != null)
            canvas.gameObject.SetActive(false);
    }

    // Esc on a sub-page goes back to the main page. Returns false if
    // you were already on the main page (then PauseMenuController closes the menu).
    public bool Back()
    {
        if (page == Page.Main)
            return false;

        ShowPage(Page.Main);
        return true;
    }

    private void ShowPage(Page newPage)
    {
        page = newPage;

        mainPage.SetActive(page == Page.Main);
        kitsPage.SetActive(page == Page.Kits);
        optionsPage.SetActive(page == Page.Options);

        ConnectionMenu connection = ConnectionMenu.Instance;
        bool isHost = connection != null && connection.IsHost;

        hostInfo.gameObject.SetActive(page == Page.Main && isHost);
        leaveLabel.text = isHost ? "STOP HOSTING" : "LEAVE GAME";

        if (isHost)
        {
            StringBuilder text = new StringBuilder("Friends join via:  ");
            List<string> addresses = connection.GetLocalAddresses();
            text.Append(addresses.Count > 0 ? addresses[0] : "-");
            hostInfo.text = text.ToString();
        }

        if (page == Page.Kits)
            RefreshKits();

        if (page == Page.Options)
            options.Refresh();
    }

    // --------------------
    // Kits
    // --------------------

    private void SelectKit(KitData kit)
    {
        NetworkPlayer local = NetworkPlayer.Local;

        if (local == null)
            return;

        local.WeaponManager.SelectKit(kit);

        // Just spawned and haven't shot yet: switch right away instead of at the next respawn.
        if (local.IsSpawnProtected && !local.Health.IsDead)
        {
            local.WeaponManager.ApplyPendingKit();
        }

        RefreshKits();
    }

    private void RefreshKits()
    {
        NetworkPlayer local = NetworkPlayer.Local;
        WeaponManager weapons = local != null ? local.WeaponManager : null;

        bool instant = local != null && local.IsSpawnProtected && !local.Health.IsDead;
        kitInfo.text = instant
            ? "You just spawned: your new kit is active right away."
            : "Your new kit becomes active on your next respawn.";

        foreach (KeyValuePair<KitData, Button> pair in kitButtons)
        {
            KitData kit = pair.Key;
            string status = "";

            if (weapons != null && weapons.PendingKit == kit)
                status = "   <color=#FFB852>NEXT SPAWN</color>";
            else if (weapons != null && weapons.ActiveKit == kit && weapons.PendingKit == null)
                status = "   <color=#FFB852>ACTIVE</color>";

            UIFactory.SetButtonLabel(pair.Value, KitLabel(kit) + status);
        }
    }

    private static string KitLabel(KitData kit)
    {
        string main = kit.mainWeapon != null ? kit.mainWeapon.weaponName : "-";
        string secondary = kit.secondaryWeapon != null ? kit.secondaryWeapon.weaponName : "-";
        string name = string.IsNullOrEmpty(kit.kitName) ? kit.name : kit.kitName;

        return name.ToUpper() + "\n<size=65%><color=#F5EDE08C>" + main + "  +  " + secondary + "</color></size>";
    }

    // --------------------
    // Building
    // --------------------

    private void Build()
    {
        canvas = UIFactory.CreateCanvas("InGameMenu", 110, transform);

        Image dim = UIFactory.Image(canvas.transform, "Dim", new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Stretch(dim.rectTransform);

        Image panel = UIFactory.Image(canvas.transform, "Panel", UIFactory.PanelColor);
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(720f, 0f);

        UIFactory.Vertical(panel.gameObject, 14f, new RectOffset(56, 56, 48, 48));

        // The panel grows with the content of the page.
        ContentSizeFitter fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Gold line at the top.
        Image edge = UIFactory.Image(panel.transform, "Edge", UIFactory.Accent);
        edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        edge.rectTransform.anchorMin = new Vector2(0f, 1f);
        edge.rectTransform.anchorMax = new Vector2(1f, 1f);
        edge.rectTransform.pivot = new Vector2(0.5f, 1f);
        edge.rectTransform.sizeDelta = new Vector2(0f, 4f);

        mainPage = BuildMainPage(panel.transform);
        kitsPage = BuildKitsPage(panel.transform);
        optionsPage = BuildOptionsPage(panel.transform);
    }

    private static GameObject CreatePage(Transform parent, string name)
    {
        RectTransform page = UIFactory.Rect(name, parent);
        UIFactory.Vertical(page.gameObject, 14f);
        return page.gameObject;
    }

    private GameObject BuildMainPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "MainPage");
        Transform t = page.transform;

        UIFactory.Header(t, "MENU");

        hostInfo = UIFactory.Text(t, "", 20f, UIFactory.TextDim);

        UIFactory.Spacer(t, 6f);
        UIFactory.Button(t, "RESUME", Resume, true);
        UIFactory.Button(t, "CHOOSE KIT", () => ShowPage(InGameMenu.Page.Kits));
        UIFactory.Button(t, "OPTIONS", () => ShowPage(InGameMenu.Page.Options));

        Button leave = UIFactory.Button(t, "LEAVE GAME", () => ConnectionMenu.Instance?.Leave());
        leaveLabel = leave.GetComponentInChildren<TMP_Text>();

        return page;
    }

    private GameObject BuildKitsPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "KitsPage");
        Transform t = page.transform;

        UIFactory.Header(t, "CHOOSE YOUR KIT");
        kitInfo = UIFactory.Text(t, "", 20f, UIFactory.TextDim);

        UIFactory.Spacer(t, 6f);

        foreach (KitData kit in KitRegistry.All)
        {
            KitData captured = kit;
            Button button = UIFactory.Button(t, KitLabel(kit), () => SelectKit(captured), false, 76f, 24f);
            kitButtons.Add(new KeyValuePair<KitData, Button>(kit, button));
        }

        UIFactory.Spacer(t, 6f);
        UIFactory.Button(t, "BACK", () => ShowPage(InGameMenu.Page.Main));

        return page;
    }

    private GameObject BuildOptionsPage(Transform parent)
    {
        GameObject page = CreatePage(parent, "OptionsPage");
        Transform t = page.transform;

        options = new OptionsPanel(t);

        UIFactory.Spacer(t, 10f);
        UIFactory.Button(t, "BACK", () => ShowPage(InGameMenu.Page.Main));

        return page;
    }

    private static void Resume()
    {
        if (PauseMenuController.Instance != null)
            PauseMenuController.Instance.CloseMenu();
    }
}
