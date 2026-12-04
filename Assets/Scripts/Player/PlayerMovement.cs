using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float sprintSpeed = 10f;

    [Header("Jumping")]
    [SerializeField] private float jumpHeight = 2f;
    [SerializeField] private float gravity = -20f;
    
    [Header("Crouching")]
    [SerializeField] private float crouchSpeed = 2.5f;
    [SerializeField] private float standingHeight = 2f;
    [SerializeField] private float crouchingHeight = 1f;
    [SerializeField] private Transform cameraHolder;
    [SerializeField] private float standingCameraHeight = 0.7f;
    [SerializeField] private float crouchingCameraHeight = 0.2f;

    private CharacterController controller;
    private float verticalVelocity;
    private bool isCrouching;

    // Off while the in-game menu is open: your keys do nothing, but gravity
    // keeps working, so you don't hang in the air (the game never pauses).
    public bool InputEnabled { get; set; } = true;

    public bool IsCrouching => isCrouching;
    public float StandingHeight => standingHeight;
    public float CrouchingHeight => crouchingHeight;
    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void Update()
    {
        if (Keyboard.current == null)
            return;
        
        if (InputEnabled)
            HandleCrouch();

        // --------------------
        // Movement input
        // --------------------
        

        float x = 0f;
        float z = 0f;

        if (InputEnabled)
        {
            if (Keyboard.current.wKey.isPressed) z += 1f;
            if (Keyboard.current.sKey.isPressed) z -= 1f;
            if (Keyboard.current.dKey.isPressed) x += 1f;
            if (Keyboard.current.aKey.isPressed) x -= 1f;
        }

        Vector3 horizontalMovement =
            transform.right * x +
            transform.forward * z;

        horizontalMovement = Vector3.ClampMagnitude(
            horizontalMovement,
            1f
        );

        // --------------------
        // Sprint
        // --------------------

        bool isSprinting =
            InputEnabled && Keyboard.current.leftShiftKey.isPressed;

        float speed;

        if (isCrouching)
        {
            speed = crouchSpeed;
        }
        else if (isSprinting)
        {
            speed = sprintSpeed;
        }
        else
        {
            speed = walkSpeed;
        }

        horizontalMovement *= speed;

        // --------------------
        // Ground + jump
        // --------------------

        if (controller.isGrounded)
        {
            if (verticalVelocity < 0f)
            {
                verticalVelocity = -2f;
            }

            if (InputEnabled && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                verticalVelocity =
                    Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
        }

        // --------------------
        // Gravity
        // --------------------

        verticalVelocity += gravity * Time.deltaTime;

        // --------------------
        // Final movement
        // --------------------

        Vector3 finalMovement = horizontalMovement;
        finalMovement.y = verticalVelocity;

        controller.Move(
            finalMovement * Time.deltaTime
        );
        
        

    }
    private void HandleCrouch()
    {
        isCrouching = Keyboard.current.leftCtrlKey.isPressed;

        if (isCrouching)
        {
            controller.height = crouchingHeight;
            controller.center = new Vector3(0f, crouchingHeight / 2f, 0f);

            cameraHolder.localPosition = new Vector3(
                0f,
                crouchingCameraHeight,
                0f
            );
        }
        else
        {
            controller.height = standingHeight;
            controller.center = new Vector3(0f, standingHeight / 2f, 0f);

            cameraHolder.localPosition = new Vector3(
                0f,
                standingCameraHeight,
                0f
            );
        }
    }
}