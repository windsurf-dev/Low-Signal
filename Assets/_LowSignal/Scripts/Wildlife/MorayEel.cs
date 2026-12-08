using UnityEngine;

/// <summary>
/// A moray eel living in a length of rusted pipe lying by the wreck. Its head pokes out of the open end, mouth slowly
/// opening and closing as morays breathe, and it watches the robot go by; if the robot comes close it slides back
/// inside, then edges out again a while after it has gone. The pipe drops onto whatever is under where it was placed
/// and is solid (a capsule collider), the eel is not. Builds its own models when the level loads (WildlifeKit), tinting
/// copies of `paint` (any URP Lit material). Harmless.
/// </summary>
public class MorayEel : MonoBehaviour
{
    [SerializeField] private Material paint;
    [Tooltip("Metres: how near the robot comes before it ducks inside.")]
    [SerializeField] private float shyRadius = 4.5f;
    [Tooltip("Metres: it turns to watch the robot within this far.")]
    [SerializeField] private float watchRadius = 12f;
    [Tooltip("Seconds it stays inside after the robot has gone.")]
    [SerializeField] private float hideSeconds = 3f;

    private const float PipeRadius = 0.5f, PipeLength = 3f, Reach = 1.1f;

    private static Mesh pipeMesh, headMesh, jawMesh, bodyMesh;

    private Transform neck, head, jaw, body;
    private Quaternion jawRest;
    private float outward, hidden, breath;
    private Vector3 mouth;

    /// <summary>How far out it is: 0 inside, 1 all the way out.</summary>
    public float Out => outward;

