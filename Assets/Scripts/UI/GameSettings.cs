using UnityEngine;

// Options from the menu. Saved in PlayerPrefs, so they stay
// set when you reopen the game. Scripts read the values here
// every frame, so a change takes effect immediately.
public static class GameSettings
{
    public const float DefaultSensitivity = 0.15f;
    public const float DefaultFov = 60f;

    public static float Sensitivity { get; private set; } = DefaultSensitivity;
    public static float Fov { get; private set; } = DefaultFov;
    public static float MasterVolume { get; private set; } = 1f;
    public static float MusicVolume { get; private set; } = 1f;
    public static bool Fullscreen { get; private set; } = true;
    public static bool VSync { get; private set; } = true;
    public static bool ShowNetStats { get; private set; } = true;

    private static bool loaded;

    public static void Load()
    {
        if (loaded)
            return;

        loaded = true;

        Sensitivity = PlayerPrefs.GetFloat("opt_sensitivity", DefaultSensitivity);
        Fov = PlayerPrefs.GetFloat("opt_fov", DefaultFov);
        MasterVolume = PlayerPrefs.GetFloat("opt_master", 1f);
        MusicVolume = PlayerPrefs.GetFloat("opt_music", 1f);
        Fullscreen = PlayerPrefs.GetInt("opt_fullscreen", Screen.fullScreen ? 1 : 0) == 1;
        VSync = PlayerPrefs.GetInt("opt_vsync", 1) == 1;
        ShowNetStats = PlayerPrefs.GetInt("opt_netstats", 1) == 1;

        ApplyGlobal();
    }

    public static void SetSensitivity(float value) { Sensitivity = value; Save(); }
    public static void SetFov(float value) { Fov = value; Save(); }
    public static void SetMasterVolume(float value) { MasterVolume = value; Save(); }
    public static void SetMusicVolume(float value) { MusicVolume = value; Save(); }
    public static void SetFullscreen(bool value) { Fullscreen = value; Save(); }
    public static void SetVSync(bool value) { VSync = value; Save(); }
    public static void SetShowNetStats(bool value) { ShowNetStats = value; Save(); }

    private static void Save()
    {
        PlayerPrefs.SetFloat("opt_sensitivity", Sensitivity);
        PlayerPrefs.SetFloat("opt_fov", Fov);
        PlayerPrefs.SetFloat("opt_master", MasterVolume);
        PlayerPrefs.SetFloat("opt_music", MusicVolume);
        PlayerPrefs.SetInt("opt_fullscreen", Fullscreen ? 1 : 0);
        PlayerPrefs.SetInt("opt_vsync", VSync ? 1 : 0);
        PlayerPrefs.SetInt("opt_netstats", ShowNetStats ? 1 : 0);
        PlayerPrefs.Save();

        ApplyGlobal();
    }

    // Settings that don't belong to a single script.
    private static void ApplyGlobal()
    {
        AudioListener.volume = MasterVolume;
        QualitySettings.vSyncCount = VSync ? 1 : 0;

        // Don't touch the window in the editor.
        if (!Application.isEditor && Screen.fullScreen != Fullscreen)
        {
            Screen.fullScreenMode = Fullscreen
                ? FullScreenMode.FullScreenWindow
                : FullScreenMode.Windowed;
        }

        MusicVolumeControl.Apply();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        loaded = false;
    }
}

// The music plays from an AudioSource on "MusicManager" in the scene.
// The music volume scales the volume set there.
public static class MusicVolumeControl
{
    private static AudioSource music;
    private static float baseVolume = -1f;

    public static void Apply()
    {
        if (music == null)
        {
            GameObject manager = GameObject.Find("MusicManager");

            if (manager == null)
                return;

            music = manager.GetComponent<AudioSource>();
            baseVolume = music != null ? music.volume : -1f;
        }

        if (music != null && baseVolume >= 0f)
        {
            music.volume = baseVolume * GameSettings.MusicVolume;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        music = null;
        baseVolume = -1f;
    }
}
