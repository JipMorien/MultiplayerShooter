using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Menu: Tools > Make Arena Look Good
// Open eerst de Arena scene. Doet in een keer:
// 1. URP echt aanzetten (de pipeline asset ontbrak, dus Unity viel terug op de oude renderer)
// 2. Oude Standard materialen omzetten naar URP Lit en de modellen opnieuw importeren
// 3. Golden hour: zon, lucht, ambient light, fog en post-processing
// 4. Camera's, player prefab en HUD-feedback instellen
// Ongedaan maken: git checkout (dit raakt veel assets, Ctrl+Z is niet genoeg).
public static class ArenaLookTool
{
    private const string SettingsFolder = "Assets/Settings";
    private const string PipelinePath = SettingsFolder + "/PC_RPAsset.asset";
    private const string RendererPath = SettingsFolder + "/PC_Renderer.asset";
    private const string ProfilePath = SettingsFolder + "/ArenaGoldenHour.asset";
    private const string SkyboxPath = SettingsFolder + "/GoldenHourSky.mat";

    private const string GeneratedFolder = "Assets/Materials/Generated";
    private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";

    [MenuItem("Tools/Make Arena Look Good")]
    private static void MakeArenaLookGood()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        try
        {
            EditorUtility.DisplayProgressBar("Arena look", "URP instellen", 0.05f);
            SetupPipeline();

            EditorUtility.DisplayProgressBar("Arena look", "Materialen omzetten", 0.15f);
            ConvertStandardMaterials();

            EditorUtility.DisplayProgressBar("Arena look", "Modellen opnieuw importeren (kan even duren)", 0.25f);
            ReimportModels();

            EditorUtility.DisplayProgressBar("Arena look", "Golden hour", 0.8f);
            ApplyLighting();
            ApplyPostProcessing();
            FixBuiltinMaterialsInScene();
            SetupSceneCameras();
            SetupHudFeedback();

            EditorUtility.DisplayProgressBar("Arena look", "Player prefab", 0.95f);
            SetupPlayerPrefab();
            FixWeaponPrefabs();

            PolishGroundAndMaterials();
            LayoutHud();
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        Debug.Log("Arena look toegepast. Sla de scene op met Ctrl+S.");
    }

    // Snelle tweede ronde, zonder alles opnieuw te importeren.
    [MenuItem("Tools/Polish Ground and HUD")]
    private static void PolishGroundAndHud()
    {
        PolishGroundAndMaterials();
        LayoutHud();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        Debug.Log("Grond en HUD bijgewerkt. Sla de scene op met Ctrl+S.");
    }

    // ------------------------------------------------------------
    // 5. Grond en matte materialen
    // ------------------------------------------------------------

    private const string GroundMaterialPath = "Assets/Art/Nature/Materials/sparse_grass_diff_4k.mat";
    private const string GroundAlbedoPath = "Assets/Art/Nature/Textures/sparse_grass_diff_4k.jpg";
    private const string GroundNormalPath = "Assets/Art/Nature/Textures/sparse_grass_nor_gl_4k.exr";

    private static void PolishGroundAndMaterials()
    {
        // Scherp blijven als je schuin over de grond kijkt.
        TextureImporter albedo = AssetImporter.GetAtPath(GroundAlbedoPath) as TextureImporter;
        if (albedo != null && albedo.anisoLevel < 8)
        {
            albedo.anisoLevel = 8;
            albedo.SaveAndReimport();
        }

        TextureImporter normal = AssetImporter.GetAtPath(GroundNormalPath) as TextureImporter;
        if (normal != null && normal.textureType != TextureImporterType.NormalMap)
        {
            normal.textureType = TextureImporterType.NormalMap;
            normal.anisoLevel = 8;
            normal.SaveAndReimport();
        }

        Material ground = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
        if (ground != null)
        {
            // Eén texture over 50 meter was wazig; nu herhaalt hij.
            ground.SetTextureScale("_BaseMap", new Vector2(14f, 14f));
            ground.SetColor("_BaseColor", new Color(1f, 0.96f, 0.86f));
            ground.SetFloat("_Smoothness", 0.05f);

            Texture2D normalMap = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundNormalPath);
            if (normalMap != null)
            {
                ground.SetTexture("_BumpMap", normalMap);
                ground.SetFloat("_BumpScale", 1f);
                ground.EnableKeyword("_NORMALMAP");
            }

            EditorUtility.SetDirty(ground);
        }

        // Omgezette Standard materialen stonden op smoothness 0.5 en glommen
        // als plastic of ijs. Steen, gras en pleister horen mat te zijn.
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Art" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);

