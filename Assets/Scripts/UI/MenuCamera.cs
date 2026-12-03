using UnityEngine;

// Slow flight around the arena behind the main menu (and on a server without a player).
// Measures the arena at startup from everything under "Level", so it keeps working
// when the map changes. The arena is framed on the right, next to the menu panel.
// Added to SceneCamera automatically by ConnectionMenu.
public class MenuCamera : MonoBehaviour
{
    [SerializeField] private float degreesPerSecond = 2.5f;
    [SerializeField] private float startAngle = 215f;

    // Relative to the size of the arena.
    [SerializeField] private float distance = 0.95f;
    [SerializeField] private float height = 0.42f;

    // How far the view looks past the centre, so the arena sits on the right of the screen.
    [SerializeField] private float sideShift = 0.3f;

    private Vector3 center;
    private float radius = 25f;

    private void Start()
    {
        MeasureArena();
        UpdatePose();
    }

    private void LateUpdate()
    {
        UpdatePose();
    }

    private void MeasureArena()
    {
        GameObject level = GameObject.Find("Level");

        if (level == null)
            return;

        Renderer[] renderers = level.GetComponentsInChildren<Renderer>();

        if (renderers.Length == 0)
            return;

        Bounds bounds = renderers[0].bounds;

        foreach (Renderer r in renderers)
            bounds.Encapsulate(r.bounds);

        center = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

        // Guard against something far away (or tiny) under Level.
        radius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), 12f, 45f);
    }

    private void UpdatePose()
    {
        float angle = (startAngle + Time.unscaledTime * degreesPerSecond) * Mathf.Deg2Rad;
        Vector3 direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

        // A gentle rise and fall, so the flight doesn't feel mechanical.
        float bob = Mathf.Sin(Time.unscaledTime * 0.25f) * radius * 0.03f;

        Vector3 position = center + direction * (radius * distance) + Vector3.up * (radius * height + bob);

        // Look a bit to the left of the centre: the arena ends up right of the menu panel.
        Vector3 right = Vector3.Cross(Vector3.up, -direction).normalized;
        Vector3 target = center + Vector3.up * 2f - right * (radius * sideShift);

        transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
    }
}