    private void Awake()
    {
        if (WildlifeKit.Ground(transform.position + Vector3.up * 1f, 40f, out RaycastHit ground))
            transform.position = ground.point + Vector3.up * (PipeRadius - 0.08f);
        if (pipeMesh == null) BuildMeshes();

        var rust = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.36f, 0.17f, 0.08f), 0.2f), WildlifeKit.Paint(paint, new Color(0.05f, 0.04f, 0.035f), 0.1f),
            WildlifeKit.Paint(paint, new Color(0.24f, 0.28f, 0.2f), 0.15f),
        };
        WildlifeKit.Part(transform, "Pipe", pipeMesh, rust, Vector3.zero, Quaternion.identity, true);
        var collider = gameObject.AddComponent<CapsuleCollider>();
        collider.direction = 2;
        collider.radius = PipeRadius;
        collider.height = PipeLength;
        collider.center = new Vector3(0f, 0f, -PipeLength * 0.5f);

        var skin = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.3f, 0.36f, 0.12f), 0.55f), WildlifeKit.Paint(paint, new Color(0.62f, 0.6f, 0.3f), 0.5f),
            WildlifeKit.Paint(paint, new Color(0.85f, 0.82f, 0.4f), 0.9f), WildlifeKit.Paint(paint, new Color(0.35f, 0.1f, 0.1f), 0.4f),
        };
        // The pipe's open end is at the origin, the pipe running back along -Z; the eel's neck slides along its axis.
        mouth = new Vector3(0f, -0.12f, 0f);
        neck = new GameObject("Eel").transform;
        neck.SetParent(transform, false);
        body = WildlifeKit.Part(neck, "Body", bodyMesh, skin, Vector3.zero, Quaternion.identity);
        head = WildlifeKit.Part(neck, "Head", headMesh, skin, Vector3.zero, Quaternion.identity);
        jaw = WildlifeKit.Part(head, "Jaw", jawMesh, skin, new Vector3(0f, -0.04f, -0.08f), Quaternion.identity);
        jawRest = jaw.localRotation;
        outward = 1f;
    }

    private static void BuildMeshes()
    {
        // Parts: 0 rust, 1 dark inside, 2 weed. Open at the front (origin), capped by silt at the back.
        var pipe = new WildlifeKit.Kit(3);
        var line = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -PipeLength) };
        pipe.Use(0).Tube(line, new[] { PipeRadius, PipeRadius }, 18, false, true);
        pipe.Use(1).Tube(line, new[] { PipeRadius * 0.88f, PipeRadius * 0.88f }, 18, false, true, true);
        pipe.Use(0).Torus(Vector3.zero, Vector3.forward, PipeRadius * 0.94f, PipeRadius * 0.07f, 18, 6);
        pipe.Torus(new Vector3(0f, 0f, -1.9f), Vector3.forward, PipeRadius * 1.02f, 0.05f, 18, 6);
        // Weed and crust grown along its top.
        pipe.Use(2);
        for (int k = 0; k < 9; k++)
        {
            float z = -0.25f - k * 0.3f, a = (k % 3 - 1) * 0.5f;
            Vector3 root = new Vector3(Mathf.Sin(a) * PipeRadius, Mathf.Cos(a) * PipeRadius, z);
            pipe.Tube(root, root + new Vector3(Mathf.Sin(k * 1.3f) * 0.08f, 0.22f + (k % 2) * 0.12f, 0.04f), 0.025f, 0.004f, 5);
        }
        pipeMesh = pipe.Build("Rusted pipe");

        // Parts: 0 skin, 1 paler throat, 2 eyes, 3 mouth. Facing +Z, the snout at about z = 0.3.
        var h = new WildlifeKit.Kit(4);
        h.Use(0).Ellipsoid(new Vector3(0f, 0.01f, 0.05f), new Vector3(0.11f, 0.12f, 0.26f), 7, 14, null, p =>
        {
            if (p.y < -0.02f) p.y *= 0.6f;
            if (p.z > 0f) p.x *= 1f - p.z * 1.3f;
            return p;
        });
        h.Use(2);
        foreach (float side in new[] { -1f, 1f }) h.Ellipsoid(new Vector3(side * 0.07f, 0.07f, 0.17f), Vector3.one * 0.025f, 4, 8);
        h.Use(3).Ellipsoid(new Vector3(0f, -0.04f, 0.1f), new Vector3(0.07f, 0.015f, 0.18f), 4, 10);
        headMesh = h.Build("Moray eel head");

        var j = new WildlifeKit.Kit(4);
        j.Use(1).Ellipsoid(new Vector3(0f, -0.02f, 0.17f), new Vector3(0.08f, 0.04f, 0.22f), 5, 12, null, p =>
        {
            if (p.z > 0f) p.x *= 1f - p.z * 1.6f;
            return p;
        });
        jawMesh = j.Build("Moray eel jaw");

        // The rest of it, trailing back into the pipe.
        var b = new WildlifeKit.Kit(4);
        var spine = new System.Collections.Generic.List<Vector3>();
        var radii = new System.Collections.Generic.List<float>();
        for (int i = 0; i <= 10; i++)
        {
            float t = i / 10f;
            spine.Add(new Vector3(Mathf.Sin(t * 5f) * 0.05f * t, 0f, -t * 2f));
            radii.Add(Mathf.Lerp(0.12f, 0.07f, t));
        }
        b.Use(0).Tube(spine, radii, 12, false, true);
        // A low fin along its back.
        for (int i = 0; i < 10; i++) b.Tube(spine[i] + Vector3.up * radii[i] * 0.9f, spine[i + 1] + Vector3.up * radii[i + 1] * 0.9f, 0.02f, 0.02f, 4, false, false);
        bodyMesh = b.Build("Moray eel body");
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || neck == null) return;
        Vector3 lookAt = Vector3.zero;
        bool watching = false;
        if (WildlifeRobot.TryGet(out Vector3 robot))
        {
            float distance = (robot - transform.TransformPoint(mouth)).magnitude;
            if (distance < shyRadius) hidden = hideSeconds;
            watching = distance < watchRadius;
            lookAt = robot;
        }
        hidden = Mathf.Max(0f, hidden - dt);
        // Ducks in fast; edges back out slowly.
        outward = Mathf.MoveTowards(outward, hidden > 0f ? 0f : 1f, dt * (hidden > 0f ? 2.5f : 0.25f));

        // Out of the pipe's mouth, nosing about, or turned toward the robot while it's near.
        float ease = outward * outward * (3f - 2f * outward);
        neck.localPosition = mouth + Vector3.forward * (Mathf.Lerp(-0.6f, Reach, ease) - 0.25f);
        float yaw = Mathf.Sin(Time.time * 0.23f) * 22f, pitch = Mathf.Sin(Time.time * 0.31f + 1f) * 6f - 6f;
        if (watching)
        {
            Vector3 local = transform.InverseTransformPoint(lookAt) - neck.localPosition;
            yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -45f, 45f);
            pitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -25f, 20f);
        }
        // Only the part out of the pipe can turn.
        float free = Mathf.Clamp01((ease * (Reach + 0.6f) - 0.6f) / Reach);
        head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(pitch * free, yaw * free, 0f), 1f - Mathf.Exp(-2.5f * dt));
        body.localRotation = Quaternion.Euler(0f, -Mathf.DeltaAngle(0f, head.localEulerAngles.y) * 0.15f, 0f);

        // Morays breathe by working their jaws: open, close, slowly.
        breath += dt * Mathf.PI * 2f / 2.6f;
        jaw.localRotation = jawRest * Quaternion.Euler((0.5f + 0.5f * Mathf.Sin(breath)) * 16f * free, 0f, 0f);
    }
}
