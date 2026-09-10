using System;
using UnityEngine;

[Serializable]
public class WeaponSlot
{
    [Header("Weapon")]
    public WeaponData data;
    public GameObject model;

    [NonSerialized] public int currentAmmo;
    [NonSerialized] public int reserveAmmo;

    public void Initialize()
    {
        if (data == null)
            return;

        currentAmmo = data.magazineSize;
        reserveAmmo = data.reserveAmmo;
    }
}