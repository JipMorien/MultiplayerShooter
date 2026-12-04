using UnityEngine;
using UnityEngine.InputSystem;

// Sits on PlayerCamera. Makes walking, landing and shooting feel physical:
// head bob, an FOV boost when sprinting, a dip on landing and a kick when shooting.
// CameraHolder handles crouching and looking, so this only moves the camera itself.
public class CameraFeel : MonoBehaviour
{
    [Header("Head bob")]
    [SerializeField] private float bobFrequency = 1.6f;
    [SerializeField] private float bobAmount = 0.045f;

    [Header("Sprint FOV")]
    [SerializeField] private float sprintFovBoost = 8f;
    [SerializeField] private float sprintFovMinSpeed = 4.5f;
    [SerializeField] private float fovLerpSpeed = 8f;

    [Header("Landing")]
    [SerializeField] private float landingDip = 0.12f;
    [SerializeField] private float landingRecovery = 8f;

    [Header("Slide")]
    [SerializeField] private float slideFovBoost = 10f;
    [SerializeField] private float slideTilt = 4f;

    [Header("Shot kick")]
    [SerializeField] private float kickRecovery = 12f;

    private Camera cam;
    private CharacterController controller;
    private PlayerMovement movement;
    private WeaponAim weaponAim;
    private float tilt;

    private Vector3 startLocalPosition;
    private float baseFov;

    private float bobTimer;
    private float bobWeight;

    private bool wasGrounded = true;
    private float airborneVelocity;
    private float landingOffset;

    private float kickPitch;
    private float kickYaw;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        controller = GetComponentInParent<CharacterController>();
        movement = GetComponentInParent<PlayerMovement>();

        startLocalPosition = transform.localPosition;
        baseFov = cam.fieldOfView;
    }

    public void Kick(float degrees)
    {
        kickPitch += degrees;
        kickYaw += Random.Range(-degrees, degrees) * 0.3f;
    }

    private void LateUpdate()
    {
        // The camera is off for other players.
        if (!cam.enabled || controller == null)
            return;

        float dt = Time.deltaTime;

        Vector3 horizontalVelocity = controller.velocity;
        horizontalVelocity.y = 0f;
        float speed = horizontalVelocity.magnitude;
        bool grounded = controller.isGrounded;

        // --------------------
        // Head bob
        // --------------------

        bool moving = grounded && speed > 0.5f;
        bobWeight = Mathf.Lerp(bobWeight, moving ? 1f : 0f, dt * 8f);
        bobTimer += dt * speed * bobFrequency;

        if (weaponAim == null)
            weaponAim = transform.root.GetComponentInChildren<WeaponAim>(true);

        float aimed = weaponAim != null ? weaponAim.AimAmount : 0f;

        float amount = bobAmount * Mathf.Clamp(speed / 5f, 0.5f, 1.6f) * bobWeight;

        // Steadier while aiming down sights.
        amount *= 1f - 0.85f * aimed;

        Vector3 bobOffset = new Vector3(
            Mathf.Cos(bobTimer * 0.5f) * amount * 0.6f,
            Mathf.Sin(bobTimer) * amount,
            0f
        );

        // --------------------
        // Landing
        // --------------------

        if (!grounded)
        {
            airborneVelocity = Mathf.Min(airborneVelocity, controller.velocity.y);
        }
        else if (!wasGrounded)
        {
            float impact = Mathf.Clamp01(-airborneVelocity / 12f);
            landingOffset = -landingDip * impact;
            airborneVelocity = 0f;
        }

        wasGrounded = grounded;
        landingOffset = Mathf.Lerp(landingOffset, 0f, dt * landingRecovery);

        transform.localPosition =
            startLocalPosition +
            bobOffset +
            Vector3.up * landingOffset;

        // --------------------
        // Sprint FOV
        // --------------------

        bool sprinting = movement != null
            ? movement.IsSprinting && speed > sprintFovMinSpeed
            : Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed && speed > sprintFovMinSpeed;

        bool sliding = movement != null && movement.IsSliding;

        // FOV from the options menu.
        baseFov = GameSettings.Fov;

        float targetFov = baseFov + (sliding ? slideFovBoost : sprinting ? sprintFovBoost : 0f);

        // Aiming zooms in (iron sights a little, a scope a lot). Fast, so a scope snaps in.
        if (weaponAim != null && aimed > 0f)
        {
            targetFov = Mathf.Lerp(targetFov, weaponAim.AimFov(baseFov), aimed);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, dt * 25f);
        }
        else
        {
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, dt * fovLerpSpeed);
        }

        // --------------------
        // Shot kick
        // --------------------

        kickPitch = Mathf.Lerp(kickPitch, 0f, dt * kickRecovery);
        kickYaw = Mathf.Lerp(kickYaw, 0f, dt * kickRecovery);

        // Lean a little into a slide.
        tilt = Mathf.Lerp(tilt, sliding ? slideTilt : 0f, dt * 10f);

        transform.localRotation = Quaternion.Euler(-kickPitch, kickYaw, tilt);
    }
}
