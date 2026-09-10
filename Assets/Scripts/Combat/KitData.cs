using UnityEngine;

[CreateAssetMenu(
    fileName = "NewKitData",
    menuName = "Weapons/Kit Data"
)]
public class KitData : ScriptableObject
{
    public string kitName;

    [Header("Main Weapon")]
    public WeaponData mainWeapon;
    public GameObject mainWeaponModel;

    [Header("Secondary Weapon")]
    public WeaponData secondaryWeapon;
    public GameObject secondaryWeaponModel;
}