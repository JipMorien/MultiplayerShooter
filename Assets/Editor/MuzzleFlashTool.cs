using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Menu: Tools > Build Muzzle Flash
// Maakt een flash-texture (felle kern met punten), een additief gloeiend
// materiaal, stelt de particle burst in en voegt een kort flitslampje toe.
public static class MuzzleFlashTool
{
    private const string EffectsFolder = "Assets/Art/Effects";
    private const string TexturePath = EffectsFolder + "/MuzzleFlash.png";
    private const string MaterialPath = "Assets/Materials/Generated/MuzzleFlash.mat";
    private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";

    private const int TextureSize = 128;

    [MenuItem("Tools/Build Muzzle Flash")]
    private static void BuildMuzzleFlash()
    {
        Texture2D texture = CreateTexture();
        Material material = CreateMaterial(texture);
        AddMuzzlePoints();
        SetupPrefab(material);

        AssetDatabase.SaveAssets();
        Debug.Log("Muzzle flash gebouwd.");
    }

    private static Texture2D CreateTexture()
    {
        if (!AssetDatabase.IsValidFolder(EffectsFolder))
        {
            AssetDatabase.CreateFolder("Assets/Art", "Effects");
        }

        Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);

        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                // -1..1 vanuit het midden
                float u = (x + 0.5f) / TextureSize * 2f - 1f;
                float v = (y + 0.5f) / TextureSize * 2f - 1f;

                float radius = Mathf.Sqrt(u * u + v * v);
                float angle = Mathf.Atan2(v, u);

