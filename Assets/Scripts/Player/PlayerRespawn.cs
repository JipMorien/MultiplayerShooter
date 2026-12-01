using System.Collections;
using UnityEngine;

public class PlayerRespawn : MonoBehaviour
{
    [SerializeField] private Health health;

    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerLook playerLook;
    [SerializeField] private WeaponManager weaponManager;

    [SerializeField] private float respawnDelay = 5f;

    // Zit in de scene, wordt gezet door LocalPlayerBinder.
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

        // De host zet de health terug; wacht tot dat binnen is,
        // anders start de respawn meteen opnieuw.
        health.RequestRespawnRpc();
        yield return new WaitUntil(() => !health.IsDead);

        weaponManager.ApplyPendingKit();

        if (deathScreen != null)
        {
            deathScreen.SetActive(false);
        }

        playerMovement.enabled = true;
        playerLook.enabled = true;
        weaponManager.enabled = true;

        respawning = false;
    }
}
