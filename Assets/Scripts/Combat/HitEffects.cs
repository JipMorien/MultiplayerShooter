using UnityEngine;
using UnityEngine.Rendering;

// What you see when a player gets hit: the soldier flinches and flashes,
// and small blocks fly off at the impact (blocky, like the soldiers).
// Headshots: a bigger burst, a white flash and the head snaps back.
//
// The shooter plays this straight away for their own shots (client-side);
// everyone else gets it from the host through NetworkWeapon.
// Purely visual, nothing here affects the game.
public class HitEffects : MonoBehaviour
{
    private const int PoolSize = 96;

    private static readonly Color BodyColor = new Color(0.55f, 0.03f, 0.03f);
    private static readonly Color HeadColor = new Color(0.85f, 0.08f, 0.05f);
    private static readonly Color SparkColor = new Color(1f, 0.85f, 0.5f);
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private struct Chunk
    {
        public Transform Transform;
        public MeshRenderer Renderer;
        public Vector3 Velocity;
        public Vector3 Spin;
        public float Size;
        public float Life;
        public float Age;
    }

    private static HitEffects instance;
    private static Material material;

    private readonly Chunk[] chunks = new Chunk[PoolSize];
    private MaterialPropertyBlock block;
    private int next;

    // A hit on target (point and the direction the bullet travelled).
    public static void Play(Health target, Vector3 point, Vector3 direction, bool head)
    {
        if (target == null)
            return;

        // Your own body: you don't see it, and blocks in front of your camera are annoying.
        NetworkPlayer player = target.GetComponent<NetworkPlayer>();

        if (player != null && player.IsOwner)
            return;

        SoldierLook soldier = target.GetComponentInChildren<SoldierLook>();

        if (soldier != null)
        {
            soldier.Flinch(direction, head);

            if (material == null)
                material = soldier.UniformMaterial;
        }

        Burst(point, direction, head);
    }

    public static void Burst(Vector3 point, Vector3 direction, bool head)
    {
        if (material == null)
            return;

        if (instance == null)
        {
            GameObject go = new GameObject("HitEffects");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<HitEffects>();
        }

        instance.Spawn(point, direction.normalized, head);
    }

    private void Awake()
    {
        block = new MaterialPropertyBlock();

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Destroy(cube);

        for (int i = 0; i < PoolSize; i++)
        {
            GameObject go = new GameObject("Chunk");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);

            chunks[i] = new Chunk { Transform = go.transform, Renderer = r };
        }
    }

    private void Spawn(Vector3 point, Vector3 direction, bool head)
    {
        int count = head ? 16 : 8;

        for (int i = 0; i < count; i++)
        {
            ref Chunk c = ref chunks[next];
            next = (next + 1) % PoolSize;

            // Mostly back towards the shooter, some out through the other side.
            Vector3 along = Random.value < 0.7f ? -direction : direction;
            Vector3 velocity = (along + Random.insideUnitSphere * 0.9f).normalized *
                               Random.Range(1.5f, head ? 4.5f : 3.2f);
            velocity.y += Random.Range(0.5f, 1.8f);

            bool spark = head && i < 4;

            c.Velocity = velocity;
            c.Spin = Random.insideUnitSphere * 720f;
            c.Size = Random.Range(0.025f, head ? 0.055f : 0.045f);
            c.Life = Random.Range(0.3f, 0.55f);
            c.Age = 0f;

            c.Transform.position = point;
            c.Transform.rotation = Random.rotation;
            c.Transform.localScale = Vector3.one * c.Size;

            c.Renderer.sharedMaterial = material;
            block.SetColor(BaseColorId, spark ? SparkColor : head ? HeadColor : BodyColor);
            c.Renderer.SetPropertyBlock(block);
            c.Transform.gameObject.SetActive(true);
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        for (int i = 0; i < PoolSize; i++)
        {
            ref Chunk c = ref chunks[i];

            if (!c.Transform.gameObject.activeSelf)
                continue;

            c.Age += dt;

            if (c.Age >= c.Life)
            {
                c.Transform.gameObject.SetActive(false);
                continue;
            }

            c.Velocity += Physics.gravity * dt;
            c.Velocity *= 1f - 2f * dt;
            c.Transform.position += c.Velocity * dt;
            c.Transform.Rotate(c.Spin * dt, Space.Self);

            // Shrink away in the last part of its life.
            float t = c.Age / c.Life;
            c.Transform.localScale = Vector3.one * c.Size * (t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f);
        }
    }
}
