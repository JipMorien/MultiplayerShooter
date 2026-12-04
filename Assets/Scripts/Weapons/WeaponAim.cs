using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// Aiming down sights (right mouse button) and the first-person weapon poses:
// - iron sights: the weapon moves to the centre of the screen, with a small zoom
// - scope (sniper): the weapon disappears behind a scope overlay with a big zoom
// - reload: the weapon dips and tilts while the magazine is swapped
// - sprint: the weapon is held lower and turned away
//
// The weapon models have no animations, so everything is done by moving the
// WeaponHolder. Where the iron sights end up is calculated from the shape of
// each model (top centre of the weapon on the centre of the screen); adsOffset
// in WeaponData fine-tunes it. Only runs for your own player.
// Added by WeaponManager.
public class WeaponAim : MonoBehaviour
{
    // The camera near plane was 0.3 m: then a weapon at your eye gets cut off.
    private const float NearPlane = 0.03f;

    // Distance from the eye to the back of the weapon when aiming.
    private const float EyeToWeapon = 0.1f;

    // The sight line sits this far below the top of the weapon.
    private const float SightBelowTop = 0.004f;

    private struct AdsPose
    {
        public Quaternion Rotation;   // straightens the weapon
        public Vector3 Position;      // brings the sights to the centre
        public Vector3 Pivot;         // centre of the weapon (for reload/sprint tilts)
    }

    private WeaponManager weapons;
    private Transform holder;
    private Camera playerCamera;
    private PlayerMovement movement;
    private NetworkObject networkObject;

    private readonly Dictionary<GameObject, AdsPose> poses = new Dictionary<GameObject, AdsPose>();

    private float aim;
    private float sprintPose;
    private bool aimHeld;

    private GameObject hiddenModel;
    private Texture2D scopeTexture;
    private Texture2D blackTexture;

    // 0 = from the hip, 1 = fully aimed (smoothed).
    public float AimAmount => Smooth(aim);

    public bool IsScoped
    {
        get
        {
            WeaponData weapon = weapons != null ? weapons.CurrentWeapon : null;
            return weapon != null && weapon.hasScope && aim > 0.85f;
        }
    }

    // Field of view when fully aimed with the current weapon.
    public float AimFov(float baseFov)
    {
        WeaponData weapon = weapons != null ? weapons.CurrentWeapon : null;

        if (weapon == null)
            return baseFov;

        return weapon.hasScope ? weapon.scopeFov : baseFov / Mathf.Max(1f, weapon.adsZoom);
    }

    public void Init(WeaponManager manager, Transform weaponHolder, Camera cam, PlayerMovement playerMovement)
    {
        weapons = manager;
        holder = weaponHolder;
        playerCamera = cam;
        movement = playerMovement;
        networkObject = GetComponentInParent<NetworkObject>();
    }

    private bool IsLocalOwner =>
        networkObject != null && networkObject.IsSpawned && networkObject.IsOwner;

    private void LateUpdate()
    {
        if (!IsLocalOwner || holder == null || weapons == null)
            return;

        if (playerCamera != null && playerCamera.nearClipPlane > NearPlane)
            playerCamera.nearClipPlane = NearPlane;

        float dt = Time.deltaTime;
        WeaponData weapon = weapons.CurrentWeapon;
        GameObject model = weapons.CurrentModel;

        // --------------------
        // Aim input
        // --------------------

        // WeaponManager is off in the menu and while dead: then you stop aiming.
        aimHeld = weapons.enabled &&
                  weapon != null &&
                  Mouse.current != null &&
                  Mouse.current.rightButton.isPressed &&
                  !weapons.IsReloading;

        float aimSpeed = 1f / Mathf.Max(0.05f, weapon != null ? weapon.adsTime : 0.2f);
        aim = Mathf.MoveTowards(aim, aimHeld ? 1f : 0f, aimSpeed * dt);
        float aimed = Smooth(aim);

        if (movement != null)
        {
            movement.SpeedMultiplier = Mathf.Lerp(1f, weapon != null ? weapon.adsMoveSpeed : 1f, aimed);

            // You can't sprint while aiming.
            if (aimHeld)
                movement.BlockSprint(0.1f);
        }

        bool sprinting = movement != null && movement.IsSprinting && !weapons.IsReloading;
        sprintPose = Mathf.MoveTowards(sprintPose, sprinting ? 1f : 0f, dt * 6f);

        // --------------------
        // Pose
        // --------------------

        AdsPose ads = model != null ? GetPose(model) : new AdsPose { Rotation = Quaternion.identity };
        Vector3 adsPosition = ads.Position + (weapon != null ? weapon.adsOffset : Vector3.zero);

        Quaternion baseRotation = Quaternion.Slerp(Quaternion.identity, ads.Rotation, aimed);
        Vector3 basePosition = Vector3.Lerp(Vector3.zero, adsPosition, aimed);

        // Extra tilts (reload, sprint) rotate around the centre of the weapon.
        ReloadPose(weapons.ReloadProgress, out Quaternion reloadRotation, out Vector3 reloadOffset);

        float sprint = Smooth(sprintPose);
        Quaternion sprintRotation = Quaternion.Euler(10f * sprint, -28f * sprint, 12f * sprint);
        Vector3 sprintOffset = new Vector3(-0.03f, -0.05f, -0.02f) * sprint;

        Quaternion extra = sprintRotation * reloadRotation;
        Vector3 pivot = ads.Pivot;

        holder.localRotation = baseRotation * extra;
        holder.localPosition = basePosition + baseRotation * (pivot - extra * pivot) + reloadOffset + sprintOffset;

        // --------------------
        // Scope: hide the weapon behind the overlay
        // --------------------

        SetModelHidden(IsScoped ? model : null);
    }

