using UnityEngine;

// Spread and shotgun pellets. The pellets come from a seed that the client
// sends along with the shot, so the client (tracers) and the server (hits)
// calculate exactly the same pellet directions.
public static class Ballistics
{
    // A random direction inside a cone around direction (UnityEngine.Random, client only).
    public static Vector3 ApplySpread(Vector3 direction, float coneDegrees)
    {
        if (coneDegrees <= 0f)
            return direction.normalized;

        Vector2 offset = Random.insideUnitCircle * Mathf.Tan(coneDegrees * Mathf.Deg2Rad);
        return Offset(direction, offset);
    }

    // Direction of pellet index for this shot. Same seed = same pattern everywhere.
    public static Vector3 PelletDirection(Vector3 direction, int seed, int index, int pellets, float coneDegrees)
    {
        if (pellets <= 1 || coneDegrees <= 0f)
            return direction.normalized;

        // Evenly spread over the cone (a sunflower pattern), with a little
        // randomness per shot so it doesn't look like a stamp.
        System.Random random = new System.Random(seed * 397 + index);

        float radius = Mathf.Sqrt((index + 0.5f) / pellets);
        float angle = index * 2.39996f + (float)random.NextDouble() * 0.6f;
        radius *= 0.85f + (float)random.NextDouble() * 0.3f;

        Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) *
                         radius * Mathf.Tan(coneDegrees * Mathf.Deg2Rad);

        return Offset(direction, offset);
    }

    private static Vector3 Offset(Vector3 direction, Vector2 offset)
    {
        direction.Normalize();

        // A fixed basis around the direction (the same on client and server).
        Vector3 right = Vector3.Cross(Vector3.up, direction);

        if (right.sqrMagnitude < 0.0001f)
            right = Vector3.right;

        right.Normalize();
        Vector3 up = Vector3.Cross(direction, right);

        return (direction + right * offset.x + up * offset.y).normalized;
    }

    // Where a bullet (or pellet) stops. Players are only hit on their hitboxes
    // (the body parts of the model); the rest of a player, like the movement
    // capsule around it and the weapon in its hands, lets the bullet through.
    // The shooter's own player is skipped.
    public static bool Trace(Vector3 origin, Vector3 direction, float range, Transform shooter, out RaycastHit result)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            origin, direction, range, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            Collider collider = hit.collider;

            if (shooter != null && collider.transform.IsChildOf(shooter))
                continue;

            Hitbox hitbox = collider.GetComponent<Hitbox>();

            if (hitbox != null)
            {
                // Dead players are invisible: shoot straight through them.
                if (hitbox.Owner != null && hitbox.Owner.IsDead)
                    continue;

                result = hit;
                return true;
            }

            if (collider.GetComponentInParent<NetworkPlayer>() != null)
                continue;

            // Other triggers and Ignore Raycast objects don't stop bullets (as before).
            if (collider.isTrigger || collider.gameObject.layer == 2)
                continue;

            result = hit;
            return true;
        }

        result = default;
        return false;
    }

    public static bool IsHeadshot(RaycastHit hit)
    {
        Hitbox hitbox = hit.collider.GetComponent<Hitbox>();
        return hitbox != null && hitbox.Zone == HitZone.Head;
    }
}
