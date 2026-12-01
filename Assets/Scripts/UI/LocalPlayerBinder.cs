using UnityEngine;

// Zit op de Canvas in de scene.
// De speler wordt nu pas gespawnd als je host/joint, dus de HUD,
// het pauzemenu en de kit-knoppen worden pas dan aan de speler gekoppeld.
public class LocalPlayerBinder : MonoBehaviour
{
    public static LocalPlayerBinder Instance { get; private set; }

    [SerializeField] private HUDController hud;
    [SerializeField] private PauseMenuController pauseMenu;
    [SerializeField] private GameObject deathScreen;

    // Camera die het level laat zien voordat je speler er is.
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

    // De kit-knoppen roepen dit aan in plaats van direct de Player.
    public void SelectKit(KitData kit)
    {
        if (localWeaponManager != null)
        {
            localWeaponManager.SelectKit(kit);
        }
    }
}
