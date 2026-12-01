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
        // Voor het joinen is er nog geen speler: alleen het menu verbergen,
        // de cursor moet vrij blijven voor de Host/Join knoppen.
        if (playerMovement == null)
        {
            pauseMenu.SetActive(false);
            return;
        }

        CloseMenu();
    }

    // Wordt aangeroepen zodra de eigen speler gespawnd is.
    public void Bind(
        PlayerMovement movement,
        PlayerLook look,
        WeaponManager weapons)
    {
        playerMovement = movement;
        playerLook = look;
        weaponManager = weapons;

        CloseMenu();
    }

    private void Update()
    {
        if (Keyboard.current == null || playerMovement == null)
            return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (isOpen)
                CloseMenu();
            else
                OpenMenu();
        }
    }

    // In multiplayer gaat de game gewoon door, dit menu
    // zet alleen je eigen input uit.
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
