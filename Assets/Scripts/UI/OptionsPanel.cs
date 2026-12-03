using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The options page, used in both the main menu and the in-game menu.
// Every change is applied and saved right away (GameSettings).
public class OptionsPanel
{
    private readonly Slider sensitivity;
    private readonly TMP_Text sensitivityValue;
    private readonly Slider fov;
    private readonly TMP_Text fovValue;
    private readonly Slider master;
    private readonly TMP_Text masterValue;
    private readonly Slider music;
    private readonly TMP_Text musicValue;
    private readonly Toggle fullscreen;
    private readonly Toggle vsync;
    private readonly Toggle netStats;

    public OptionsPanel(Transform parent)
    {
        UIFactory.Header(parent, "OPTIONS");

        UIFactory.Text(parent, "CONTROLS", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);

        sensitivity = SliderRow(parent, "Mouse sensitivity", 0.03f, 0.6f, false, out sensitivityValue,
            v => { GameSettings.SetSensitivity(v); Refresh(); });

        fov = SliderRow(parent, "Field of view (FOV)", 60f, 100f, true, out fovValue,
            v => { GameSettings.SetFov(v); Refresh(); });

        UIFactory.Spacer(parent, 6f);
        UIFactory.Text(parent, "AUDIO", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);

        master = SliderRow(parent, "Volume", 0f, 1f, false, out masterValue,
            v => { GameSettings.SetMasterVolume(v); Refresh(); });

        music = SliderRow(parent, "Music", 0f, 1f, false, out musicValue,
            v => { GameSettings.SetMusicVolume(v); Refresh(); });

        UIFactory.Spacer(parent, 6f);
        UIFactory.Text(parent, "DISPLAY", 18f, UIFactory.TextDim, TextAlignmentOptions.Left, FontStyles.Bold);

        fullscreen = UIFactory.Toggle(UIFactory.Row(parent, "Fullscreen"), GameSettings.Fullscreen,
            GameSettings.SetFullscreen);

        vsync = UIFactory.Toggle(UIFactory.Row(parent, "VSync"), GameSettings.VSync,
            GameSettings.SetVSync);

        netStats = UIFactory.Toggle(UIFactory.Row(parent, "Show network stats (F3)"), GameSettings.ShowNetStats,
            GameSettings.SetShowNetStats);

        Refresh();
    }

    private static Slider SliderRow(
        Transform parent,
        string label,
        float min,
        float max,
        bool wholeNumbers,
        out TMP_Text valueText,
        UnityEngine.Events.UnityAction<float> onChange)
    {
        Transform row = UIFactory.Row(parent, label);
        Slider slider = UIFactory.Slider(row, min, max, min, wholeNumbers, onChange);

        valueText = UIFactory.Text(row, "", 22f, UIFactory.TextColor, TextAlignmentOptions.Right);
        UIFactory.Size(valueText.gameObject, -1f, 70f);

        return slider;
    }

    // Reload the values from GameSettings (e.g. after F3, or when the page opens).
    public void Refresh()
    {
        sensitivity.SetValueWithoutNotify(GameSettings.Sensitivity);
        sensitivityValue.text = GameSettings.Sensitivity.ToString("0.00");

        fov.SetValueWithoutNotify(GameSettings.Fov);
        fovValue.text = Mathf.RoundToInt(GameSettings.Fov).ToString();

        master.SetValueWithoutNotify(GameSettings.MasterVolume);
        masterValue.text = Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%";

        music.SetValueWithoutNotify(GameSettings.MusicVolume);
        musicValue.text = Mathf.RoundToInt(GameSettings.MusicVolume * 100f) + "%";

        fullscreen.SetIsOnWithoutNotify(GameSettings.Fullscreen);
        vsync.SetIsOnWithoutNotify(GameSettings.VSync);
        netStats.SetIsOnWithoutNotify(GameSettings.ShowNetStats);
    }
}