            if (path.Contains("/Guns/"))
                continue;

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null ||
                material.shader == null ||
                material.shader.name != "Universal Render Pipeline/Lit" ||
                material.GetTexture("_MetallicGlossMap") != null)
            {
                continue;
            }

            if (material.GetFloat("_Smoothness") > 0.2f)
            {
                material.SetFloat("_Smoothness", 0.15f);
                EditorUtility.SetDirty(material);
            }
        }
    }

    // ------------------------------------------------------------
    // 6. HUD
    // ------------------------------------------------------------

    private static void LayoutHud()
    {
        HUDController hud = Object.FindFirstObjectByType<HUDController>(FindObjectsInactive.Include);

        if (hud == null)
            return;

        Canvas canvas = hud.GetComponentInParent<Canvas>();

        // Schaalt mee met de resolutie in plaats van vaste pixels.
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            Undo.RecordObject(scaler, "HUD layout");
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        Transform root = canvas.transform;
        Sprite rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        // Health: balk linksonder met het getal erboven.
        GameObject background = FindChild(root, "HealthBarBackground");
        if (background != null)
        {
            Place(background, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(48f, 44f), new Vector2(340f, 16f));

            Image image = background.GetComponent<Image>();
            if (image != null)
            {
                Undo.RecordObject(image, "HUD layout");
                image.sprite = rounded;
                image.type = Image.Type.Sliced;
                image.color = new Color(0f, 0f, 0f, 0.45f);
            }
        }

        GameObject fill = FindChild(root, "HealthBarFill");
        if (fill != null)
        {
            RectTransform rect = fill.GetComponent<RectTransform>();
            Undo.RecordObject(rect, "HUD layout");
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(3f, 3f);
            rect.offsetMax = new Vector2(-3f, -3f);

            Image image = fill.GetComponent<Image>();
            if (image != null)
            {
                Undo.RecordObject(image, "HUD layout");
                image.sprite = rounded;
                image.type = Image.Type.Filled;
                image.fillMethod = Image.FillMethod.Horizontal;
                image.fillOrigin = (int)Image.OriginHorizontal.Left;
                image.color = new Color(0.55f, 0.9f, 0.45f);
            }
        }

        StyleText(root, "HealthText", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(48f, 66f),
            new Vector2(240f, 64f), 52f, TMPro.TextAlignmentOptions.BottomLeft, Color.white);

        StyleText(root, "AmmoText", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-48f, 40f),
            new Vector2(320f, 64f), 52f, TMPro.TextAlignmentOptions.BottomRight, Color.white);

        StyleText(root, "KillText", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -80f),
            new Vector2(400f, 70f), 56f, TMPro.TextAlignmentOptions.Center, new Color(1f, 0.32f, 0.25f));

        GameObject crosshair = FindChild(root, "Crosshair");
        if (crosshair != null)
        {
            RectTransform rect = crosshair.GetComponent<RectTransform>();
            Undo.RecordObject(rect, "HUD layout");
            rect.sizeDelta = new Vector2(7f, 7f);
        }
    }

    private static void StyleText(
        Transform root,
        string name,
        Vector2 anchor,
        Vector2 pivot,
        Vector2 position,
        Vector2 size,
        float fontSize,
        TMPro.TextAlignmentOptions alignment,
        Color color)
    {
        GameObject go = FindChild(root, name);
        if (go == null)
            return;

        Place(go, anchor, pivot, position, size);

        TMPro.TMP_Text text = go.GetComponent<TMPro.TMP_Text>();
        if (text == null)
            return;

        Undo.RecordObject(text, "HUD layout");
        text.fontSize = fontSize;
        text.fontStyle = TMPro.FontStyles.Bold;
        text.alignment = alignment;
        text.color = color;
        text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
    }

    private static void Place(GameObject go, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        RectTransform rect = go.GetComponent<RectTransform>();
        Undo.RecordObject(rect, "HUD layout");
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    // ------------------------------------------------------------
    // 1. URP
    // ------------------------------------------------------------

    private static void SetupPipeline()
    {
        EnsureFolder(SettingsFolder);

        UniversalRendererData rendererData =
            AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);

        if (rendererData == null)
        {
            rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, RendererPath);
        }

        UniversalRenderPipelineAsset pipeline =
            AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);

        if (pipeline == null)
        {
            pipeline = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
        }

        SerializedObject so = new SerializedObject(pipeline);
        SetBool(so, "m_SupportsHDR", true);
        SetInt(so, "m_MSAA", 1);
        SetFloat(so, "m_ShadowDistance", 120f);
        SetInt(so, "m_ShadowCascadeCount", 4);
        SetInt(so, "m_MainLightShadowmapResolution", 4096);
        SetBool(so, "m_SoftShadowsSupported", true);
        SetInt(so, "m_SoftShadowQuality", 3);
        so.ApplyModifiedPropertiesWithoutUndo();

        AddSsao(rendererData);

        EditorUtility.SetDirty(pipeline);
        EditorUtility.SetDirty(rendererData);
        AssetDatabase.SaveAssets();

        GraphicsSettings.defaultRenderPipeline = pipeline;

        int current = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
        }
        QualitySettings.SetQualityLevel(current, false);
    }

    // SSAO geeft diepte in hoeken en onder objecten.
    private static void AddSsao(UniversalRendererData rendererData)
    {
        System.Type ssaoType = typeof(UniversalRendererData).Assembly
            .GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");

        if (ssaoType == null)
        {
            Debug.LogWarning("SSAO niet gevonden, voeg hem met de hand toe op PC_Renderer.");
            return;
        }

        if (rendererData.rendererFeatures.Any(f => f != null && f.GetType() == ssaoType))
            return;

        ScriptableRendererFeature feature =
            (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
        feature.name = "SSAO";

        AssetDatabase.AddObjectToAsset(feature, rendererData);
        rendererData.rendererFeatures.Add(feature);

        // URP houdt naast de lijst ook de ids van de features bij.
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

        SerializedObject so = new SerializedObject(rendererData);
        SerializedProperty map = so.FindProperty("m_RendererFeatureMap");

        if (map != null)
        {
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ------------------------------------------------------------
    // 2. Materialen
    // ------------------------------------------------------------

    private static void ConvertStandardMaterials()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");

        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);

            if (path.Contains("TextMesh Pro"))
                continue;

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null || material.shader == null)
                continue;

            string shaderName = material.shader.name;

            if (shaderName != "Standard" && shaderName != "Standard (Specular setup)")
                continue;

            ConvertToLit(material, lit);
            EditorUtility.SetDirty(material);
        }
    }

    private static void ConvertToLit(Material material, Shader lit)
    {
        Texture mainTex = GetTexture(material, "_MainTex");
        Color color = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
        Texture normal = GetTexture(material, "_BumpMap");
        Texture metallicMap = GetTexture(material, "_MetallicGlossMap");
        Texture occlusion = GetTexture(material, "_OcclusionMap");
        Texture emissionMap = GetTexture(material, "_EmissionMap");
        Color emission = material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : Color.black;
        float metallic = material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0f;
        float smoothness = material.HasProperty("_Glossiness") ? material.GetFloat("_Glossiness") : 0.3f;
        float mode = material.HasProperty("_Mode") ? material.GetFloat("_Mode") : 0f;
        float cutoff = material.HasProperty("_Cutoff") ? material.GetFloat("_Cutoff") : 0.5f;

        material.shader = lit;
        material.shaderKeywords = new string[0];

        material.SetTexture("_BaseMap", mainTex);
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);

        if (normal != null)
        {
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }

        if (metallicMap != null)
        {
            material.SetTexture("_MetallicGlossMap", metallicMap);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        if (occlusion != null)
        {
            material.SetTexture("_OcclusionMap", occlusion);
            material.EnableKeyword("_OCCLUSIONMAP");
        }

        if (emissionMap != null || emission.maxColorComponent > 0.01f)
        {
            material.SetTexture("_EmissionMap", emissionMap);
            material.SetColor("_EmissionColor", emission);
            material.EnableKeyword("_EMISSION");
        }

        // Standard: 0 opaque, 1 cutout, 2 fade, 3 transparent
        if (mode == 1f)
        {
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", cutoff);
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else if (mode >= 2f)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
    }

    // Modellen met ingebouwde materialen krijgen bij opnieuw importeren URP materialen.
    private static void ReimportModels()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art" });

        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string guid in guids)
            {
                AssetDatabase.ImportAsset(
                    AssetDatabase.GUIDToAssetPath(guid),
                    ImportAssetOptions.ForceUpdate
                );
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
    }

    // Renderers die nog een ingebouwd Unity-materiaal gebruiken (Default-Material e.d.)
    // worden roze in URP; die krijgen een URP-materiaal.
    private static void FixRenderers(IEnumerable<Renderer> renderers)
    {
        Material defaultLit = GetOrCreateMaterial(
            "DefaultLit",
            "Universal Render Pipeline/Lit",
            new Color(0.72f, 0.7f, 0.66f)
        );

        Material particles = GetOrCreateMaterial(
            "MuzzleFlash",
            "Universal Render Pipeline/Particles/Unlit",
            new Color(1f, 0.75f, 0.4f)
        );

        foreach (Renderer renderer in renderers)
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < materials.Length; i++)
            {
                if (!NeedsReplacement(materials[i]))
                    continue;

                bool isEffect =
                    renderer is ParticleSystemRenderer ||
                    renderer is LineRenderer ||
                    renderer is TrailRenderer;

                materials[i] = isEffect ? particles : defaultLit;
                changed = true;
            }

            if (changed)
            {
                Undo.RecordObject(renderer, "Fix materials");
                renderer.sharedMaterials = materials;
            }
        }
    }

    private static bool NeedsReplacement(Material material)
    {
        if (material == null || material.shader == null)
            return true;

        string shaderName = material.shader.name;

        if (shaderName.StartsWith("Universal Render Pipeline") ||
            shaderName.StartsWith("TextMeshPro") ||
            shaderName.StartsWith("UI/") ||
            shaderName.StartsWith("Sprites/") ||
            shaderName.StartsWith("Skybox/") ||
            shaderName.StartsWith("Shader Graphs/"))
        {
            return false;
        }

        // Alleen ingebouwde Unity-materialen vervangen. Materialen uit onze eigen
        // assets houden hun textures; die zijn al omgezet of opnieuw geïmporteerd.
        string path = AssetDatabase.GetAssetPath(material);

        if (path.StartsWith("Assets/"))
        {
            if (shaderName.StartsWith("Standard"))
            {
                Debug.LogWarning("Nog niet omgezet: " + material.name + " (" + path + ")");
            }

            return false;
        }

        return true;
    }

    private static void FixBuiltinMaterialsInScene()
    {
        FixRenderers(Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None));
    }

    private static void FixWeaponPrefabs()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Weapons" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);

            FixRenderers(root.GetComponentsInChildren<Renderer>(true));

            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ------------------------------------------------------------
    // 3. Golden hour
    // ------------------------------------------------------------

    private static void ApplyLighting()
    {
        Light sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
            .FirstOrDefault(l => l.type == LightType.Directional);

        if (sun != null)
        {
            Undo.RecordObject(sun, "Golden hour");
            Undo.RecordObject(sun.transform, "Golden hour");

            // Lage zon: lange schaduwen en warm licht.
            sun.transform.rotation = Quaternion.Euler(18f, -35f, 0f);
            sun.color = new Color(1f, 0.74f, 0.5f);
            sun.intensity = 2.2f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.lightmapBakeType = LightmapBakeType.Realtime;

            RenderSettings.sun = sun;
        }

        Material sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxPath);

        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, SkyboxPath);
        }

        sky.SetFloat("_SunSize", 0.05f);
        sky.SetFloat("_SunSizeConvergence", 4f);
        sky.SetFloat("_AtmosphereThickness", 1.4f);
        sky.SetColor("_SkyTint", new Color(0.62f, 0.52f, 0.5f));
        sky.SetColor("_GroundColor", new Color(0.33f, 0.28f, 0.25f));
        sky.SetFloat("_Exposure", 1.15f);
        EditorUtility.SetDirty(sky);

        RenderSettings.skybox = sky;

        // Koele lucht van boven, warm van opzij, donker van onder.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.52f, 0.55f, 0.66f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.42f, 0.32f);
        RenderSettings.ambientGroundColor = new Color(0.2f, 0.16f, 0.12f);

        // Warme nevel geeft diepte en verbergt de rand van de map.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.fogColor = new Color(0.82f, 0.62f, 0.45f);

        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        DynamicGI.UpdateEnvironment();
    }

    private static void ApplyPostProcessing()
    {
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath) != null)
        {
            AssetDatabase.DeleteAsset(ProfilePath);
        }

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, ProfilePath);

        Tonemapping tonemapping = AddOverride<Tonemapping>(profile);
        tonemapping.mode.Override(TonemappingMode.ACES);

        ColorAdjustments colors = AddOverride<ColorAdjustments>(profile);
        colors.postExposure.Override(0.35f);
        colors.contrast.Override(15f);
        colors.saturation.Override(10f);
        colors.colorFilter.Override(new Color(1f, 0.96f, 0.9f));

        WhiteBalance whiteBalance = AddOverride<WhiteBalance>(profile);
        whiteBalance.temperature.Override(10f);

        // Koelere schaduwen, warmere highlights.
        ShadowsMidtonesHighlights smh = AddOverride<ShadowsMidtonesHighlights>(profile);
        smh.shadows.Override(new Vector4(0.92f, 0.96f, 1.08f, 0f));
        smh.highlights.Override(new Vector4(1.06f, 1f, 0.92f, 0f));

        Bloom bloom = AddOverride<Bloom>(profile);
        bloom.threshold.Override(1f);
        bloom.intensity.Override(0.6f);
        bloom.scatter.Override(0.7f);
        bloom.tint.Override(new Color(1f, 0.85f, 0.7f));

        Vignette vignette = AddOverride<Vignette>(profile);
        vignette.intensity.Override(0.25f);
        vignette.smoothness.Override(0.4f);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        Volume volume = Object.FindObjectsByType<Volume>(FindObjectsSortMode.None)
            .FirstOrDefault(v => v.isGlobal);

        if (volume == null)
        {
            GameObject go = new GameObject("Global Volume");
            Undo.RegisterCreatedObjectUndo(go, "Golden hour");
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
        }

        Undo.RecordObject(volume, "Golden hour");
        volume.sharedProfile = profile;
        volume.weight = 1f;
    }

    private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
    {
        T component = profile.Add<T>(false);
        component.name = typeof(T).Name;
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    // ------------------------------------------------------------
    // 4. Camera's, player en HUD
    // ------------------------------------------------------------

    private static void SetupSceneCameras()
    {
        foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SetupCamera(cam);
        }
    }

    private static void SetupCamera(Camera cam)
    {
        Undo.RecordObject(cam, "Camera setup");
        cam.allowHDR = true;

        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        Undo.RecordObject(data, "Camera setup");
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
    }

    private static void SetupPlayerPrefab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);

        Camera cam = root.GetComponentInChildren<Camera>(true);

        if (cam != null)
        {
            SetupCamera(cam);

            if (cam.GetComponent<CameraFeel>() == null)
            {
                cam.gameObject.AddComponent<CameraFeel>();
            }
        }

        // Duidelijk zichtbare kleur zodat je andere spelers goed ziet tegen de map.
        MeshRenderer body = root.GetComponent<MeshRenderer>();

        if (body != null)
        {
            body.sharedMaterial = GetOrCreateMaterial(
                "PlayerBody",
                "Universal Render Pipeline/Lit",
                new Color(0.12f, 0.52f, 0.62f)
            );
        }

        FixRenderers(root.GetComponentsInChildren<Renderer>(true));

        PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void SetupHudFeedback()
    {
        HUDController hud = Object.FindFirstObjectByType<HUDController>(FindObjectsInactive.Include);

        if (hud == null)
            return;

        Canvas canvas = hud.GetComponentInParent<Canvas>();
        SerializedObject so = new SerializedObject(hud);

        GameObject crosshair = FindChild(canvas.transform, "Crosshair");

        if (crosshair != null)
        {
            so.FindProperty("crosshair").objectReferenceValue = crosshair.GetComponent<Image>();
        }

        GameObject flash = FindChild(canvas.transform, "DamageFlash");

        if (flash == null)
        {
            flash = new GameObject("DamageFlash", typeof(RectTransform), typeof(Image));
            Undo.RegisterCreatedObjectUndo(flash, "Damage flash");
            flash.transform.SetParent(canvas.transform, false);
            flash.transform.SetAsFirstSibling();

            RectTransform rect = flash.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = flash.GetComponent<Image>();
            image.color = new Color(0.8f, 0.05f, 0.05f, 0f);
            image.raycastTarget = false;
        }

        so.FindProperty("damageFlash").objectReferenceValue = flash.GetComponent<Image>();
        so.ApplyModifiedProperties();
    }

    // ------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------

    private static Material GetOrCreateMaterial(string name, string shaderName, Color color)
    {
        EnsureFolder(GeneratedFolder);

        string path = GeneratedFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        // Alleen bij aanmaken instellen, zodat latere aanpassingen blijven staan.
        if (material == null)
        {
            material = new Material(Shader.Find(shaderName));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.35f);
            AssetDatabase.CreateAsset(material, path);
        }

        return material;
    }

    private static Texture GetTexture(Material material, string property)
    {
        return material.HasProperty(property) ? material.GetTexture(property) : null;
    }

    private static GameObject FindChild(Transform parent, string name)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
                return child.gameObject;
        }

        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    private static void SetBool(SerializedObject so, string name, bool value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.boolValue = value;
    }

    private static void SetInt(SerializedObject so, string name, int value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.intValue = value;
    }

    private static void SetFloat(SerializedObject so, string name, float value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.floatValue = value;
    }
}
