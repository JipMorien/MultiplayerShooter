using UnityEngine;
using UnityEngine.InputSystem;

// Opens and closes the in-game menu with Esc and turns your input off meanwhile.
// The screen itself is InGameMenu; the old PauseMenu panel in the scene is no longer used.
public class PauseMenuController : MonoBehaviour
{
    public static PauseMenuController Instance { get; private set; }

    // Old panel from the scene, stays hidden.
    [SerializeField] private GameObject pauseMenu;

    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerLook playerLook;
    [SerializeField] private WeaponManager weaponManager;

    private bool isOpen;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        if (pauseMenu != null)
        {
            pauseMenu.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // Called as soon as your own player has spawned.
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
            if (!isOpen)
            {
                OpenMenu();
            }
            else if (InGameMenu.Instance == null || !InGameMenu.Instance.Back())
            {
                CloseMenu();
            }
        }
    }

    // In multiplayer the game keeps running, this menu
    // only turns off your own input.
    public void OpenMenu()
    {
        isOpen = true;

        if (InGameMenu.Instance != null)
            InGameMenu.Instance.Show();

        SetInput(false);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void CloseMenu()
    {
        isOpen = false;

        if (InGameMenu.Instance != null)
            InGameMenu.Instance.Hide();

        // Dead? Then PlayerRespawn turns input back on itself after the respawn.
        NetworkPlayer local = NetworkPlayer.Local;
        bool dead = local != null && local.Health.IsDead;

        if (!dead)
            SetInput(true);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void SetInput(bool enabled)
    {
        // Movement stays on (gravity, landing); only your keys are ignored.
        if (playerMovement != null)
        {
            playerMovement.InputEnabled = enabled;

            if (enabled)
                playerMovement.enabled = true;
        }
        if (playerLook != null) playerLook.enabled = enabled;
        if (weaponManager != null) weaponManager.enabled = enabled;
    }
}
