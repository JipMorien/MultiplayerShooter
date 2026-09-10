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

    private void Update()
    {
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