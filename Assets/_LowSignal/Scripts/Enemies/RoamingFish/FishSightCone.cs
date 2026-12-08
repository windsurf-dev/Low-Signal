using UnityEngine;

/// <summary>
/// Shows where a roaming fish can see: a faint cone of light from its eyes, as wide as its field of view and as long as
/// its sight (longer while the robot's LIGHT is on), so the player can tell when they're in view without waiting to
/// be noticed. It is calm blue-grey while the fish is unaware, warms to amber as it grows suspicious or investigates,
/// and turns red while it hunts. RoamingFish adds it (except to lurking anglers, which must stay hidden); the cone is a
/// separate object that starts between the fish's eyes (RoamingFish.Eyes) and follows them, drawn with the
/// "Low Signal/Sight Cone" shader.
/// </summary>
[RequireComponent(typeof(RoamingFish))]
public class FishSightCone : MonoBehaviour
{
    private const int Segments = 40;
    private const string ShaderName = "Low Signal/Sight Cone";
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private static Mesh sharedMesh;
    private static Material sharedMaterial;

    [SerializeField] private Color calm = new Color(0.28f, 0.5f, 0.6f);
    [SerializeField] private Color suspicious = new Color(1f, 0.6f, 0.15f);
    [SerializeField] private Color hunting = new Color(1f, 0.16f, 0.12f);
    [Tooltip("Overall brightness of the cone.")]
    [SerializeField, Min(0f)] private float brightness = 0.35f;
    [Tooltip("Share of that brightness left while the robot is in a dark space (the freighter's engine room), so the cones don't light it up.")]
    [SerializeField, Range(0f, 1f)] private float inDarkSpace = 0.15f;

    private RoamingFish fish;
    private Transform cone;
    private MeshRenderer coneRenderer;
    private MaterialPropertyBlock block;
    private Color shown;

    /// <summary>The colour the cone shows now (before brightness); for checks and tests.</summary>
    public Color Shown => shown;
    /// <summary>The cone's object, or null if it couldn't be made.</summary>
    public Transform Cone => cone;

    private void Start()
    {
        fish = GetComponent<RoamingFish>();
        if (sharedMaterial == null)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogWarning("FishSightCone: the " + ShaderName + " shader is missing, so fish show no cone of vision.", this);
                enabled = false;
                return;
            }
            sharedMaterial = new Material(shader) { name = "Sight cone" };
        }
        if (sharedMesh == null) sharedMesh = BuildMesh();
        cone = new GameObject(name + " sight cone").transform;
        cone.gameObject.AddComponent<MeshFilter>().sharedMesh = sharedMesh;
        coneRenderer = cone.gameObject.AddComponent<MeshRenderer>();
        coneRenderer.sharedMaterial = sharedMaterial;
        coneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        coneRenderer.receiveShadows = false;
        coneRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        coneRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        block = new MaterialPropertyBlock();
        shown = calm;
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (cone == null) return;
        // The mesh is a cone one metre long whose open end is tan(45 degrees) = 1 m across from its axis; stretch it to
        // the fish's sight, and squeeze or widen it to its field of view.
        float length = fish.CurrentSightRange;
        float halfAngle = Mathf.Clamp(fish.FieldOfView * 0.5f, 5f, 80f);
        float width = length * Mathf.Tan(halfAngle * Mathf.Deg2Rad);
        // From between its eyes, pointing the way it swims (without its lean into turns, which would tip the cone).
        Quaternion facing = Quaternion.LookRotation(transform.forward, Vector3.up);
        cone.SetPositionAndRotation(fish.Eyes, facing);
        cone.localScale = new Vector3(width, width, length);

        Color target = fish.IsHunting ? hunting
            : fish.IsSuspicious ? suspicious
            : Color.Lerp(calm, suspicious, Mathf.Clamp01(fish.Awareness / Mathf.Max(0.01f, fish.SuspicionLevel)));
        shown = Color.Lerp(shown, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
        block.SetColor(ColorId, shown * (brightness * Mathf.Lerp(1f, inDarkSpace, BlackoutZone.Darkness)));
        coneRenderer.SetPropertyBlock(block);
    }

    private void OnEnable()
    {
        if (cone != null) cone.gameObject.SetActive(true);
    }

    private void OnDisable()
    {
        if (cone != null) cone.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (cone != null) Destroy(cone.gameObject);
    }

    /// <summary>An open cone, apex at the origin, along +Z to z = 1 where it is 1 m in radius; uv.y runs 0 to 1 along it.</summary>
    private static Mesh BuildMesh()
    {
        const int rings = 6;
        var vertices = new Vector3[(rings + 1) * (Segments + 1)];
        var normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length];
        // Outward normal of a 45-degree cone: across and back toward the apex in equal measure.
        for (int r = 0; r <= rings; r++)
        {
            float z = r / (float)rings;
            for (int s = 0; s <= Segments; s++)
            {
                float a = s / (float)Segments * Mathf.PI * 2f;
                int i = r * (Segments + 1) + s;
                vertices[i] = new Vector3(Mathf.Cos(a) * z, Mathf.Sin(a) * z, z);
                normals[i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), -1f).normalized;
                uv[i] = new Vector2(s / (float)Segments, z);
            }
        }
        var triangles = new int[rings * Segments * 6];
        int t = 0;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < Segments; s++)
            {
                int a = r * (Segments + 1) + s, b = a + Segments + 1;
                triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1;
                triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1;
            }
        }
        var mesh = new Mesh { name = "Sight cone", vertices = vertices, normals = normals, uv = uv, triangles = triangles };
        // Scaled per fish, so give it generous bounds rather than recomputing them.
        mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(2f, 2f, 1f));
        return mesh;
    }
}
