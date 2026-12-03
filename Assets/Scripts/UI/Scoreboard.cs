using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Hold Tab for the scoreboard: kills, deaths and ping per player.
// Added automatically by ConnectionMenu.
public class Scoreboard : MonoBehaviour
{
    private readonly List<NetworkPlayer> sorted = new List<NetworkPlayer>();

    private GUIStyle headerStyle;
    private GUIStyle rowStyle;
    private GUIStyle ownRowStyle;

    // Open with Tab, and always on the end screen of a match.
    private bool IsOpen =>
        NetworkPlayer.All.Count > 0 &&
        (NetworkPlayer.IsMatchOver ||
         (Keyboard.current != null && Keyboard.current.tabKey.isPressed));

    private void OnGUI()
    {
        if (!IsOpen)
            return;

        CreateStyles();

        // Most kills at the top, on a tie the fewest deaths.
        sorted.Clear();
        sorted.AddRange(NetworkPlayer.All);
        sorted.RemoveAll(p => p == null);
        sorted.Sort((a, b) =>
            a.Kills != b.Kills ? b.Kills.CompareTo(a.Kills) : a.Deaths.CompareTo(b.Deaths));

        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        float width = 360f;
        float height = 50f + sorted.Count * 24f;
        float x = (Screen.width / scale - width) / 2f;
        float y = 80f;

        GUILayout.BeginArea(new Rect(x, y, width, height), GUI.skin.box);

        DrawRow("Player", "Kills", "Deaths", "Ping", headerStyle);

        foreach (NetworkPlayer player in sorted)
        {
            DrawRow(
                player.DisplayName,
                player.Kills.ToString(),
                player.Deaths.ToString(),
                player.OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId
                    ? "host"
                    : player.PingMs + " ms",
                player.IsOwner ? ownRowStyle : rowStyle);
        }

        GUILayout.EndArea();
    }

    private void DrawRow(string name, string kills, string deaths, string ping, GUIStyle style)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(name, style, GUILayout.Width(150f));
        GUILayout.Label(kills, style, GUILayout.Width(55f));
        GUILayout.Label(deaths, style, GUILayout.Width(60f));
        GUILayout.Label(ping, style, GUILayout.Width(65f));
        GUILayout.EndHorizontal();
    }

    private void CreateStyles()
    {
        if (headerStyle != null)
            return;

        headerStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 15 };
        rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 14 };

        // Your own row in gold, matching the golden hour look.
        ownRowStyle = new GUIStyle(rowStyle) { fontStyle = FontStyle.Bold };
        ownRowStyle.normal.textColor = new Color(1f, 0.82f, 0.4f);
    }
}
