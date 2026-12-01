using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HUDController : MonoBehaviour
{
    [SerializeField] private Health playerHealth;
    [SerializeField] private WeaponManager weaponManager;

    [SerializeField] private TMP_Text healthText;
    [SerializeField] private TMP_Text ammoText;
    [SerializeField] private Image healthBarFill;

    [Header("Kill feedback")]
    [SerializeField] private TMP_Text killText;
    [SerializeField] private float killTextDuration = 1.5f;

    private float hideKillTextTime;

    private void Start()
    {
        if (killText != null)
        {
            killText.gameObject.SetActive(false);
        }
    }

    public void ShowKill()
    {
        if (killText == null)
            return;

        killText.gameObject.SetActive(true);
        hideKillTextTime = Time.time + killTextDuration;
    }

    // Wordt aangeroepen zodra de eigen speler gespawnd is.
    public void Bind(Health health, WeaponManager weapons)
    {
        playerHealth = health;
        weaponManager = weapons;
    }

    private void Update()
    {
        if (killText != null &&
            killText.gameObject.activeSelf &&
            Time.time >= hideKillTextTime)
        {
            killText.gameObject.SetActive(false);
        }

        if (playerHealth == null || weaponManager == null)
            return;

        healthText.text =
            Mathf.CeilToInt(playerHealth.CurrentHealth).ToString();

        ammoText.text =
            weaponManager.CurrentAmmo +
            " / " +
            weaponManager.ReserveAmmo;

        healthBarFill.fillAmount =
            playerHealth.CurrentHealth /
            playerHealth.MaxHealth;
    }
}
