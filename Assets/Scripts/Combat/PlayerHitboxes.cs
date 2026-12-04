using UnityEngine;

// Hitboxes that follow the soldier model: a box per body part, hung on the
// bones of the rig, so they bend along with crouching, walking and looking
// up/down. The movement capsule (CharacterController) is no longer hit by
// bullets: it is much wider than the soldier.
//
// The boxes are triggers on the Ignore Raycast layer, so movement, name tags
// and other raycasts don't notice them; only Ballistics.Trace looks for them.
// Select a player in the Scene view during Play mode to see them.
public static class PlayerHitboxes
{
    private const int IgnoreRaycastLayer = 2;

    // Sizes in the soldier's own units (the model is scaled by 0.6).
    private struct Part
    {
        public string Bone;
        public HitZone Zone;
        public Vector3 Center;
        public Vector3 Size;

        public Part(string bone, HitZone zone, Vector3 center, Vector3 size)
        {
            Bone = bone;
            Zone = zone;
            Center = center;
            Size = size;
        }
    }

    private static readonly Part[] Parts =
    {
        // Head + helmet. Hangs on Aim, so it tilts along when looking up/down.
        new Part("Body/Aim", HitZone.Head, new Vector3(0f, 0.37f, 0.01f), new Vector3(0.36f, 0.42f, 0.4f)),
        new Part("Body/Aim", HitZone.Body, new Vector3(0f, 0.13f, 0f), new Vector3(0.2f, 0.1f, 0.2f)),          // neck

        // Torso with vest, belt, pouch and backpack.
        new Part("Body", HitZone.Body, new Vector3(0f, 1.25f, -0.05f), new Vector3(0.6f, 0.66f, 0.56f)),

        new Part("Body/Aim/LeftArm", HitZone.Body, new Vector3(0f, -0.3f, 0f), new Vector3(0.22f, 0.66f, 0.24f)),
        new Part("Body/Aim/RightArm", HitZone.Body, new Vector3(0f, -0.3f, 0f), new Vector3(0.22f, 0.66f, 0.24f)),

        // Thigh hangs on the hip, shin + boot on the knee.
        new Part("Body/LeftLeg", HitZone.Body, new Vector3(0f, -0.22f, 0f), new Vector3(0.24f, 0.48f, 0.26f)),
        new Part("Body/LeftLeg/Knee", HitZone.Body, new Vector3(0f, -0.25f, 0.03f), new Vector3(0.24f, 0.52f, 0.32f)),
        new Part("Body/RightLeg", HitZone.Body, new Vector3(0f, -0.22f, 0f), new Vector3(0.24f, 0.48f, 0.26f)),
        new Part("Body/RightLeg/Knee", HitZone.Body, new Vector3(0f, -0.25f, 0.03f), new Vector3(0.24f, 0.52f, 0.32f)),
    };

    public static void Build(Transform soldier, Health owner)
    {
        int built = 0;

        foreach (Part part in Parts)
        {
            Transform bone = soldier.Find(part.Bone);

            if (bone == null)
            {
                Debug.LogWarning($"[Hitboxes] Bone '{part.Bone}' not found on {soldier.name}.");
                continue;
            }

            GameObject go = new GameObject(part.Zone == HitZone.Head ? "Hitbox_Head" : "Hitbox");
            go.layer = IgnoreRaycastLayer;
            go.transform.SetParent(bone, false);

            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = part.Center;
            box.size = part.Size;

            go.AddComponent<Hitbox>().Init(part.Zone, owner);
            built++;
        }

        if (built == 0)
            Debug.LogError($"[Hitboxes] No hitboxes built for {soldier.name}: this player can't be hit.");
    }
}
