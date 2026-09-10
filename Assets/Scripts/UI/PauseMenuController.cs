using UnityEngine;
using UnityEngine.InputSystem;

public class PauseMenuController : MonoBehaviour
{
    [SerializeField] private GameObject pauseMenu;

    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerLook playerLook;
    [SerializeField] private WeaponManager weaponManager;

    private bool isOpen;

    private void Start()
    {
        CloseMenu();
    }

    private void Update()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (isOpen)
                CloseMenu();
            else
                OpenMenu();
        }
    }

    private void OpenMenu()
    {
        isOpen = true;

        pauseMenu.SetActive(true);

        playerMovement.enabled = false;
        playerLook.enabled = false;
        weaponManager.enabled = false;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void CloseMenu()
    {
        isOpen = false;

        pauseMenu.SetActive(false);

        playerMovement.enabled = true;
        playerLook.enabled = true;
        weaponManager.enabled = true;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}