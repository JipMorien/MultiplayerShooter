using UnityEngine;

// Naam boven het hoofd van andere spelers, in hun uniformkleur.
// Niet door muren heen, en kleiner/vager op afstand.
// Wordt automatisch toegevoegd door ConnectionMenu.
public class NameTags : MonoBehaviour
{
    [SerializeField] private float maxDistance = 40f;
    [SerializeField] private float headOffset = 0.25f;

    private GUIStyle style;
    private GUIStyle shadowStyle;

    private void OnGUI()
    {
        NetworkPlayer local = NetworkPlayer.Local;

        if (local == null || local.Camera == null || Event.current.type != EventType.Repaint)
            return;

        CreateStyles();

        // Andere OnGUI's schalen de GUI; naamlabels staan op echte schermpixels.
        GUI.matrix = Matrix4x4.identity;

        // Laat zien dat je zelf nog beschermd bent na het spawnen.
        if (local.IsSpawnProtected)
        {
            DrawProtectionLabel();
        }

        Camera cam = local.Camera;
        Vector3 camPos = cam.transform.position;

        foreach (NetworkPlayer player in NetworkPlayer.All)
        {
            if (player == null || player == local || player.Health.IsDead)
                continue;

            Vector3 head = player.transform.position + Vector3.up * (player.Height + headOffset);
            Vector3 toHead = head - camPos;
            float distance = toHead.magnitude;

            if (distance > maxDistance)
                continue;

            Vector3 screen = cam.WorldToScreenPoint(head);

            // Achter de camera.
            if (screen.z <= 0f)
                continue;

            // Iets tussen jou en de speler (muur, huis): geen naam.
            if (Physics.Raycast(camPos, toHead / distance, out RaycastHit hit, distance) &&
                !hit.collider.transform.IsChildOf(player.transform) &&
                !hit.collider.transform.IsChildOf(local.transform))
            {
                continue;
            }

            float fade = Mathf.Clamp01(1.2f - distance / maxDistance);
            Color color = SoldierLook.Palette[Mathf.Abs(player.SkinColor) % SoldierLook.Palette.Length];
            color = Color.Lerp(color, Color.white, 0.35f);
            color.a = fade;

            style.fontSize = Mathf.RoundToInt(Mathf.Lerp(22f, 13f, distance / maxDistance) * Screen.height / 1080f);
            shadowStyle.fontSize = style.fontSize;

            GUIContent content = new GUIContent(player.DisplayName);
            Vector2 size = style.CalcSize(content);

            // GUI-coördinaten hebben y van boven naar beneden.
            Rect rect = new Rect(screen.x - size.x / 2f, Screen.height - screen.y - size.y, size.x, size.y);

            shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f * fade);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), content, shadowStyle);

            style.normal.textColor = color;
            GUI.Label(rect, content, style);
        }
    }

    private void DrawProtectionLabel()
    {
        style.fontSize = Mathf.RoundToInt(26f * Screen.height / 1080f);
        shadowStyle.fontSize = style.fontSize;

        GUIContent content = new GUIContent("SPAWNBESCHERMING");
        Vector2 size = style.CalcSize(content);
        Rect rect = new Rect((Screen.width - size.x) / 2f, Screen.height * 0.68f, size.x, size.y);

        shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), content, shadowStyle);

        style.normal.textColor = new Color(0.55f, 0.85f, 1f);
        GUI.Label(rect, content, style);
    }

    private void CreateStyles()
    {
        if (style != null)
            return;

        style = new GUIStyle(GUI.skin.label)
        {
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false
        };

        shadowStyle = new GUIStyle(style);
    }
}
