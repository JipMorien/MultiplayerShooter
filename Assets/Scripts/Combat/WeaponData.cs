using UnityEngine;

[CreateAssetMenu(
    fileName = "NewWeaponData",
    menuName = "Weapons/Weapon Data"
)]
public class WeaponData : ScriptableObject
{
    public string weaponName;

    public float damage = 25f;
    public float range = 100f;
    public float fireRate = 3f;

    public int magazineSize = 12;
    public int reserveAmmo = 48;
    public float reloadTime = 1.5f;

    public bool automatic = false;
}