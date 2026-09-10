using System.Collections;
using UnityEngine;

public class PlayerRespawn : MonoBehaviour
{
    [SerializeField] private Health health;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private GameObject deathScreen;

    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerLook playerLook;
    [SerializeField] private WeaponManager weaponManager;

    [SerializeField] private float respawnDelay = 5f;

    private CharacterController controller;
    private bool respawning;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void Update()
    {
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

        deathScreen.SetActive(true);

        yield return new WaitForSeconds(respawnDelay);

        controller.enabled = false;
        transform.position = spawnPoint.position;
        transform.rotation = spawnPoint.rotation;
        controller.enabled = true;

        health.RestoreFullHealth();
        
        weaponManager.ApplyPendingKit();

        deathScreen.SetActive(false);

        playerMovement.enabled = true;
        playerLook.enabled = true;
        weaponManager.enabled = true;

        respawning = false;
    }
}