                // Felle kern, zachte gloed en zes dunne punten.
                float core = Mathf.Exp(-radius * radius * 18f);
                float glow = Mathf.Exp(-radius * radius * 4f) * 0.35f;
                float spikes =
                    Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 3f)), 28f) *
                    Mathf.Clamp01(1f - radius) * 0.9f;

                float alpha = Mathf.Clamp01(core + glow + spikes);

                // Rand altijd helemaal transparant.
                alpha *= Mathf.Clamp01((1f - radius) * 4f);

                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        File.WriteAllBytes(TexturePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(TexturePath);

        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
    }

    private static Material CreateMaterial(Texture2D texture)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        material.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        material.SetTexture("_BaseMap", texture);

        // HDR-kleur boven 1, zodat de bloom hem laat gloeien.
        material.SetColor("_BaseColor", new Color(4f, 2.4f, 1.1f, 1f));

        // Additief en transparant: licht telt op, geen blokje meer.
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 2f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.One);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;

        EditorUtility.SetDirty(material);
        return material;
    }

    // Elk wapen krijgt een "Muzzle" punt precies op de loop, berekend uit de mesh:
    // het verste punt naar voren (in de richting waarin de camera kijkt).
    private static void AddMuzzlePoints()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Weapons" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);

            if (TryFindBarrelTip(root, out Vector3 tip))
            {
                Transform muzzle = root.transform.Find("Muzzle");

                if (muzzle == null)
                {
                    muzzle = new GameObject("Muzzle").transform;
                    muzzle.SetParent(root.transform, false);
                }

                // Net voor de loop, zodat de flash niet in het wapen zit.
                muzzle.position = tip + Vector3.forward * 0.02f;
                muzzle.rotation = Quaternion.identity;

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            else
            {
                Debug.LogWarning("Geen mesh gevonden voor muzzle in " + path);
            }

            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool TryFindBarrelTip(GameObject root, out Vector3 tip)
    {
        // De prefab wordt onder RecoilPivot gezet zonder extra draaiing,
        // dus "naar voren" is hier gewoon +Z.
        List<Vector3> points = new List<Vector3>();

        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null)
                continue;

            foreach (Vector3 vertex in filter.sharedMesh.vertices)
            {
                points.Add(filter.transform.TransformPoint(vertex));
            }
        }

        tip = Vector3.zero;

        if (points.Count == 0)
            return false;

        float minZ = float.MaxValue;
        float maxZ = float.MinValue;

        foreach (Vector3 p in points)
        {
            minZ = Mathf.Min(minZ, p.z);
            maxZ = Mathf.Max(maxZ, p.z);
        }

        // Gemiddelde van de punten in het voorste stukje: het midden van de loop.
        float band = (maxZ - minZ) * 0.015f;
        Vector3 sum = Vector3.zero;
        int count = 0;

        foreach (Vector3 p in points)
        {
            if (p.z >= maxZ - band)
            {
                sum += p;
                count++;
            }
        }

        tip = sum / count;
        tip.z = maxZ;
        return true;
    }

    // Tracer: warme gloeiende kogelstreep in plaats van een blauwe lijn.
    // Dik en fel bij het wapen, dun en vervaagd bij het inslagpunt.
    private const string TracerMaterialPath = "Assets/Materials/TracerMaterial.mat";

    private static void SetupTracer(GameObject root)
    {
        LineRenderer tracer = root.GetComponentInChildren<LineRenderer>(true);

        if (tracer == null)
            return;

        Material material = AssetDatabase.LoadAssetAtPath<Material>(TracerMaterialPath);

        if (material != null)
        {
            material.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            material.SetTexture("_BaseMap", null);
            material.SetColor("_BaseColor", new Color(3f, 2.1f, 1.1f, 1f));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);

            tracer.sharedMaterial = material;
        }

        tracer.widthMultiplier = 1f;
        tracer.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.035f),
            new Keyframe(1f, 0.008f)
        );

        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.8f, 0.55f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.15f, 1f) }
        );
        tracer.colorGradient = gradient;

        tracer.numCapVertices = 2;
        tracer.shadowCastingMode = ShadowCastingMode.Off;
        tracer.receiveShadows = false;
    }

    private static void SetupPrefab(Material material)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);

        Transform flashTransform = null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "MuzzleFlash")
            {
                flashTransform = t;
                break;
            }
        }

        if (flashTransform == null)
        {
            Debug.LogError("MuzzleFlash niet gevonden in de Player prefab.");
            PrefabUtility.UnloadPrefabContents(root);
            return;
        }

        // De flash zit nu precies op MuzzlePoint, en die volgt de loop van het wapen.
        flashTransform.localPosition = Vector3.zero;

        ParticleSystem flash = flashTransform.GetComponent<ParticleSystem>();

        ParticleSystem.MainModule main = flash.main;
        main.duration = 0.05f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = Color.white;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 8;

        // Twee over elkaar met een willekeurige draaiing: elk schot ziet er anders uit.
        ParticleSystem.EmissionModule emission = flash.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 2) });

        ParticleSystem.ShapeModule shape = flash.shape;
        shape.enabled = false;

        ParticleSystem.SizeOverLifetimeModule size = flash.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));

        ParticleSystem.ColorOverLifetimeModule color = flash.colorOverLifetime;
        color.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        color.color = fade;

        ParticleSystemRenderer renderer = flashTransform.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = material;
        renderer.maxParticleSize = 1f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        // Flitslampje
        Transform lightTransform = flashTransform.Find("MuzzleLight");
        if (lightTransform == null)
        {
            lightTransform = new GameObject("MuzzleLight").transform;
            lightTransform.SetParent(flashTransform, false);
        }

        Light light = lightTransform.GetComponent<Light>();
        if (light == null)
        {
            light = lightTransform.gameObject.AddComponent<Light>();
        }

        light.type = LightType.Point;
        light.range = 5f;
        light.intensity = 4f;
        light.color = new Color(1f, 0.7f, 0.4f);
        light.shadows = LightShadows.None;
        light.enabled = false;

        MuzzleFlashLight flashLight = flashTransform.GetComponent<MuzzleFlashLight>();
        if (flashLight == null)
        {
            flashLight = flashTransform.gameObject.AddComponent<MuzzleFlashLight>();
        }

        SerializedObject so = new SerializedObject(flashLight);
        so.FindProperty("flashLight").objectReferenceValue = light;
        so.ApplyModifiedPropertiesWithoutUndo();

        SetupTracer(root);

        PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }
}
