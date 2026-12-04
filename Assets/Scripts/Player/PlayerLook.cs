using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerLook : MonoBehaviour
{
    [SerializeField] private Transform playerBody;
    [SerializeField] private float sensitivity = 0.15f;

    private float verticalRotation = 0f;
    private Camera playerCamera;

    // Positive = looking down. Shared so others see where you are looking.
    public float Pitch => verticalRotation;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        if (Mouse.current == null)
            return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        // Sensitivity from the options menu (scales the value on the prefab).
        float scaled = sensitivity * (GameSettings.Sensitivity / GameSettings.DefaultSensitivity);

        // Zoomed in (aiming, scope): turn slower in proportion, so aiming stays controllable.
        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>();

        if (playerCamera != null && GameSettings.Fov > 1f)
            scaled *= Mathf.Min(1f, playerCamera.fieldOfView / GameSettings.Fov);

        float mouseX = mouseDelta.x * scaled;
        float mouseY = mouseDelta.y * scaled;

        // Left/right: rotate the whole player.
        playerBody.Rotate(Vector3.up * mouseX);

        // Up/down: rotate only the CameraHolder.
        verticalRotation -= mouseY;
        verticalRotation = Mathf.Clamp(verticalRotation, -90f, 90f);

        transform.localRotation = Quaternion.Euler(
            verticalRotation,
            0f,
            0f
        );
    }
}