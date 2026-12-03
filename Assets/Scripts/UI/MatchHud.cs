using UnityEngine;

// Bovenaan in het midden: resterende tijd en het doel.
// Als de match voorbij is: de winnaar, met het scoreboard eronder
// en een aftelling tot de nieuwe ronde.
// Wordt automatisch toegevoegd door ConnectionMenu.
public class MatchHud : MonoBehaviour
{
    private GUIStyle timerStyle;
    private GUIStyle goalStyle;
    private GUIStyle winnerStyle;
    private GUIStyle subStyle;

    private void OnGUI()
    {
        NetworkPlayer host = NetworkPlayer.Host;

        if (host == null || NetworkPlayer.Local == null)
            return;

        CreateStyles();

        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float screenWidth = Screen.width / scale;

        if (host.MatchOver)
        {
            DrawEndScreen(host, screenWidth);
            return;
        }

        int seconds = Mathf.CeilToInt(host.MatchTimeLeft);
        string time = (seconds / 60) + ":" + (seconds % 60).ToString("00");

        // Laatste 30 seconden in het rood.
        timerStyle.normal.textColor = seconds <= 30 ? new Color(1f, 0.4f, 0.3f) : Color.white;

        GUI.Label(new Rect(0f, 8f, screenWidth, 30f), time, timerStyle);
        GUI.Label(new Rect(0f, 34f, screenWidth, 20f), "Eerste tot " + host.KillsToWin + " kills", goalStyle);
    }

    // Het scoreboard (Scoreboard.cs) staat er tijdens het eindscherm automatisch onder.
    private void DrawEndScreen(NetworkPlayer host, float screenWidth)
    {
        bool youWon = host.WinnerName == NetworkPlayer.Local.DisplayName;

        winnerStyle.normal.textColor = youWon ? new Color(1f, 0.82f, 0.4f) : Color.white;

        GUI.Label(new Rect(0f, 14f, screenWidth, 40f),
            youWon ? "JIJ WINT!" : "WINNAAR: " + host.WinnerName, winnerStyle);

        GUI.Label(new Rect(0f, 52f, screenWidth, 20f),
            "Nieuwe ronde over " + Mathf.CeilToInt(host.RestartIn) + " s", subStyle);
    }

    private void CreateStyles()
    {
        if (timerStyle != null)
            return;

        timerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 22
        };

        goalStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };
        goalStyle.normal.textColor = new Color(1f, 1f, 1f, 0.75f);

        winnerStyle = new GUIStyle(timerStyle) { fontSize = 30 };

        subStyle = new GUIStyle(goalStyle) { fontSize = 14 };
    }
}
