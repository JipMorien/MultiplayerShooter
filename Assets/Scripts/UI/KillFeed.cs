using System.Collections.Generic;
using UnityEngine;

// Kill feed rechtsboven: "Jip  [Rifle]  Aaron".
// De host stuurt elke kill naar iedereen (NetworkWeapon.KillFeedRpc).
// Wordt automatisch toegevoegd door ConnectionMenu.
public class KillFeed : MonoBehaviour
{
    [SerializeField] private float entryDuration = 5f;
    [SerializeField] private int maxEntries = 5;

    private struct Entry
    {
        public string Killer;
        public string Weapon;
        public string Victim;
        public bool Involved; // jij bent de killer of het slachtoffer
        public float EndTime;
    }

    private static KillFeed instance;
    private readonly List<Entry> entries = new List<Entry>();

    private GUIStyle nameStyle;
    private GUIStyle ownNameStyle;
    private GUIStyle weaponStyle;

    private void Awake()
    {
        instance = this;
    }

    public static void Add(string killer, string weapon, string victim, bool involved)
    {
        if (instance == null)
            return;

        instance.entries.Add(new Entry
        {
            Killer = killer,
            Weapon = weapon,
            Victim = victim,
            Involved = involved,
            EndTime = Time.unscaledTime + instance.entryDuration
        });

        while (instance.entries.Count > instance.maxEntries)
        {
            instance.entries.RemoveAt(0);
        }
    }

    private void Update()
    {
        entries.RemoveAll(e => Time.unscaledTime > e.EndTime);
    }

    private void OnGUI()
    {
        if (entries.Count == 0)
            return;

        CreateStyles();

        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        float width = 300f;
        float x = Screen.width / scale - width - 10f;
        float y = NetworkStatsOverlay.Bottom + 10f;

        GUILayout.BeginArea(new Rect(x, y, width, entries.Count * 28f + 4f));

        foreach (Entry entry in entries)
        {
            GUIStyle names = entry.Involved ? ownNameStyle : nameStyle;

            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.FlexibleSpace();
            GUILayout.Label(entry.Killer, names);
            GUILayout.Label("[" + entry.Weapon + "]", weaponStyle);
            GUILayout.Label(entry.Victim, names);
            GUILayout.EndHorizontal();
        }

        GUILayout.EndArea();
    }

    private void CreateStyles()
    {
        if (nameStyle != null)
            return;

        nameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13 };

        ownNameStyle = new GUIStyle(nameStyle);
        ownNameStyle.normal.textColor = new Color(1f, 0.82f, 0.4f);

        weaponStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        weaponStyle.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
    }
}
