using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// The "Play online" page: fetches the lobby list over HTTP and shows one row
// per lobby with a Join button. Refreshes by itself while the page is open.
// Built by MainMenu, like OptionsPanel.
public class LobbyBrowser
{
    public const string DefaultListUrl = "https://play.gamedoc.tech/lobbies";
    private const string ListUrlKey = "LobbyListUrl";
    private const float RefreshInterval = 5f;
    private const int MaxRows = 6;

    private readonly MonoBehaviour runner;
    private readonly Transform rows;
    private readonly TMP_Text status;

    private string listUrl;
    private bool loading;
    private float nextRefresh;

    private static ConnectionMenu Connection => ConnectionMenu.Instance;

    public LobbyBrowser(Transform parent, MonoBehaviour runner)
    {
        this.runner = runner;
        listUrl = PlayerPrefs.GetString(ListUrlKey, DefaultListUrl);

        status = UIFactory.Text(parent, "", 20f, UIFactory.TextDim);
        UIFactory.Size(status.gameObject, 28f);

        RectTransform list = UIFactory.Rect("Lobbies", parent);
        UIFactory.Vertical(list.gameObject, 8f);
        rows = list;

        UIFactory.Spacer(parent, 6f);

        // Where the list comes from. Normally left alone; for a test on your
        // own PC: http://127.0.0.1:7780/lobbies
        UIFactory.Text(parent, "SERVER LIST", 16f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);
        UIFactory.InputField(parent, listUrl, DefaultListUrl, 120, value =>
        {
            listUrl = value.Trim();
            PlayerPrefs.SetString(ListUrlKey, listUrl);
        });
    }

    // Called every frame while the page is open.
    public void Tick()
    {
        if (!loading && Time.unscaledTime >= nextRefresh)
            Refresh();
    }

    public void Refresh()
    {
        if (loading)
            return;

        runner.StartCoroutine(Fetch());
    }

    private IEnumerator Fetch()
    {
        loading = true;

        string url = string.IsNullOrEmpty(listUrl) ? DefaultListUrl : listUrl;

        if (rows.childCount == 0)
            status.text = "Looking for lobbies...";

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 5;
            yield return request.SendWebRequest();

            loading = false;
            nextRefresh = Time.unscaledTime + RefreshInterval;

            // The page may have been rebuilt or closed in the meantime.
            if (rows == null)
                yield break;

            if (request.result != UnityWebRequest.Result.Success)
            {
                ClearRows();
                status.text = "Could not reach the lobby list (" + request.error + ").";
                yield break;
            }

            LobbyList list = null;

            try
            {
                list = JsonUtility.FromJson<LobbyList>(request.downloadHandler.text);
            }
            catch (System.Exception)
            {
                // Not our JSON, e.g. an error page from the tunnel.
            }

            if (list == null || list.lobbies == null)
            {
                ClearRows();
                status.text = "The lobby list sent something unexpected.";
                yield break;
            }

            Show(list.lobbies);
        }
    }

    private void Show(LobbyInfo[] lobbies)
    {
        ClearRows();

        if (lobbies.Length == 0)
        {
            status.text = "No lobbies online right now.";
            return;
        }

        int players = 0;
        foreach (LobbyInfo lobby in lobbies)
            players += lobby.players;

        status.text = lobbies.Length + (lobbies.Length == 1 ? " lobby, " : " lobbies, ") +
                      players + (players == 1 ? " player online" : " players online");

        for (int i = 0; i < lobbies.Length && i < MaxRows; i++)
            AddRow(lobbies[i]);
    }

    private void AddRow(LobbyInfo lobby)
    {
        Image row = UIFactory.Image(rows, "Lobby " + lobby.name, UIFactory.PanelLight);
        HorizontalLayoutGroup layout = UIFactory.Horizontal(row.gameObject, 12f);
        layout.padding = new RectOffset(18, 10, 8, 8);
        UIFactory.Size(row.gameObject, 70f);

        RectTransform info = UIFactory.Rect("Info", row.transform);
        VerticalLayoutGroup infoLayout = UIFactory.Vertical(info.gameObject, 0f);
        infoLayout.childAlignment = TextAnchor.MiddleLeft;
        UIFactory.Size(info.gameObject, -1f, -1f, 1f);

        TMP_Text name = UIFactory.Text(info, lobby.name, 22f, UIFactory.TextColor,
            TextAlignmentOptions.Left, FontStyles.Bold);
        name.textWrappingMode = TextWrappingModes.NoWrap;
        name.overflowMode = TextOverflowModes.Ellipsis;

        UIFactory.Text(info, Details(lobby), 16f, UIFactory.TextDim);

        bool full = lobby.IsFull;
        Button join = UIFactory.Button(row.transform, full ? "FULL" : "JOIN",
            () => Connection?.JoinLobby(lobby), !full, 50f, 20f);
        UIFactory.Size(join.gameObject, 50f, 120f);
        join.interactable = !full;
    }

    private static string Details(LobbyInfo lobby)
    {
        string time = lobby.matchOver
            ? "new round soon"
            : (lobby.timeLeft / 60) + ":" + (lobby.timeLeft % 60).ToString("00") + " left";

        string transport = lobby.transport == "ws" ? "WebSocket" : "UDP";

        return lobby.players + "/" + lobby.maxPlayers + " players   |   " + time + "   |   " + transport;
    }

    private void ClearRows()
    {
        for (int i = rows.childCount - 1; i >= 0; i--)
        {
            Transform child = rows.GetChild(i);
            child.SetParent(null);
            Object.Destroy(child.gameObject);
        }
    }

    // Opening the page shows the newest list straight away.
    public void OnOpened()
    {
        nextRefresh = 0f;
    }
}
