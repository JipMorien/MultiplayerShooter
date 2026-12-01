using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Zit op de root van de Player prefab.
// Zorgt ervoor dat je alleen je eigen speler bestuurt en dat
// andere spelers alleen gevolgd worden via het netwerk.
public class NetworkPlayer : NetworkBehaviour
{
    private PlayerMovement playerMovement;
    private PlayerLook playerLook;
    private WeaponManager weaponManager;
    private PlayerRespawn playerRespawn;
    private Health health;
    private Camera playerCamera;
    private AudioListener audioListener;
    private CharacterController controller;
    private NetworkTransform networkTransform;

    public PlayerMovement PlayerMovement => playerMovement;
    public PlayerLook PlayerLook => playerLook;
    public WeaponManager WeaponManager => weaponManager;
    public PlayerRespawn PlayerRespawn => playerRespawn;
    public Health Health => health;

    private void Awake()
    {
        playerMovement = GetComponentInChildren<PlayerMovement>();
        playerLook = GetComponentInChildren<PlayerLook>();
        weaponManager = GetComponentInChildren<WeaponManager>();
        playerRespawn = GetComponentInChildren<PlayerRespawn>();
        health = GetComponent<Health>();
        playerCamera = GetComponentInChildren<Camera>();
        audioListener = GetComponentInChildren<AudioListener>();
        controller = GetComponent<CharacterController>();
        networkTransform = GetComponent<NetworkTransform>();
    }

    public override void OnNetworkSpawn()
    {
        health.DeathStateChanged += OnDeathStateChanged;

        if (IsOwner)
        {
            // Eigen speler: naar een spawnpoint en de HUD/menu's koppelen.
            MoveToRandomSpawn(false);

            if (LocalPlayerBinder.Instance != null)
            {
                LocalPlayerBinder.Instance.Bind(this);
            }

            return;
        }

        // Andere spelers: geen input, camera of geluid luisteren.
        // Hun positie komt binnen via de ClientNetworkTransform.
        playerMovement.enabled = false;
        playerLook.enabled = false;
        weaponManager.enabled = false;
        playerRespawn.enabled = false;
        playerCamera.enabled = false;

        if (audioListener != null)
        {
            audioListener.enabled = false;
        }
    }

    public override void OnNetworkDespawn()
    {
        health.DeathStateChanged -= OnDeathStateChanged;
    }

    // Renderers die we bij de death hebben uitgezet, zodat we bij de respawn
    // precies die weer aanzetten (en bijv. de tracer niet per ongeluk).
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    private void OnDeathStateChanged(bool isDead)
    {
        // De eigenaar ziet zijn death screen, dus alleen bij anderen verbergen.
        if (IsOwner)
            return;

        if (isDead)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r.enabled)
                {
                    r.enabled = false;
                    hiddenRenderers.Add(r);
                }
            }
        }
        else
        {
            foreach (Renderer r in hiddenRenderers)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }

            hiddenRenderers.Clear();
        }

        // Geen collider, anders vangt een onzichtbaar lijk de kogels op.
        controller.enabled = !isDead;
    }

    public void MoveToRandomSpawn(bool teleport = true)
    {
        // Spawnpoints zijn objecten in de scene met de tag "Respawn".
        GameObject[] spawnPoints =
            GameObject.FindGameObjectsWithTag("Respawn");

        if (spawnPoints.Length == 0)
        {
            Debug.LogWarning("Geen spawnpoints met tag Respawn gevonden.");
            return;
        }

        Transform spawn =
            spawnPoints[Random.Range(0, spawnPoints.Length)].transform;

        controller.enabled = false;

        // Teleport voorkomt dat andere spelers je over de map zien "schuiven".
        if (teleport && networkTransform != null && IsSpawned)
        {
            networkTransform.Teleport(
                spawn.position,
                spawn.rotation,
                transform.localScale
            );
        }
        else
        {
            transform.SetPositionAndRotation(
                spawn.position,
                spawn.rotation
            );
        }

        controller.enabled = true;
    }
}
