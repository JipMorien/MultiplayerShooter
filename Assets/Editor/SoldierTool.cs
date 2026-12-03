using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: Tools > Build Soldier Model
// Replaces the capsule of the Player prefab with a low-poly soldier made of blocks,
// in the same style as the houses and weapons. Running it again rebuilds it.
public static class SoldierTool
{
    private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
    private const string GeneratedFolder = "Assets/Materials/Generated";

    // The map is built at a smaller scale than real metres, so the whole player
    // (model, hitbox, crouch and eye height) scales with this one value.
    // Too big or too small? Change this and run the menu again.
    private const float PlayerScale = 0.6f;

    // At scale 1: 2 m soldier, eyes at 1.65 m.
    private const float StandingEyeHeight = 1.65f * PlayerScale;
    // Crouched the soldier is ~1.6 m (at scale 1); hitbox and eyes match that.
    private const float CrouchingEyeHeight = 1.25f * PlayerScale;

    private static Material uniform;
    private static Material gear;
    private static Material skin;
    private static Material visor;

    [MenuItem("Tools/Build Soldier Model")]
    private static void BuildSoldier()
    {
        uniform = GetOrCreateMaterial("SoldierUniform", Color.white, 0.2f);
        gear = GetOrCreateMaterial("SoldierGear", new Color(0.17f, 0.18f, 0.15f), 0.25f);
        skin = GetOrCreateMaterial("SoldierSkin", new Color(0.86f, 0.66f, 0.52f), 0.15f);
        visor = GetOrCreateMaterial("SoldierVisor", new Color(0.05f, 0.05f, 0.06f), 0.85f);

        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);

        FixPlayerDimensions(root);

        // Hide the old capsule (the collider is the CharacterController, which stays).
        MeshRenderer capsule = root.GetComponent<MeshRenderer>();
        if (capsule != null)
        {
            capsule.enabled = false;
        }

        Transform old = root.transform.Find("Soldier");
        if (old != null)
        {
            Object.DestroyImmediate(old.gameObject);
        }

        Transform soldier = new GameObject("Soldier").transform;
        soldier.SetParent(root.transform, false);
        soldier.localScale = Vector3.one * PlayerScale;

        List<Renderer> uniformParts = new List<Renderer>();

        // Everything sits under Body, so it can all go down at once when crouching.
        Transform body = Pivot(soldier, "Body", Vector3.zero);

        // --------------------
        // Legs: thigh from the hip, shin from the knee
        // --------------------

        Transform leftLeg = Pivot(body, "LeftLeg", new Vector3(-0.13f, 0.95f, 0f));
        Transform rightLeg = Pivot(body, "RightLeg", new Vector3(0.13f, 0.95f, 0f));
        Transform leftKnee = null;
        Transform rightKnee = null;

        foreach (Transform leg in new[] { leftLeg, rightLeg })
        {
            uniformParts.Add(Part(leg, "Thigh", new Vector3(0.22f, 0.45f, 0.24f), new Vector3(0f, -0.22f, 0f), uniform));

            Transform knee = Pivot(leg, "Knee", new Vector3(0f, -0.45f, 0f));
            Part(knee, "KneePad", new Vector3(0.24f, 0.12f, 0.08f), new Vector3(0f, 0f, 0.12f), gear);
            uniformParts.Add(Part(knee, "Shin", new Vector3(0.2f, 0.36f, 0.22f), new Vector3(0f, -0.2f, 0f), uniform));
            Part(knee, "Boot", new Vector3(0.24f, 0.16f, 0.34f), new Vector3(0f, -0.42f, 0.04f), gear);

            if (leg == leftLeg) leftKnee = knee;
            else rightKnee = knee;
        }

        // --------------------
        // Torso
        // --------------------

        uniformParts.Add(Part(body, "Torso", new Vector3(0.54f, 0.6f, 0.3f), new Vector3(0f, 1.27f, 0f), uniform));
        Part(body, "Belt", new Vector3(0.58f, 0.08f, 0.34f), new Vector3(0f, 0.99f, 0f), gear);
        Part(body, "Vest", new Vector3(0.58f, 0.4f, 0.36f), new Vector3(0f, 1.33f, 0f), gear);
        Part(body, "Pouch", new Vector3(0.36f, 0.12f, 0.08f), new Vector3(0f, 1.2f, 0.2f), gear);
        Part(body, "Backpack", new Vector3(0.4f, 0.45f, 0.18f), new Vector3(0f, 1.3f, -0.26f), gear);

        // --------------------
        // Arms, forward as if holding the weapon
        // --------------------

        Transform leftArm = Pivot(body, "LeftArm", new Vector3(-0.35f, 1.52f, 0f));
        Transform rightArm = Pivot(body, "RightArm", new Vector3(0.35f, 1.52f, 0f));
        leftArm.localRotation = Quaternion.Euler(-70f, 22f, 0f);
        rightArm.localRotation = Quaternion.Euler(-70f, -18f, 0f);

