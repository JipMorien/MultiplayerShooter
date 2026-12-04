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

    [Header("Hit feedback")]
    [SerializeField] private Image crosshair;
    [SerializeField] private Color hitColor = new Color(1f, 0.25f, 0.2f);
    [SerializeField] private float hitDuration = 0.12f;
    [SerializeField] private Image damageFlash;
    [SerializeField] private float damageFlashAlpha = 0.35f;
    [SerializeField] private float damageFlashFade = 3f;

    private float hideKillTextTime;
    private float hitEndTime;
    private Color crosshairColor;
    private float lastHealth = -1f;

    private void Start()
    {
        if (killText != null)
        {
            killText.gameObject.SetActive(false);
        }

        if (crosshair != null)
        {
            crosshairColor = crosshair.color;
        }

        SetDamageFlashAlpha(0f);
    }

    // Hitmarker: the crosshair turns red and briefly grows.
    public void ShowHit()
    {
        hitEndTime = Time.time + hitDuration;
    }

    private void UpdateHitFeedback()
    {
        if (crosshair != null)
        {
            bool hit = Time.time < hitEndTime;

            crosshair.color = hit ? hitColor : crosshairColor;

            // No crosshair while aiming down sights (the sights are the crosshair).
            WeaponAim aim = weaponManager != null ? weaponManager.GetComponent<WeaponAim>() : null;

            if (aim != null)
            {
                Color c = crosshair.color;
                c.a *= 1f - aim.AimAmount;
                crosshair.color = c;
            }
            crosshair.rectTransform.localScale =
                Vector3.one * (hit ? 1.5f : 1f);
        }

        // Red flash when you get hit yourself.
        float health = playerHealth.CurrentHealth;

        if (lastHealth >= 0f && health < lastHealth)
        {
            SetDamageFlashAlpha(damageFlashAlpha);
        }

        lastHealth = health;

        if (damageFlash != null)
        {
            SetDamageFlashAlpha(
                Mathf.MoveTowards(
                    damageFlash.color.a,
                    0f,
                    Time.deltaTime * damageFlashAlpha * damageFlashFade
                )
            );
        }
    }

    private void SetDamageFlashAlpha(float alpha)
    {
        if (damageFlash == null)
            return;

        Color c = damageFlash.color;
        c.a = alpha;
        damageFlash.color = c;
    }

    public void ShowKill()
    {
        if (killText == null)
            return;

        killText.gameObject.SetActive(true);
        hideKillTextTime = Time.time + killTextDuration;
    }

    // Called as soon as your own player has spawned.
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

        UpdateHitFeedback();
    }
}
