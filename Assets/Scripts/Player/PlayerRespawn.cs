using System.Collections;
using UnityEngine;

public class PlayerRespawn : MonoBehaviour
{
    [SerializeField] private Health health;

    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerLook playerLook;
    [SerializeField] private WeaponManager weaponManager;

    [SerializeField] private float respawnDelay = 5f;

    // Lives in the scene, set by LocalPlayerBinder.
    private GameObject deathScreen;

    private NetworkPlayer networkPlayer;
    private bool respawning;

    private void Awake()
    {
        networkPlayer = GetComponent<NetworkPlayer>();
    }

    public void SetDeathScreen(GameObject screen)
    {
        deathScreen = screen;
    }

    private void Update()
    {
        if (!health.IsSpawned)
            return;

        if (health.IsDead && !respawning)
        {
            StartCoroutine(Respawn());
        }
    }

    private IEnumerator Respawn()
    {
        respawning = true;

        playerMovement.enabled = false;
        playerLook.enabled = false;
        weaponManager.enabled = false;

        if (deathScreen != null)
        {
            deathScreen.SetActive(true);
        }

        yield return new WaitForSeconds(respawnDelay);

        networkPlayer.MoveToRandomSpawn();

        // The host restores the health; wait until that arrives,
        // otherwise the respawn starts again right away.
        health.RequestRespawnRpc();
        yield return new WaitUntil(() => !health.IsDead);

        weaponManager.ApplyPendingKit();

        if (deathScreen != null)
        {
            deathScreen.SetActive(false);
        }

        // Is the menu open? Then only enable input once you close the menu.
        bool menuOpen = PauseMenuController.Instance != null && PauseMenuController.Instance.IsOpen;

        // Movement always runs again (gravity); with the menu open your keys stay ignored.
        playerMovement.enabled = true;
        playerMovement.InputEnabled = !menuOpen;

        if (!menuOpen)
        {
            playerLook.enabled = true;
            weaponManager.enabled = true;
        }

        respawning = false;
    }
}
