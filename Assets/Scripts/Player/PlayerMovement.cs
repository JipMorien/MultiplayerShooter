using UnityEngine;
using UnityEngine.InputSystem;

// Movement in the style of a modern arcade shooter (think Call of Duty):
// responsive but with a bit of weight, sprint, slide from a sprint, smooth crouch,
// limited air control and a forgiving jump (coyote time + jump buffer).
//
// Speeds are tuned for this player, who is 1.2 m tall (CharacterController height).
// Every value can be tweaked on the Player prefab while playing.
//
// Controls: WASD move, Shift sprint (forward only), Space jump,
// Ctrl or C crouch, Ctrl or C while sprinting = slide.
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Speed (m/s)")]
    [SerializeField] private float walkingSpeed = 3.6f;
    [SerializeField] private float sprintingSpeed = 5.6f;
    [SerializeField] private float crouchingSpeed = 1.8f;
    [Tooltip("Walking backwards is a bit slower than forwards.")]
    [SerializeField] private float backwardsFactor = 0.8f;

    [Header("Acceleration (m/s per second)")]
    [Tooltip("How fast you reach full speed: high = snappy, low = heavy.")]
    [SerializeField] private float groundAcceleration = 40f;
    [Tooltip("How fast you stop when you let go of the keys.")]
    [SerializeField] private float groundDeceleration = 28f;
    [Tooltip("Steering in the air. Much lower than on the ground: a jump commits you.")]
    [SerializeField] private float airAcceleration = 7f;

    [Header("Jumping")]
    [Tooltip("Jump height in metres (the player is 1.2 m tall).")]
    [SerializeField] private float jumpApexHeight = 0.75f;
    [SerializeField] private float gravityStrength = 20f;
    [Tooltip("Falling is a bit faster than rising, which makes jumps feel less floaty.")]
    [SerializeField] private float fallGravityMultiplier = 1.35f;
    [Tooltip("You can still jump this long after walking off an edge.")]
    [SerializeField] private float coyoteTime = 0.1f;
    [Tooltip("A jump pressed this long before landing still counts.")]
    [SerializeField] private float jumpBufferTime = 0.12f;
    [Tooltip("Pushes you onto the ground so you don't bounce when walking down slopes.")]
    [SerializeField] private float groundStickSpeed = 4f;

    [Header("Slide")]
    [SerializeField] private float slideStartSpeed = 7.4f;
    [Tooltip("How fast a slide loses speed.")]
    [SerializeField] private float slideFriction = 7f;
    [SerializeField] private float slideMaxDuration = 0.85f;
    [Tooltip("Degrees per second you can steer during a slide.")]
    [SerializeField] private float slideSteering = 70f;
    [SerializeField] private float slideCooldown = 0.6f;

    [Header("Crouching")]
    [SerializeField] private float standingHeight = 2f;
    [SerializeField] private float crouchingHeight = 1f;
    [Tooltip("How fast the height changes between standing and crouching (per second).")]
    [SerializeField] private float crouchTransitionSpeed = 10f;
    [SerializeField] private Transform cameraHolder;
    [SerializeField] private float standingCameraHeight = 0.7f;
    [SerializeField] private float crouchingCameraHeight = 0.2f;

    private CharacterController controller;

    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private float currentHeight;

    private bool crouched;
    private bool sliding;
    private bool sprinting;
    private float slideTime;
    private float slideCooldownUntil;
    private float sprintBlockedUntil;
    private float lastGroundedTime = -10f;
    private float lastJumpPressedTime = -10f;

    private readonly RaycastHit[] headroomHits = new RaycastHit[8];

    // Off while the in-game menu is open: your keys do nothing, but gravity
    // keeps working, so you don't hang in the air (the game never pauses).
    public bool InputEnabled { get; set; } = true;

    // Slower while aiming down sights (set by WeaponAim every frame).
    public float SpeedMultiplier { get; set; } = 1f;

    // Low hitbox: crouching or sliding. Synced to other players by NetworkPlayer.
    public bool IsCrouching => crouched || sliding;
    public bool IsSliding => sliding;
    public bool IsSprinting => sprinting;
    public bool IsGrounded => controller != null && controller.isGrounded;
    public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;
    public float HorizontalSpeed => horizontalVelocity.magnitude;

    public float StandingHeight => standingHeight;
    public float CrouchingHeight => crouchingHeight;
    public float SprintingSpeed => sprintingSpeed;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        currentHeight = standingHeight;
        ApplyHeight();
    }

    // Shooting stops a sprint for a moment (WeaponManager calls this).
    public void BlockSprint(float seconds)
    {
        sprintBlockedUntil = Mathf.Max(sprintBlockedUntil, Time.time + seconds);
        sprinting = false;
    }

    // After a respawn: no leftover speed from before you died.
    private void OnEnable()
    {
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
        sliding = false;
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        if (dt <= 0f)
            return;

        // --------------------
        // Input
        // --------------------

        Keyboard keyboard = Keyboard.current;
        bool hasInput = InputEnabled && keyboard != null;

        Vector2 input = Vector2.zero;
        bool sprintHeld = false;
        bool crouchHeld = false;
        bool crouchPressed = false;

        if (hasInput)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;

            sprintHeld = keyboard.leftShiftKey.isPressed;
            crouchHeld = keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed;
            crouchPressed = keyboard.leftCtrlKey.wasPressedThisFrame || keyboard.cKey.wasPressedThisFrame;

            if (keyboard.spaceKey.wasPressedThisFrame)
                lastJumpPressedTime = Time.time;
        }

        Vector3 wishDirection = transform.right * input.x + transform.forward * input.y;
        wishDirection = Vector3.ClampMagnitude(wishDirection, 1f);

        bool grounded = controller.isGrounded;

        if (grounded)
            lastGroundedTime = Time.time;

        // --------------------
        // Slide start: crouch while sprinting fast enough
        // --------------------

        bool wasSprinting = sprinting;

        if (crouchPressed && grounded && wasSprinting && !sliding &&
            Time.time >= slideCooldownUntil &&
            horizontalVelocity.magnitude >= sprintingSpeed * 0.8f)
        {
            sliding = true;
            slideTime = 0f;
            crouched = false;

            Vector3 direction = horizontalVelocity.normalized;
            horizontalVelocity = direction * Mathf.Max(horizontalVelocity.magnitude, slideStartSpeed);
        }

        // --------------------
        // Horizontal movement
        // --------------------

        if (sliding)
        {
            sprinting = false;
            UpdateSlide(dt, wishDirection, grounded, crouchHeld);
        }
        else
        {
            // Crouch: hold the key. Without room above your head you stay crouched.
            crouched = crouchHeld || (crouched && !CanStandUp());

            // Sprint: forward only, not crouched, not right after shooting.
            sprinting = sprintHeld && input.y > 0.1f && !crouched &&
                        Time.time >= sprintBlockedUntil;

            float targetSpeed = crouched ? crouchingSpeed : sprinting ? sprintingSpeed : walkingSpeed;

            if (input.y < -0.1f)
                targetSpeed *= backwardsFactor;

            targetSpeed *= SpeedMultiplier;

            Vector3 targetVelocity = wishDirection * targetSpeed;

            if (grounded)
            {
                // Speed up towards where you want to go; slow down when you let go.
                float rate = wishDirection.sqrMagnitude > 0.01f ? groundAcceleration : groundDeceleration;
                horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, rate * dt);
            }
            else if (wishDirection.sqrMagnitude > 0.01f)
            {
                // In the air you can steer a little, but you keep your momentum:
                // never faster than the speed you jumped with (or your normal speed).
                float maxAirSpeed = Mathf.Max(horizontalVelocity.magnitude, targetSpeed);
                Vector3 steered = Vector3.MoveTowards(horizontalVelocity, targetVelocity, airAcceleration * dt);
                horizontalVelocity = Vector3.ClampMagnitude(steered, maxAirSpeed);
            }
        }

        // --------------------
        // Jump
        // --------------------

        bool jumpBuffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime && verticalVelocity <= 0.01f;

        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -groundStickSpeed;

        if (jumpBuffered && canJump)
        {
            if (crouched && !sliding)
            {
                // Like in most shooters: jump while crouched = stand up first.
                if (CanStandUp())
                    crouched = false;

                lastJumpPressedTime = -10f;
            }
            else if (!sliding || CanStandUp())
            {
                // A jump out of a slide keeps the slide's speed.
                if (sliding)
                    EndSlide(false);

                verticalVelocity = Mathf.Sqrt(2f * gravityStrength * jumpApexHeight);
                lastJumpPressedTime = -10f;
                lastGroundedTime = -10f;
                grounded = false;
            }
        }

        // --------------------
        // Gravity
        // --------------------

        if (!grounded)
        {
            float gravity = gravityStrength * (verticalVelocity < 0f ? fallGravityMultiplier : 1f);
            verticalVelocity -= gravity * dt;
        }

        // --------------------
        // Move
        // --------------------

        UpdateHeight(dt);

        Vector3 move = horizontalVelocity + Vector3.up * verticalVelocity;
        CollisionFlags flags = controller.Move(move * dt);

        // Head against the ceiling: stop rising.
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;

        // Walked into a wall: don't keep (invisible) speed into it.
        Vector3 actual = controller.velocity;
        actual.y = 0f;

        if (actual.sqrMagnitude < horizontalVelocity.sqrMagnitude)
            horizontalVelocity = actual;
    }

    private void UpdateSlide(float dt, Vector3 wishDirection, bool grounded, bool crouchHeld)
    {
        slideTime += dt;

        float speed = Mathf.Max(0f, horizontalVelocity.magnitude - slideFriction * dt);
        Vector3 direction = horizontalVelocity.sqrMagnitude > 0.0001f
            ? horizontalVelocity.normalized
            : transform.forward;

        // A little bit of steering, so you can follow a corner.
        if (wishDirection.sqrMagnitude > 0.01f)
        {
            direction = Vector3.RotateTowards(
                direction, wishDirection.normalized, slideSteering * Mathf.Deg2Rad * dt, 0f);
        }

        horizontalVelocity = direction * speed;

        bool tooSlow = speed <= crouchingSpeed + 0.3f;
        bool tooLong = slideTime >= slideMaxDuration;

        // Off an edge: the slide ends, but you keep the speed in the air.
        if (!grounded || tooSlow || tooLong)
            EndSlide(crouchHeld || !CanStandUp());
    }

    private void EndSlide(bool stayCrouched)
    {
        sliding = false;
        crouched = stayCrouched;
        slideCooldownUntil = Time.time + slideCooldown;
    }

    // --------------------
    // Height (crouch / slide)
    // --------------------

    private void UpdateHeight(float dt)
    {
        float target = IsCrouching ? crouchingHeight : standingHeight;
        float step = crouchTransitionSpeed * Mathf.Abs(standingHeight - crouchingHeight) * dt;
        currentHeight = Mathf.MoveTowards(currentHeight, target, step);

        ApplyHeight();
    }

    private void ApplyHeight()
    {
        if (controller == null)
            return;

        // The feet stay on the ground: the centre moves along with the height.
        controller.height = currentHeight;
        controller.center = new Vector3(0f, currentHeight / 2f, 0f);

        if (cameraHolder != null)
        {
            float range = standingHeight - crouchingHeight;
            float t = range > 0.001f ? (currentHeight - crouchingHeight) / range : 1f;

            cameraHolder.localPosition = new Vector3(
                0f,
                Mathf.Lerp(crouchingCameraHeight, standingCameraHeight, t),
                0f);
        }
    }

    // Is there room to stand up? Looks for anything above your head except yourself.
    private bool CanStandUp()
    {
        float missing = standingHeight - currentHeight;

        if (missing <= 0.01f)
            return true;

        float radius = controller.radius * 0.95f;
        Vector3 start = transform.position + Vector3.up * (currentHeight - controller.radius);

        int count = Physics.SphereCastNonAlloc(
            start, radius, Vector3.up, headroomHits,
            missing + controller.skinWidth, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (!headroomHits[i].collider.transform.IsChildOf(transform))
                return false;
        }

        return true;
    }
}
