using UnityEngine;
using UnityEngine.Rendering;

// Sits on the Soldier model in the Player prefab.
// Gives every player their own uniform colour, animates the legs,
// makes the soldier crouch and, for other players, holds the weapon in its hands.
public class SoldierLook : MonoBehaviour
{
    // Colours that stand out against the warm map, one per player (max 10).
    public static readonly Color[] Palette =
    {
        new Color(0.12f, 0.52f, 0.62f), // teal
        new Color(0.85f, 0.22f, 0.18f), // red
        new Color(0.22f, 0.34f, 0.85f), // blue
        new Color(0.95f, 0.76f, 0.15f), // yellow
        new Color(0.56f, 0.25f, 0.76f), // purple
        new Color(0.2f, 0.68f, 0.3f),   // green
        new Color(0.95f, 0.45f, 0.7f),  // pink
        new Color(0.92f, 0.92f, 0.92f), // white
        new Color(0.16f, 0.16f, 0.18f), // black
        new Color(0.96f, 0.5f, 0.1f),   // orange
    };

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [SerializeField] private Renderer[] uniformRenderers;

    [Header("Rig")]
    [SerializeField] private Transform body;
    [SerializeField] private Transform leftLeg;
    [SerializeField] private Transform rightLeg;
    [SerializeField] private Transform leftKnee;
    [SerializeField] private Transform rightKnee;
    [SerializeField] private Transform gunSocket;

    // Rotates head, arms and weapon along with where the player is looking.
    [SerializeField] private Transform aim;

    [Header("Looking")]
    [SerializeField] private float maxAimPitch = 70f;
    [SerializeField] private float aimSmoothing = 15f;

    [Header("Walking")]
    [SerializeField] private float stepSpeed = 2.2f;
    [SerializeField] private float legSwing = 35f;

    [Header("Crouching")]
    [SerializeField] private float crouchDrop = 0.4f;
    [SerializeField] private float crouchHipAngle = 70f;
    [SerializeField] private float crouchKneeAngle = 110f;
    [SerializeField] private float crouchSpeed = 10f;

    [Header("Weapon")]
    [SerializeField] private float gunScale = 1f;

    private MaterialPropertyBlock block;
    private Vector3 lastPosition;
    private float phase;
    private float swingWeight;
    private bool crouching;
    private float crouchAmount;
    private float targetPitch;
    private float currentPitch;

