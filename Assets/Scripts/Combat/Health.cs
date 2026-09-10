using UnityEngine;

public class Health : MonoBehaviour
{
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private bool destroyOnDeath = true;

    private float currentHealth;

    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public bool IsDead { get; private set; }

    private void Awake()
    {
        currentHealth = maxHealth;
    }

    public void TakeDamage(float damage)
    {
        if (IsDead)
            return;

        currentHealth -= damage;
        currentHealth = Mathf.Max(currentHealth, 0f);

        Debug.Log(
            gameObject.name +
            " took " +
            damage +
            " damage. Health: " +
            currentHealth
        );

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    public void RestoreFullHealth()
    {
        currentHealth = maxHealth;
        IsDead = false;
    }

    private void Die()
    {
        IsDead = true;

        Debug.Log(gameObject.name + " died.");

        if (destroyOnDeath)
        {
            Destroy(gameObject);
        }
    }
}