    // Reload: lower and tilt (0-20%), swap the magazine with a small bump (45-60%),
    // and bring it back up (80-100%).
    private static void ReloadPose(float t, out Quaternion rotation, out Vector3 offset)
    {
        if (t <= 0f)
        {
            rotation = Quaternion.identity;
            offset = Vector3.zero;
            return;
        }

        float weight = t < 0.2f ? Smooth(t / 0.2f) : t > 0.8f ? Smooth((1f - t) / 0.2f) : 1f;
        float bump = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.45f) / 0.15f)) * 0.025f;

        rotation = Quaternion.Euler(22f * weight, -12f * weight, -32f * weight);
        offset = new Vector3(0.01f * weight, -0.09f * weight + bump, -0.04f * weight);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // --------------------
    // Where the iron sights go
    // --------------------

    private AdsPose GetPose(GameObject model)
    {
        if (poses.TryGetValue(model, out AdsPose pose))
            return pose;

        // Forget weapons that were destroyed (new kit after a respawn).
        if (poses.Count > 8)
        {
            List<GameObject> gone = new List<GameObject>();

            foreach (GameObject key in poses.Keys)
                if (key == null) gone.Add(key);

            foreach (GameObject key in gone)
                poses.Remove(key);
        }

        pose = CalculatePose(model);
        poses[model] = pose;
        return pose;
    }

    // Works in WeaponHolder space, which is the camera's space when the holder
    // is in its rest position. The weapon models never move inside the holder,
    // so this stays correct whatever pose the holder has right now.
    private AdsPose CalculatePose(GameObject model)
    {
        List<Vector3> points = new List<Vector3>();

        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh != null)
                AddCorners(points, filter.sharedMesh.bounds, filter.transform);
        }

        foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (skinned.sharedMesh != null)
                AddCorners(points, skinned.sharedMesh.bounds, skinned.transform);
        }

        if (points.Count == 0)
            return new AdsPose { Rotation = Quaternion.identity };

        Bounds hip = BoundsOf(points, Quaternion.identity);

        // Straighten the weapon: barrel straight ahead, top of the weapon up.
        // The models are built along their own axes, so take the model axis that
        // is closest to the barrel (centre -> Muzzle). Using that line itself
        // tilts the weapon a few degrees, because the magazine and stock pull
        // the centre down, and then the sights no longer line up with the bullet.
        Quaternion rotation = Quaternion.identity;
        Transform muzzle = model.transform.Find("Muzzle");

        if (muzzle != null)
        {
            Vector3 barrel = holder.InverseTransformPoint(muzzle.position) - hip.center;

            if (barrel.sqrMagnitude > 0.0001f)
            {
                Transform frame = muzzle.parent != null ? muzzle.parent : model.transform;
                Vector3 forward = ClosestAxis(frame, barrel, Vector3.zero);
                Vector3 up = ClosestAxis(frame, Vector3.up, forward);
                rotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up));
            }
        }

        // Top centre of the straightened weapon on the centre of the screen,
        // with the back of the weapon a little in front of your eye.
        Bounds aimed = BoundsOf(points, rotation);

        Vector3 position = new Vector3(
            -aimed.center.x,
            -aimed.max.y - SightBelowTop,
            EyeToWeapon - aimed.min.z);

        return new AdsPose
        {
            Rotation = rotation,
            Position = position,
            Pivot = hip.center,
        };
    }

    // The axis of the model (in WeaponHolder space) that points most along
    // direction, skipping axes along exclude.
    private Vector3 ClosestAxis(Transform frame, Vector3 direction, Vector3 exclude)
    {
        Vector3[] axes = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        Vector3 best = direction.normalized;
        float bestDot = float.MinValue;

        foreach (Vector3 axis in axes)
        {
            Vector3 a = holder.InverseTransformDirection(frame.TransformDirection(axis)).normalized;

            if (Mathf.Abs(Vector3.Dot(a, exclude)) > 0.5f)
                continue;

            float dot = Vector3.Dot(a, direction.normalized);

            if (dot > bestDot)
            {
                bestDot = dot;
                best = a;
            }
        }

        return best;
    }

    private void AddCorners(List<Vector3> points, Bounds bounds, Transform owner)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? min.x : max.x,
                (i & 2) == 0 ? min.y : max.y,
                (i & 4) == 0 ? min.z : max.z);

            points.Add(holder.InverseTransformPoint(owner.TransformPoint(corner)));
        }
    }

    private static Bounds BoundsOf(List<Vector3> points, Quaternion rotation)
    {
        Bounds bounds = new Bounds(rotation * points[0], Vector3.zero);

        for (int i = 1; i < points.Count; i++)
            bounds.Encapsulate(rotation * points[i]);

        return bounds;
    }

    // --------------------
    // Scope
    // --------------------

    private void SetModelHidden(GameObject model)
    {
        if (model == hiddenModel)
            return;

        SetRenderers(hiddenModel, true);
        SetRenderers(model, false);
        hiddenModel = model;
    }

    private static void SetRenderers(GameObject model, bool visible)
    {
        if (model == null)
            return;

        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            r.enabled = visible;
    }

    private void OnGUI()
    {
        if (!IsLocalOwner || !IsScoped || Event.current.type != EventType.Repaint)
            return;

        if (scopeTexture == null)
            CreateScopeTextures();

        // A round scope in the middle, black on the left and right.
        float size = Screen.height;
        float x = (Screen.width - size) / 2f;

        GUI.DrawTexture(new Rect(0f, 0f, x + 1f, Screen.height), blackTexture);
        GUI.DrawTexture(new Rect(x + size - 1f, 0f, x + 1f, Screen.height), blackTexture);
        GUI.DrawTexture(new Rect(x, 0f, size, size), scopeTexture);
    }

    private void CreateScopeTextures()
    {
        blackTexture = new Texture2D(1, 1);
        blackTexture.SetPixel(0, 0, Color.black);
        blackTexture.Apply();

        const int size = 1024;
        scopeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        float centre = (size - 1) / 2f;
        float radius = size * 0.47f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - centre;
                float dy = y - centre;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                // Black outside the lens, with a soft dark edge.
                float alpha = Mathf.Clamp01((distance - radius + 10f) / 10f);
                alpha = Mathf.Max(alpha, Mathf.Clamp01((distance - radius * 0.85f) / (radius * 0.15f)) * 0.35f);

                // Crosshair: thin lines in the middle, thick posts towards the edge.
                float fromCentre = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                float lineWidth = fromCentre > radius * 0.45f ? 5f : 1.2f;

                bool onLine = (Mathf.Abs(dx) <= lineWidth && Mathf.Abs(dy) > 6f) ||
                              (Mathf.Abs(dy) <= lineWidth && Mathf.Abs(dx) > 6f);

                if (onLine && distance < radius)
                    alpha = 1f;

                // Small dot in the centre.
                if (distance < 2.2f)
                    alpha = 1f;

                pixels[y * size + x] = new Color(0f, 0f, 0f, alpha);
            }
        }

        scopeTexture.SetPixels(pixels);
        scopeTexture.Apply();
    }

    private void OnDisable()
    {
        SetModelHidden(null);
    }

    private void OnDestroy()
    {
        if (scopeTexture != null) Destroy(scopeTexture);
        if (blackTexture != null) Destroy(blackTexture);
    }
}
