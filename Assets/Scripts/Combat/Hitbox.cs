using UnityEngine;

public enum HitZone
{
    Body,
    Head
}

// One body part that bullets can hit. Built by PlayerHitboxes.
public class Hitbox : MonoBehaviour
{
    public HitZone Zone { get; private set; }
    public Health Owner { get; private set; }

    public void Init(HitZone zone, Health owner)
    {
        Zone = zone;
        Owner = owner;
    }
}