        foreach (Transform arm in new[] { leftArm, rightArm })
        {
            uniformParts.Add(Part(arm, "Sleeve", new Vector3(0.18f, 0.5f, 0.2f), new Vector3(0f, -0.25f, 0f), uniform));
            Part(arm, "Shoulder", new Vector3(0.22f, 0.14f, 0.24f), new Vector3(0f, -0.02f, 0f), gear);
            Part(arm, "Glove", new Vector3(0.15f, 0.14f, 0.16f), new Vector3(0f, -0.57f, 0f), gear);
        }

        // --------------------
        // Head
        // --------------------

        Part(body, "Neck", new Vector3(0.14f, 0.1f, 0.14f), new Vector3(0f, 1.6f, 0f), skin);
        Part(body, "Head", new Vector3(0.28f, 0.28f, 0.28f), new Vector3(0f, 1.76f, 0f), skin);
        Part(body, "Visor", new Vector3(0.26f, 0.07f, 0.04f), new Vector3(0f, 1.79f, 0.15f), visor);
        uniformParts.Add(Part(body, "Helmet", new Vector3(0.34f, 0.14f, 0.36f), new Vector3(0f, 1.94f, -0.01f), uniform));
        Part(body, "HelmetRim", new Vector3(0.36f, 0.04f, 0.38f), new Vector3(0f, 1.87f, -0.01f), gear);

        // Between the hands: this is where the weapon goes for other players.
        Transform gunSocket = Pivot(body, "GunSocket", new Vector3(0.12f, 1.38f, 0.42f));

        // --------------------
        // Aim: rotates at shoulder height along with where the player looks
        // --------------------

        Transform aim = Pivot(body, "Aim", new Vector3(0f, 1.45f, 0f));

        foreach (string partName in new[] { "LeftArm", "RightArm", "GunSocket", "Neck", "Head", "Visor", "Helmet", "HelmetRim" })
        {
            body.Find(partName).SetParent(aim, true);
        }

        // --------------------
        // Hooking up
        // --------------------

        SoldierLook look = soldier.gameObject.AddComponent<SoldierLook>();
        SerializedObject so = new SerializedObject(look);

        SerializedProperty renderers = so.FindProperty("uniformRenderers");
        renderers.arraySize = uniformParts.Count;
        for (int i = 0; i < uniformParts.Count; i++)
        {
            renderers.GetArrayElementAtIndex(i).objectReferenceValue = uniformParts[i];
        }

        so.FindProperty("body").objectReferenceValue = body;
        so.FindProperty("leftLeg").objectReferenceValue = leftLeg;
        so.FindProperty("rightLeg").objectReferenceValue = rightLeg;
        so.FindProperty("leftKnee").objectReferenceValue = leftKnee;
        so.FindProperty("rightKnee").objectReferenceValue = rightKnee;
        so.FindProperty("gunSocket").objectReferenceValue = gunSocket;
        so.FindProperty("aim").objectReferenceValue = aim;
        so.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        PrefabUtility.UnloadPrefabContents(root);

        AssetDatabase.SaveAssets();
        Debug.Log("Soldier model built.");
    }

    // In game the CharacterController has its feet at the origin (center y = 1),
    // but in the prefab center was 0. Because of that, other players' hitboxes were
    // half in the ground. The camera was also at 0.7 m, now at eye height.
    private static void FixPlayerDimensions(GameObject root)
    {
        float standingHeight = 2f * PlayerScale;
        float crouchingHeight = 1.6f * PlayerScale;

        CharacterController controller = root.GetComponent<CharacterController>();
        if (controller != null)
        {
            controller.height = standingHeight;
            controller.radius = 0.5f * PlayerScale;
            controller.center = new Vector3(0f, standingHeight / 2f, 0f);
            controller.stepOffset = Mathf.Min(controller.stepOffset, standingHeight * 0.3f);
        }

        PlayerMovement movement = root.GetComponent<PlayerMovement>();
        if (movement != null)
        {
            SerializedObject so = new SerializedObject(movement);
            so.FindProperty("standingHeight").floatValue = standingHeight;
            so.FindProperty("crouchingHeight").floatValue = crouchingHeight;
            so.FindProperty("standingCameraHeight").floatValue = StandingEyeHeight;
            so.FindProperty("crouchingCameraHeight").floatValue = CrouchingEyeHeight;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        Transform cameraHolder = root.transform.Find("CameraHolder");
        if (cameraHolder != null)
        {
            cameraHolder.localPosition = new Vector3(0f, StandingEyeHeight, 0f);
        }
    }

    private static Transform Pivot(Transform parent, string name, Vector3 position)
    {
        Transform pivot = new GameObject(name).transform;
        pivot.SetParent(parent, false);
        pivot.localPosition = position;
        return pivot;
    }

    private static Renderer Part(Transform parent, string name, Vector3 size, Vector3 position, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;

        // No colliders of its own: the CharacterController is the hitbox.
        Object.DestroyImmediate(part.GetComponent<Collider>());

        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;

        Renderer renderer = part.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static Material GetOrCreateMaterial(string name, Color color, float smoothness)
    {
        if (!AssetDatabase.IsValidFolder(GeneratedFolder))
        {
            AssetDatabase.CreateFolder("Assets/Materials", "Generated");
        }

        string path = GeneratedFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);

        return material;
    }
}