    // Hit reaction (purely visual).
    private Color baseColor = Color.white;
    private Color flashColor;
    private float flash;
    private Vector3 flinchTilt;
    private float flinchHead;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        lastPosition = transform.position;
    }

    public void SetColor(int index)
    {
        baseColor = Palette[Mathf.Abs(index) % Palette.Length];
        ApplyColor(baseColor);
    }

    private void ApplyColor(Color color)
    {

        foreach (Renderer r in uniformRenderers)
        {
            if (r == null)
                continue;

            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            r.SetPropertyBlock(block);
        }
    }

    // A material of the uniform, for the hit effect blocks.
    public Material UniformMaterial =>
        uniformRenderers != null && uniformRenderers.Length > 0 && uniformRenderers[0] != null
            ? uniformRenderers[0].sharedMaterial
            : null;

    // Hit: the body jolts in the direction the bullet travelled and the uniform
    // flashes. Headshot: the head snaps back and the flash is white.
    public void Flinch(Vector3 bulletDirection, bool head)
    {
        Vector3 local = transform.InverseTransformDirection(bulletDirection);
        local.y = 0f;
        local.Normalize();

        float angle = head ? 9f : 6f;
        flinchTilt = new Vector3(local.z * angle, 0f, -local.x * angle);
        flinchHead = head ? -22f : -6f;

        flash = 1f;
        flashColor = head ? Color.white : new Color(1f, 0.25f, 0.2f);
    }

    public void SetCrouching(bool value)
    {
        crouching = value;
    }

    // Positive = looking down, same as PlayerLook.
    public void SetAimPitch(float pitch)
    {
        targetPitch = Mathf.Clamp(pitch, -maxAimPitch, maxAimPitch);
    }

    // Flicker during spawn protection. Only the renderers that were on,
    // so that e.g. the tracer doesn't turn on by accident.
    private readonly System.Collections.Generic.List<Renderer> flickerRenderers =
        new System.Collections.Generic.List<Renderer>();

    private bool flickering;

    public void SetFlicker(bool value)
    {
        if (value == flickering)
            return;

        flickering = value;

        if (value)
        {
            flickerRenderers.Clear();

            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r.enabled)
                    flickerRenderers.Add(r);
            }
        }
        else
        {
            foreach (Renderer r in flickerRenderers)
            {
                if (r != null)
                    r.enabled = true;
            }

            flickerRenderers.Clear();
        }
    }

    private void UpdateFlicker()
    {
        if (!flickering)
            return;

        // On/off 8 times per second.
        bool visible = Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;

        foreach (Renderer r in flickerRenderers)
        {
            if (r != null)
                r.enabled = visible;
        }
    }

    // You don't see your own body (the camera is inside your head),
    // but you do see your shadow.
    public void SetFirstPerson()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
    }

    // For other players: put the first-person weapon (which floats in front of the camera)
    // in the soldier's hands.
    public void AttachWeapon(Transform weaponHolder, GameObject model)
    {
        if (gunSocket == null || weaponHolder == null)
            return;

        weaponHolder.SetParent(gunSocket, false);
        weaponHolder.localPosition = Vector3.zero;
        weaponHolder.localRotation = Quaternion.identity;
        weaponHolder.localScale = Vector3.one * gunScale;

        if (model == null)
            return;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();

        if (renderers.Length == 0)
            return;

        // In first-person the weapon is angled towards the centre of the screen.
        // Rotate it so the barrel (centre -> Muzzle) points straight ahead.
        Transform muzzle = model.transform.Find("Muzzle");

        if (muzzle != null)
        {
            Vector3 barrel = muzzle.position - GetBounds(renderers).center;

            if (barrel.sqrMagnitude > 0.0001f)
            {
                weaponHolder.rotation =
                    Quaternion.FromToRotation(barrel, gunSocket.forward) *
                    weaponHolder.rotation;
            }
        }

        // Every weapon has its own first-person offset;
        // shift it so the centre of the weapon sits in the hands.
        weaponHolder.position += gunSocket.position - GetBounds(renderers).center;
    }

    private static Bounds GetBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;

        foreach (Renderer r in renderers)
        {
            bounds.Encapsulate(r.bounds);
        }

        return bounds;
    }

    private void LateUpdate()
    {
        UpdateFlicker();

        float dt = Time.deltaTime;

        if (dt <= 0f)
            return;

        // Speed from the movement, also works for players moving over the network.
        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        lastPosition = transform.position;

        float speed = delta.magnitude / dt;

        // Don't suddenly start running wildly after a teleport (respawn).
        if (speed > 20f)
        {
            speed = 0f;
        }

        swingWeight = Mathf.Lerp(swingWeight, speed > 0.5f ? 1f : 0f, dt * 8f);
        phase += dt * speed * stepSpeed;

        crouchAmount = Mathf.MoveTowards(crouchAmount, crouching ? 1f : 0f, dt * crouchSpeed);

        // Smaller steps while crouching.
        float swing = Mathf.Sin(phase) * legSwing * swingWeight * (1f - crouchAmount * 0.6f);

        // The angle arrives a few times per second; rotate towards it smoothly.
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, dt * aimSmoothing);

        // Hit reaction fades out quickly.
        flinchTilt = Vector3.Lerp(flinchTilt, Vector3.zero, dt * 12f);
        flinchHead = Mathf.Lerp(flinchHead, 0f, dt * 12f);
        UpdateFlash(dt);

        ApplyPose(crouchAmount, currentPitch + flinchHead, swing, flinchTilt);
    }

    private void UpdateFlash(float dt)
    {
        if (flash <= 0f)
            return;

        flash = Mathf.Max(0f, flash - dt / 0.15f);
        ApplyColor(Color.Lerp(baseColor, flashColor, flash));
    }


    // How far the soldier is crouched (0..1) and how far it looks up/down right now.
    // The host stores these for lag compensation (the hitboxes hang on the rig).
    public float CrouchAmount => crouchAmount;
    public float CurrentPitch => currentPitch;

    // Lag compensation: put the body straight into this pose, without animation.
    // The next LateUpdate animates on from the real values again.
    public void SnapPose(float crouch, float pitch)
    {
        ApplyPose(crouch, pitch, 0f, Vector3.zero);
    }

    private void ApplyPose(float crouch, float pitch, float swing, Vector3 tilt)
    {
        float hip = -crouchHipAngle * crouch;
        float knee = crouchKneeAngle * crouch;

        // Bend the knee a little as the leg swings back.
        float leftKneeBend = Mathf.Max(0f, -swing) * 0.8f;
        float rightKneeBend = Mathf.Max(0f, swing) * 0.8f;

        if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(hip + swing, 0f, 0f);
        if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(hip - swing, 0f, 0f);
        if (leftKnee != null) leftKnee.localRotation = Quaternion.Euler(knee + leftKneeBend, 0f, 0f);
        if (rightKnee != null) rightKnee.localRotation = Quaternion.Euler(knee + rightKneeBend, 0f, 0f);

        if (body != null)
        {
            body.localPosition = Vector3.down * crouchDrop * crouch;
            body.localRotation = Quaternion.Euler(tilt);
        }

        if (aim != null)
        {
            aim.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
    }
}
