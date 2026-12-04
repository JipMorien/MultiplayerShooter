using UnityEngine;

// All numbers of one weapon. The server looks damage, range, pellets and
// fire rate up here itself, so a client can't make its weapon stronger.
// Tip: change these during Play mode; a ScriptableObject keeps the changes.
[CreateAssetMenu(
    fileName = "NewWeaponData",
    menuName = "Weapons/Weapon Data"
)]
public class WeaponData : ScriptableObject
{
    public string weaponName;

    [Header("Damage (players have 100 health)")]
    [Tooltip("Damage per bullet (per pellet for a shotgun) up close.")]
    public float damage = 25f;
    [Tooltip("Head hits deal this much more.")]
    public float headshotMultiplier = 1.5f;
    [Tooltip("Full damage up to this distance (metres)...")]
    public float falloffStart = 20f;
    [Tooltip("...then it drops to this part of the damage at max range.")]
    [Range(0f, 1f)] public float minDamageFactor = 0.6f;
    public float range = 100f;

    [Header("Firing")]
    [Tooltip("Shots per second.")]
    public float fireRate = 3f;
    public bool automatic = false;
    [Tooltip("Bullets per shot: 1 for normal weapons, more for a shotgun.")]
    public int pellets = 1;
    [Tooltip("Cone of the pellets in degrees (shotgun).")]
    public float pelletSpread = 0f;

    [Header("Accuracy (spread cone in degrees)")]
    public float hipSpread = 2f;
    public float adsSpread = 0.3f;

    [Header("Aiming down sights")]
    [Tooltip("Sniper: a scope overlay instead of iron sights.")]
    public bool hasScope = false;
    [Tooltip("Zoom with iron sights (1.25 = 25% closer).")]
    public float adsZoom = 1.2f;
    [Tooltip("Field of view through the scope (degrees).")]
    public float scopeFov = 18f;
    [Tooltip("Seconds to go from hip to fully aimed.")]
    public float adsTime = 0.18f;
    [Tooltip("Walking speed while aiming (1 = normal).")]
    [Range(0.1f, 1f)] public float adsMoveSpeed = 0.65f;
    [Tooltip("Fine-tune where the iron sights end up (metres, camera space).")]
    public Vector3 adsOffset = Vector3.zero;

    [Header("Ammo")]
    public int magazineSize = 12;
    public int reserveAmmo = 48;
    public float reloadTime = 1.5f;

    // Damage of one bullet at this distance (before the headshot bonus).
    public float DamageAt(float distance)
    {
        if (distance <= falloffStart || range <= falloffStart)
            return damage;

        float t = Mathf.InverseLerp(falloffStart, range, distance);
        return damage * Mathf.Lerp(1f, minDamageFactor, t);
    }
}
