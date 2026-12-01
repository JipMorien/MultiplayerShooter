using Unity.Netcode;
using UnityEngine;

public class Health : NetworkBehaviour
{
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private bool destroyOnDeath = true;

    // Alleen de host mag health aanpassen, clients lezen het mee.
    private readonly NetworkVariable<float> currentHealth =
        new NetworkVariable<float>(100f);

    public float CurrentHealth => currentHealth.Value;
    public float MaxHealth => maxHealth;
    public bool IsDead => currentHealth.Value <= 0f;

    // Gaat af op elke client als iemand doodgaat (true) of respawnt (false).
    public event System.Action<bool> DeathStateChanged;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            currentHealth.Value = maxHealth;
        }

        currentHealth.OnValueChanged += OnHealthChanged;
    }

    public override void OnNetworkDespawn()
    {
        currentHealth.OnValueChanged -= OnHealthChanged;
    }

    private void OnHealthChanged(float previous, float current)
    {
        bool wasDead = previous <= 0f;
        bool isDead = current <= 0f;

        if (wasDead != isDead)
        {
            DeathStateChanged?.Invoke(isDead);
        }
    }

    // Alleen op de host, via NetworkWeapon.
    public void TakeDamage(float damage)
    {
        if (!IsServer || IsDead)
            return;

        currentHealth.Value =
            Mathf.Max(currentHealth.Value - damage, 0f);

        Debug.Log(
            gameObject.name +
            " took " +
            damage +
            " damage. Health: " +
            currentHealth.Value
        );

        if (IsDead)
        {
            Die();
        }
    }

    public void RestoreFullHealth()
    {
        if (!IsServer)
            return;

        currentHealth.Value = maxHealth;
    }

    // De eigenaar vraagt na de respawn-timer om weer vol leven.
    [Rpc(SendTo.Server)]
    public void RequestRespawnRpc()
    {
        if (IsDead)
        {
            RestoreFullHealth();
        }
    }

    private void Die()
    {
        Debug.Log(gameObject.name + " died.");

        if (destroyOnDeath)
        {
            NetworkObject.Despawn();
        }
    }
}
