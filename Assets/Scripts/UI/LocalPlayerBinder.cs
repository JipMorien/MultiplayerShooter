using UnityEngine;

// Sits on the Canvas in the scene.
// The player only spawns once you host/join, so the HUD,
// pause menu and kit buttons are only hooked up to the player then.
public class LocalPlayerBinder : MonoBehaviour
{
    public static LocalPlayerBinder Instance { get; private set; }

    [SerializeField] private HUDController hud;
    [SerializeField] private PauseMenuController pauseMenu;
    [SerializeField] private GameObject deathScreen;

    // Camera that shows the level before your player exists.
    [SerializeField] private GameObject sceneCamera;

    private WeaponManager localWeaponManager;

    private void Awake()
    {
        Instance = this;

        if (deathScreen != null)
        {
            deathScreen.SetActive(false);
        }
    }

    public void Bind(NetworkPlayer player)
    {
        localWeaponManager = player.WeaponManager;

        hud.Bind(player.Health, player.WeaponManager);

        pauseMenu.Bind(
            player.PlayerMovement,
            player.PlayerLook,
            player.WeaponManager
        );

        player.PlayerRespawn.SetDeathScreen(deathScreen);

        if (sceneCamera != null)
        {
            sceneCamera.SetActive(false);
        }
    }

    public void ShowHit()
    {
        hud.ShowHit();
    }

    public void ShowKill()
    {
        hud.ShowKill();
    }

    // The kit buttons call this instead of the Player directly.
    public void SelectKit(KitData kit)
    {
        if (localWeaponManager != null)
        {
            localWeaponManager.SelectKit(kit);
        }
    }
}
