using UnityEngine;
using UnityEngine.Rendering;

// Zit op het Soldier model in de Player prefab.
// Geeft elke speler een eigen uniformkleur, laat de benen meelopen,
// laat de soldaat hurken en houdt bij andere spelers het wapen in de handen.
public class SoldierLook : MonoBehaviour
{
    // Goed te onderscheiden kleuren tegen de warme map, een per speler (max 10).
    public static readonly Color[] Palette =
    {
        new Color(0.12f, 0.52f, 0.62f), // teal
        new Color(0.85f, 0.22f, 0.18f), // rood
        new Color(0.22f, 0.34f, 0.85f), // blauw
        new Color(0.95f, 0.76f, 0.15f), // geel
        new Color(0.56f, 0.25f, 0.76f), // paars
        new Color(0.2f, 0.68f, 0.3f),   // groen
        new Color(0.95f, 0.45f, 0.7f),  // roze
        new Color(0.92f, 0.92f, 0.92f), // wit
        new Color(0.16f, 0.16f, 0.18f), // zwart
        new Color(0.96f, 0.5f, 0.1f),   // oranje
    };

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [SerializeField] private Renderer[] uniformRenderers;

    [Header("Rig")]
    [SerializeField] private Transform body;
    [SerializeField] private Transform leftLeg;
    [SerializeField] private Transform rightLeg;
    [SerializeField] private Transform leftKnee;
    [SerializeField] private Transform rightKnee;
    [SerializeField] private Transform gunSocket;

    // Draait hoofd, armen en wapen mee met waar de speler kijkt.
    [SerializeField] private Transform aim;

    [Header("Kijken")]
    [SerializeField] private float maxAimPitch = 70f;
    [SerializeField] private float aimSmoothing = 15f;

    [Header("Lopen")]
    [SerializeField] private float stepSpeed = 2.2f;
    [SerializeField] private float legSwing = 35f;

    [Header("Hurken")]
    [SerializeField] private float crouchDrop = 0.4f;
    [SerializeField] private float crouchHipAngle = 70f;
    [SerializeField] private float crouchKneeAngle = 110f;
    [SerializeField] private float crouchSpeed = 10f;

    [Header("Wapen")]
    [SerializeField] private float gunScale = 1f;

    private MaterialPropertyBlock block;
    private Vector3 lastPosition;
    private float phase;
    private float swingWeight;
    private bool crouching;
    private float crouchAmount;
    private float targetPitch;
    private float currentPitch;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        lastPosition = transform.position;
    }

    public void SetColor(int index)
    {
        Color color = Palette[Mathf.Abs(index) % Palette.Length];

        foreach (Renderer r in uniformRenderers)
        {
            if (r == null)
                continue;

            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            r.SetPropertyBlock(block);
        }
    }

    public void SetCrouching(bool value)
    {
        crouching = value;
    }

    // Positief = omlaag kijken, zelfde als PlayerLook.
    public void SetAimPitch(float pitch)
    {
        targetPitch = Mathf.Clamp(pitch, -maxAimPitch, maxAimPitch);
    }

    // Knipperen tijdens spawnbescherming. Alleen de renderers die aan stonden,
    // zodat bijv. de tracer niet per ongeluk aan gaat.
    private readonly System.Collections.Generic.List<Renderer> flickerRenderers =
        new System.Collections.Generic.List<Renderer>();

    private bool flickering;

    public void SetFlicker(bool value)
    {
        if (value == flickering)
            return;

        flickering = value;

        if (value)
        {
            flickerRenderers.Clear();

            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r.enabled)
                    flickerRenderers.Add(r);
            }
        }
        else
        {
            foreach (Renderer r in flickerRenderers)
            {
                if (r != null)
                    r.enabled = true;
            }

            flickerRenderers.Clear();
        }
    }

    private void UpdateFlicker()
    {
        if (!flickering)
            return;

        // 8 keer per seconde aan/uit.
        bool visible = Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;

        foreach (Renderer r in flickerRenderers)
        {
            if (r != null)
                r.enabled = visible;
        }
    }

    // Je eigen lichaam zie je niet (de camera zit in je hoofd),
    // maar je schaduw wel.
    public void SetFirstPerson()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
    }

    // Bij andere spelers: het first-person wapen (dat zweeft voor de camera)
    // in de handen van de soldaat zetten.
    public void AttachWeapon(Transform weaponHolder, GameObject model)
    {
        if (gunSocket == null || weaponHolder == null)
            return;

        weaponHolder.SetParent(gunSocket, false);
        weaponHolder.localPosition = Vector3.zero;
        weaponHolder.localRotation = Quaternion.identity;
        weaponHolder.localScale = Vector3.one * gunScale;

        if (model == null)
            return;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();

        if (renderers.Length == 0)
            return;

        // In first-person staat het wapen schuin naar het midden van het scherm.
        // Draai het zo dat de loop (midden -> Muzzle) recht vooruit wijst.
        Transform muzzle = model.transform.Find("Muzzle");

        if (muzzle != null)
        {
            Vector3 barrel = muzzle.position - GetBounds(renderers).center;

            if (barrel.sqrMagnitude > 0.0001f)
            {
                weaponHolder.rotation =
                    Quaternion.FromToRotation(barrel, gunSocket.forward) *
                    weaponHolder.rotation;
            }
        }

        // Elk wapen heeft een eigen offset voor first-person;
        // schuif het zo dat het midden van het wapen in de handen ligt.
        weaponHolder.position += gunSocket.position - GetBounds(renderers).center;
    }

    private static Bounds GetBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;

        foreach (Renderer r in renderers)
        {
            bounds.Encapsulate(r.bounds);
        }

        return bounds;
    }

    private void LateUpdate()
    {
        UpdateFlicker();

        float dt = Time.deltaTime;

        if (dt <= 0f)
            return;

        // Snelheid uit de verplaatsing, werkt ook voor spelers die via het netwerk bewegen.
        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        lastPosition = transform.position;

        float speed = delta.magnitude / dt;

        // Na een teleport (respawn) niet ineens wild gaan lopen.
        if (speed > 20f)
        {
            speed = 0f;
        }

        swingWeight = Mathf.Lerp(swingWeight, speed > 0.5f ? 1f : 0f, dt * 8f);
        phase += dt * speed * stepSpeed;

        crouchAmount = Mathf.MoveTowards(crouchAmount, crouching ? 1f : 0f, dt * crouchSpeed);

        // Hurkend kleinere passen.
        float swing = Mathf.Sin(phase) * legSwing * swingWeight * (1f - crouchAmount * 0.6f);
        float hip = -crouchHipAngle * crouchAmount;
        float knee = crouchKneeAngle * crouchAmount;

        // Een beetje knie buigen bij het naar achteren zwaaien van het been.
        float leftKneeBend = Mathf.Max(0f, -swing) * 0.8f;
        float rightKneeBend = Mathf.Max(0f, swing) * 0.8f;

        if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(hip + swing, 0f, 0f);
        if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(hip - swing, 0f, 0f);
        if (leftKnee != null) leftKnee.localRotation = Quaternion.Euler(knee + leftKneeBend, 0f, 0f);
        if (rightKnee != null) rightKnee.localRotation = Quaternion.Euler(knee + rightKneeBend, 0f, 0f);

        if (body != null)
        {
            body.localPosition = Vector3.down * crouchDrop * crouchAmount;
        }

        // De hoek komt een paar keer per seconde binnen; soepel ernaartoe draaien.
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, dt * aimSmoothing);

        if (aim != null)
        {
            aim.localRotation = Quaternion.Euler(currentPitch, 0f, 0f);
        }
    }
}
