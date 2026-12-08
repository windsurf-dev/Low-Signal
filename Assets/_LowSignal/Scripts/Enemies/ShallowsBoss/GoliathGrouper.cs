using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An old, scarred goliath grouper that hoards gold: a huge, hunched, near-black fish with a jutting underbite full of
/// crooked teeth, a heavy brow scowling down over small eyes that glow a dull red, barnacles crusting its head, ragged
/// fins torn at the edges, claw scars down its flanks and a gold chain still caught through its lip. Builds its model
/// when the level loads (WildlifeKit) and keeps it alive: the tail beats (harder while it swims), the pectorals scull,
/// the gill covers and jaw work as it breathes, and now and then it yawns.
///
/// Two ways to drive it. As the Shallows guardian (under a ShallowsFishBoss), it turns its head to glare at the robot
/// while guarding and gapes and flares its gills if the robot comes close. Anything else that moves it (the cave chase)
/// calls Drive every frame with how enraged it is and how wide to gape, which also lights its eyes.
/// </summary>
public class GoliathGrouper : MonoBehaviour
{
    [SerializeField] private Material paint;
    [Tooltip("Gold for the chain and ring caught on its lip.")]
    [SerializeField] private Material gold;
    [Tooltip("Metres, nose to tail.")]
    [SerializeField, Min(1f)] private float length = 14f;
    [Tooltip("Metres: it turns to glare at the robot within this far, while guarding.")]
    [SerializeField] private float watchRadius = 30f;
    [Tooltip("Metres: it gapes and flares its gills at the robot within this far, while guarding.")]
    [SerializeField] private float warnRadius = 16f;

    // The model, nose (+Z) to tail, about 1 m long; scaled up to its length. A massive, blunt, flat-topped head, a hump
    // rising behind it, a deep body and a short, thick tail stock.
    private static readonly float[] StationZ = { 0.5f, 0.49f, 0.465f, 0.42f, 0.36f, 0.28f, 0.18f, 0.07f, -0.05f, -0.16f, -0.25f, -0.32f, -0.37f };
    private static readonly float[] StationW = { 0f, 0.07f, 0.122f, 0.158f, 0.18f, 0.192f, 0.194f, 0.186f, 0.166f, 0.132f, 0.096f, 0.066f, 0.052f };
    private static readonly float[] StationH = { 0f, 0.062f, 0.118f, 0.168f, 0.207f, 0.236f, 0.25f, 0.244f, 0.22f, 0.18f, 0.13f, 0.09f, 0.072f };

    // Parts of every mesh: 0 back, 1 belly and lips, 2 dark blotches, 3 eyes (glowing), 4 eye rings, 5 mouth, 6 gold,
    // 7 fins, 8 fin rays and spines, 9 scars, 10 teeth, 11 barnacles.
    private const int Back = 0, Belly = 1, Blotch = 2, Eye = 3, EyeRing = 4, Mouth = 5, Gold = 6, FinSkin = 7, Ray = 8, Scar = 9, Tooth = 10, Barnacle = 11, Parts = 12;

    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private static readonly Color EyeGlow = new Color(1f, 0.16f, 0.04f);
    private static Mesh bodyMesh, jawMesh, gillMesh, pectoralRight, pectoralLeft, tailMesh, goldMesh;

    private ShallowsFishBoss boss;
    private Transform model, jaw, gillRight, gillLeft, finRight, finLeft, tail;
    private Renderer bodyRenderer;
    private MaterialPropertyBlock block;
    private Quaternion jawRest, gillRightRest, gillLeftRest, finRightRest, finLeftRest, tailRest;
    private Vector3 lastPosition;
    private float swim, beat, breath, yawn, nextYawn, glare, warn, sweep, rage, gape;
    private float driveRage, driveGape, drivenUntil = -1f, driveThrash;

    public float Length => length;

    /// <summary>The middle of its mouth, in the world.</summary>
    public Vector3 MouthPoint => model != null ? model.TransformPoint(new Vector3(0f, -0.06f, 0.5f)) : transform.position + transform.forward * length * 0.5f;

    /// <summary>
    /// For whatever is moving it, every frame: how enraged it is (0 to 1: its eyes burn, it beats its tail harder) and
    /// how wide to gape (0 to 1), and how hard to thrash its head from side to side (0 to 1).
    /// </summary>
    public void Drive(float enraged, float gapeWide, float thrash = 0f)
    {
        driveRage = Mathf.Clamp01(enraged);
        driveGape = Mathf.Clamp01(gapeWide);
        driveThrash = Mathf.Clamp01(thrash);
        drivenUntil = Time.time + 0.25f;
    }

    private bool Driven => Time.time < drivenUntil;

    private void Awake()
    {
        boss = GetComponentInParent<ShallowsFishBoss>();
        if (bodyMesh == null) BuildMeshes();
        var skin = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.15f, 0.145f, 0.1f), 0.45f), WildlifeKit.Paint(paint, new Color(0.4f, 0.37f, 0.29f), 0.35f),
            WildlifeKit.Paint(paint, new Color(0.05f, 0.048f, 0.035f), 0.35f),
            WildlifeKit.Paint(paint, new Color(0.22f, 0.03f, 0.02f), 0.95f, EyeGlow * 0.5f),
            WildlifeKit.Paint(paint, new Color(0.55f, 0.3f, 0.06f), 0.8f), WildlifeKit.Paint(paint, new Color(0.2f, 0.035f, 0.035f), 0.55f),
            gold != null ? gold : WildlifeKit.Paint(paint, new Color(1f, 0.75f, 0.2f), 0.9f),
            WildlifeKit.Paint(paint, new Color(0.11f, 0.105f, 0.075f), 0.3f), WildlifeKit.Paint(paint, new Color(0.045f, 0.042f, 0.03f), 0.3f),
            WildlifeKit.Paint(paint, new Color(0.58f, 0.5f, 0.46f), 0.25f), WildlifeKit.Paint(paint, new Color(0.82f, 0.77f, 0.58f), 0.7f),
            WildlifeKit.Paint(paint, new Color(0.52f, 0.5f, 0.45f), 0.2f),
        };
        model = new GameObject("Goliath grouper").transform;
        model.SetParent(transform, false);
        model.localScale = Vector3.one * length;
        bodyRenderer = WildlifeKit.Part(model, "Body", bodyMesh, skin, Vector3.zero, Quaternion.identity, true).GetComponent<Renderer>();
        jaw = WildlifeKit.Part(model, "Jaw", jawMesh, skin, new Vector3(0f, -0.06f, 0.35f), Quaternion.identity, true);
        WildlifeKit.Part(jaw, "Gold", goldMesh, skin, Vector3.zero, Quaternion.identity, true);
        gillRight = WildlifeKit.Part(model, "Gill R", gillMesh, skin, new Vector3(0.17f, -0.01f, 0.3f), Quaternion.identity, true);
        // The left cover is the right one mirrored.
        gillLeft = WildlifeKit.Part(model, "Gill L", gillMesh, skin, new Vector3(-0.17f, -0.01f, 0.3f), Quaternion.identity, true);
        gillLeft.localScale = new Vector3(-1f, 1f, 1f);
        finRight = WildlifeKit.Part(model, "Pectoral R", pectoralRight, skin, new Vector3(0.18f, -0.09f, 0.17f), Quaternion.Euler(0f, 38f, -18f), true);
        finLeft = WildlifeKit.Part(model, "Pectoral L", pectoralLeft, skin, new Vector3(-0.18f, -0.09f, 0.17f), Quaternion.Euler(0f, -38f, 18f), true);
        tail = WildlifeKit.Part(model, "Tail", tailMesh, skin, new Vector3(0f, 0f, -0.36f), Quaternion.identity, true);
        jawRest = jaw.localRotation;
        gillRightRest = gillRight.localRotation;
        gillLeftRest = gillLeft.localRotation;
        finRightRest = finRight.localRotation;
        finLeftRest = finLeft.localRotation;
        tailRest = tail.localRotation;
        block = new MaterialPropertyBlock();
        lastPosition = transform.position;
        nextYawn = Random.Range(8f, 16f);
    }

    private static float Station(float[] values, float z)
    {
        for (int i = 1; i < StationZ.Length; i++)
            if (z >= StationZ[i]) return Mathf.Lerp(values[i - 1], values[i], Mathf.InverseLerp(StationZ[i - 1], StationZ[i], z));
        return values[values.Length - 1];
    }

    /// <summary>
    /// A point on the body's surface at a station and an angle round it (0 is its right side, 90 its back), pushed out
    /// or in by a factor. Squarish in section, as a grouper's thick body is, with a flat belly, a broad, flat brow sloping
    /// down to the snout, and a hump of muscle rising behind the head.
    /// </summary>
    private static Vector3 Surface(float z, float degrees, float push = 1f)
    {
        float a = degrees * Mathf.Deg2Rad, w = Station(StationW, z), h = Station(StationH, z);
        float c = Mathf.Cos(a), s = Mathf.Sin(a);
        float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.75f) * w;
        float y = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.75f) * h;
        if (y < 0f) y *= 0.78f;
        else
        {
            if (z > 0.24f) y *= Mathf.Lerp(1f, 0.78f, Mathf.InverseLerp(0.24f, 0.44f, z));
            float hump = Mathf.Exp(-Mathf.Pow((z - 0.17f) / 0.1f, 2f)) * 0.035f;
            y += hump * s * s;
        }
        return new Vector3(x * push, y * push, z);
    }

    private static Vector3 SurfaceNormal(float z, float degrees)
    {
        Vector3 along = Surface(z - 0.004f, degrees) - Surface(z + 0.004f, degrees);
        Vector3 round = Surface(z, degrees + 1f) - Surface(z, degrees - 1f);
        Vector3 n = Vector3.Cross(along, round).normalized;
        return Vector3.Dot(n, Surface(z, degrees) - new Vector3(0f, 0f, z)) < 0f ? -n : n;
    }

    /// <summary>A flat patch lying on the body (a blotch or scar), pushed out a little so it shows, turned on the skin by an angle.</summary>
    private static void Patch(WildlifeKit.Kit kit, float z, float degrees, float across, float along, float turn = 0f)
    {
        Vector3 at = Surface(z, degrees), normal = SurfaceNormal(z, degrees);
        Quaternion lie = Quaternion.AngleAxis(turn, normal) * Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward, normal), normal);
        kit.Ellipsoid(at - normal * 0.002f, new Vector3(across, 0.004f, along), 3, 10, lie);
    }

    /// <summary>
    /// A ragged fin: a thin membrane torn in a few places along its edge, with rays running from its base to its edge
    /// (poking out past the tears like spines), fanned round the way it points from its base. The base is a point (a
    /// pectoral or tail fin) or a line along the body (dorsal and anal fins).
    /// </summary>
    private static void FinFan(WildlifeKit.Kit kit, Vector3 baseFrom, Vector3 baseTo, Vector3 centre, Vector3 radii, Quaternion turn, int rays, int seed, float spread = 1f)
    {
        var random = new System.Random(seed);
        var tears = new List<(float angle, float width, float depth)>();
        for (int i = 0; i < 3; i++) tears.Add(((float)random.NextDouble() * Mathf.PI * 2f, 0.12f + (float)random.NextDouble() * 0.2f, 0.25f + (float)random.NextDouble() * 0.3f));
        kit.Use(FinSkin).Ellipsoid(centre, radii, 5, 24, turn, p =>
        {
            float a = Mathf.Atan2(p.y, p.z), cut = 0f;
            foreach (var (angle, width, depth) in tears)
            {
                float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, angle * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                cut = Mathf.Max(cut, depth * Mathf.Exp(-d * d / (width * width)));
            }
            return new Vector3(p.x, p.y * (1f - cut), p.z * (1f - cut));
        });
        kit.Use(Ray);
        Vector3 local = Quaternion.Inverse(turn) * (centre - (baseFrom + baseTo) * 0.5f);
        float pointing = Mathf.Atan2(local.y / radii.y, local.z / radii.z);
        Vector3 side = turn * Vector3.right * (radii.x * 0.9f);
        for (int i = 0; i < rays; i++)
        {
            float t = rays == 1 ? 0.5f : i / (float)(rays - 1);
            float a = pointing + Mathf.Lerp(-0.5f, 0.5f, t) * Mathf.PI * spread;
            Vector3 tip = centre + turn * (new Vector3(0f, Mathf.Sin(a) * radii.y, Mathf.Cos(a) * radii.z) * 1.02f);
            // Along a base line, each ray starts level with where it ends, so they run side by side rather than cross.
            float along = Mathf.Approximately(baseFrom.z, baseTo.z) ? 0.5f : Mathf.InverseLerp(baseFrom.z, baseTo.z, tip.z);
            Vector3 root = Vector3.Lerp(baseFrom, baseTo, along);
            foreach (float face in new[] { 1f, -1f })
                kit.Tube(root + side * face, tip + side * face, radii.y * 0.05f, radii.y * 0.008f, 4, false, true);
        }
    }

    private static void FinFan(WildlifeKit.Kit kit, Vector3 root, Vector3 centre, Vector3 radii, Quaternion turn, int rays, int seed, float spread = 1f) =>
        FinFan(kit, root, root, centre, radii, turn, rays, seed, spread);

    /// <summary>A crooked conical tooth from a root toward a tip.</summary>
    private static void Fang(WildlifeKit.Kit kit, Vector3 root, Vector3 tip, float radius) =>
        kit.Use(Tooth).Tube(new List<Vector3> { root, Vector3.Lerp(root, tip, 0.55f) + (tip - root).magnitude * 0.08f * Vector3.forward, tip },
            new List<float> { radius, radius * 0.6f, radius * 0.08f }, 6, true, true);

    private static void BuildMeshes()
    {
        var random = new System.Random(41);
        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);

        var body = new WildlifeKit.Kit(Parts);
        var rings = new List<Vector3[]>();
        for (int i = 0; i < 50; i++)
        {
            float z = Mathf.Lerp(0.5f, -0.37f, Mathf.Pow(i / 49f, 1.15f));
            var ring = new Vector3[40];
            for (int j = 0; j < ring.Length; j++) ring[j] = Surface(z, j * 360f / ring.Length);
            rings.Add(ring);
        }
        // Near black above, a dirty grey below, the line between them wavering.
        body.Use(Back).Loft(rings, false, true, false, centre => centre.y < -0.06f + Mathf.Sin(centre.z * 38f) * 0.018f ? Belly : Back);

        // Irregular dark bars down its flanks and over its back, a dark stripe back from each eye.
        body.Use(Blotch);
        foreach (float band in new[] { 0.29f, 0.17f, 0.05f, -0.07f, -0.18f, -0.28f })
            for (int k = 0; k < 9; k++)
            {
                float d = Mathf.Lerp(-25f, 205f, (k + Next(0.1f, 0.9f)) / 9f);
                float size = Mathf.Lerp(0.034f, 0.02f, Mathf.Abs(Mathf.Sin(d * Mathf.Deg2Rad) - 0.5f));
                Patch(body, band + Next(-0.03f, 0.03f), d, size * Next(0.8f, 1.3f), size * Next(1.1f, 1.7f), Next(-20f, 20f));
            }
        foreach (float side in new[] { 0f, 180f })
            for (int k = 0; k < 4; k++) Patch(body, 0.36f - k * 0.035f, side + (side > 0f ? -1f : 1f) * (30f - k * 5f), 0.012f, 0.022f);

        // Old wounds: three long claw scars raked down the right flank, a bite-shaped one on the left, a gash over the
        // head, and pale nicks all over.
        body.Use(Scar);
        for (int k = 0; k < 3; k++) Patch(body, 0.08f - k * 0.025f, 20f + k * 6f, 0.0045f, 0.075f, -35f);
        for (int k = 0; k < 5; k++)
        {
            float a = Mathf.Lerp(130f, 190f, k / 4f);
            Patch(body, -0.02f + Mathf.Sin(k / 4f * Mathf.PI) * 0.03f, a, 0.004f, 0.016f, 80f);
        }
        Patch(body, 0.33f, 100f, 0.004f, 0.06f, 50f);
        for (int k = 0; k < 26; k++) Patch(body, Next(-0.3f, 0.4f), Next(-30f, 210f), 0.003f, Next(0.008f, 0.02f), Next(-90f, 90f));

        // Barnacles crusting the top of the head and the brow.
        body.Use(Barnacle);
        for (int k = 0; k < 34; k++)
        {
            float z = Next(0.26f, 0.45f), d = Next(55f, 125f);
            Vector3 at = Surface(z, d), n = SurfaceNormal(z, d);
            float r = Next(0.004f, 0.009f);
            body.Tube(at - n * 0.002f, at + n * r * 1.2f, r, r * 0.45f, 7, false, true);
        }

        // Fins: a tall, spiny front dorsal (the spines well clear of its torn membrane), the ragged soft dorsal behind
        // it, the anal fin, and pelvic fins under the chest.
        float Top(float z) => Surface(z, 90f).y;
        body.Use(FinSkin).Ellipsoid(new Vector3(0f, Top(0.1f) + 0.006f, 0.1f), new Vector3(0.006f, 0.036f, 0.15f), 4, 14);
        body.Use(Ray);
        for (int k = 0; k < 11; k++)
        {
            float z = Mathf.Lerp(0.22f, -0.02f, k / 10f);
            float rise = 0.05f + 0.035f * Mathf.Sin(Mathf.Clamp01(k / 4f) * Mathf.PI * 0.5f) + Next(-0.008f, 0.008f);
            Vector3 root = new Vector3(0f, Top(z) - 0.005f, z);
            body.Tube(root, root + new Vector3(Next(-0.006f, 0.006f), rise, -0.022f), 0.0045f, 0.0005f, 5, false, true);
        }
        FinFan(body, new Vector3(0f, Top(-0.03f) - 0.01f, -0.03f), new Vector3(0f, Top(-0.29f) - 0.01f, -0.29f), new Vector3(0f, Top(-0.16f) + 0.02f, -0.16f), new Vector3(0.007f, 0.09f, 0.15f), Quaternion.identity, 12, 1);
        FinFan(body, new Vector3(0f, -0.15f, -0.13f), new Vector3(0f, -0.1f, -0.28f), new Vector3(0f, -0.16f, -0.21f), new Vector3(0.007f, 0.07f, 0.09f), Quaternion.Euler(-10f, 0f, 0f), 8, 2);
        foreach (float side in new[] { -1f, 1f })
            FinFan(body, new Vector3(side * 0.05f, -0.17f, 0.16f), new Vector3(side * 0.06f, -0.21f, 0.11f), new Vector3(0.006f, 0.045f, 0.06f), Quaternion.Euler(25f, 0f, side * 30f), 5, side > 0f ? 3 : 4);

        foreach (float side in new[] { -1f, 1f })
        {
            // Small, deep-set eyes, red and glowing faintly, sunk under a heavy bony ridge that slants down toward the
            // snout in a permanent scowl; and the nostrils.
            Vector3 eye = Surface(0.385f, side > 0f ? 36f : 144f);
            Vector3 outward = new Vector3(side, 0.2f, 0.15f).normalized;
            body.Use(EyeRing).Ellipsoid(eye - outward * 0.01f, Vector3.one * 0.024f, 6, 12);
            body.Use(Eye).Ellipsoid(eye - outward * 0.002f, Vector3.one * 0.017f, 6, 12);
            body.Use(Back).Ellipsoid(eye + new Vector3(-side * 0.004f, 0.02f, 0.006f), new Vector3(0.034f, 0.014f, 0.05f), 5, 12,
                Quaternion.Euler(-16f, -side * 18f, -side * 22f));
            body.Use(Blotch).Ellipsoid(eye + new Vector3(side * 0.002f, -0.022f, -0.004f), new Vector3(0.02f, 0.008f, 0.03f), 4, 10, Quaternion.Euler(0f, 0f, side * 10f));
            body.Use(Mouth).Ellipsoid(Surface(0.475f, side > 0f ? 55f : 125f), Vector3.one * 0.006f, 3, 6);
        }
        // The thick upper lip round the front of the mouth, turned down at the corners, the crooked teeth hanging from
        // it, and the mouth's dark red inside, seen when the jaw drops.
        var lip = new List<Vector3>();
        var lipRadius = new List<float>();
        for (int i = 0; i <= 18; i++)
        {
            float a = Mathf.Lerp(-82f, 82f, i / 18f) * Mathf.Deg2Rad;
            lip.Add(new Vector3(Mathf.Sin(a) * 0.118f, -0.05f - Mathf.Pow(Mathf.Abs(Mathf.Sin(a)), 3f) * 0.025f, 0.365f + Mathf.Cos(a) * 0.14f));
            lipRadius.Add(Mathf.Lerp(0.013f, 0.021f, Mathf.Cos(a)));
        }
        body.Use(Belly).Tube(lip, lipRadius, 8, true, true);
        for (int i = 1; i < 18; i++)
        {
            if (i == 9) continue;
            Vector3 root = lip[i] + new Vector3(-lip[i].x * 0.08f, -0.008f, -0.012f);
            float size = Next(0.014f, 0.026f) * (i % 4 == 0 ? 0.5f : 1f);
            Fang(body, root, root + new Vector3(Next(-0.004f, 0.004f), -size, Next(-0.002f, 0.006f)), 0.0045f);
        }
        body.Use(Mouth).Ellipsoid(new Vector3(0f, -0.058f, 0.4f), new Vector3(0.1f, 0.05f, 0.095f), 6, 14);
        bodyMesh = body.Build("Goliath grouper body");

        // The lower jaw: huge, heavy and jutting well past the upper in an underbite, its pivot at the corners of the
        // mouth, a thick lip along its edge, a row of crooked teeth and two long, splayed fangs at the front that stick
        // up past the upper lip even with the mouth shut.
        var jawKit = new WildlifeKit.Kit(Parts);
        jawKit.Use(Belly).Ellipsoid(new Vector3(0f, -0.016f, 0.11f), new Vector3(0.122f, 0.048f, 0.14f), 6, 18, null, p =>
        {
            if (p.y > 0f) p.y *= 0.35f;
            if (p.z > 0f) p.x *= 1f - p.z * 1.8f;
            return p;
        });
        var lower = new List<Vector3>();
        var lowerRadius = new List<float>();
        for (int i = 0; i <= 18; i++)
        {
            float a = Mathf.Lerp(-82f, 82f, i / 18f) * Mathf.Deg2Rad;
            lower.Add(new Vector3(Mathf.Sin(a) * 0.112f, 0.006f, 0.07f + Mathf.Cos(a) * 0.175f));
            lowerRadius.Add(Mathf.Lerp(0.012f, 0.02f, Mathf.Cos(a)));
        }
        jawKit.Tube(lower, lowerRadius, 8, true, true);
        for (int i = 2; i < 17; i++)
        {
            Vector3 root = lower[i] + new Vector3(-lower[i].x * 0.06f, 0.012f, -0.006f);
            bool fang = i == 7 || i == 11;
            float size = fang ? 0.07f : Next(0.016f, 0.03f);
            Vector3 lean = new Vector3(Mathf.Sign(lower[i].x) * (fang ? 0.012f : Next(-0.003f, 0.005f)), size, fang ? 0.014f : Next(0f, 0.008f));
            Fang(jawKit, root, root + lean, fang ? 0.009f : 0.005f);
        }
        jawKit.Use(Mouth).Ellipsoid(new Vector3(0f, 0.014f, 0.1f), new Vector3(0.095f, 0.012f, 0.12f), 5, 14);
        jawKit.Use(Scar);
        jawKit.Ellipsoid(new Vector3(0.07f, -0.04f, 0.16f), new Vector3(0.004f, 0.004f, 0.04f), 3, 8, Quaternion.Euler(0f, 30f, 0f));
        jawMesh = jawKit.Build("Goliath grouper jaw");

        // Its hoard on it: a heavy gold ring through the lip, a chain looped from it, and a coin caught on the chain.
        var g = new WildlifeKit.Kit(Parts);
        g.Use(Gold).Torus(new Vector3(0.07f, -0.03f, 0.2f), new Vector3(1f, 0f, 0.35f), 0.028f, 0.0065f, 16, 6);
        var link = new List<Vector3>();
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;
            link.Add(new Vector3(Mathf.Lerp(0.07f, -0.08f, t), -0.055f - Mathf.Sin(t * Mathf.PI) * 0.11f, Mathf.Lerp(0.19f, 0.14f, t)));
        }
        for (int i = 0; i < link.Count - 1; i++)
        {
            Vector3 along = link[i + 1] - link[i];
            Vector3 axis = i % 2 == 0 ? Vector3.Cross(along, Vector3.forward) : Vector3.forward;
            g.Torus((link[i] + link[i + 1]) * 0.5f, axis, 0.0085f, 0.0027f, 10, 4);
        }
        g.Tube(link[6] + new Vector3(0f, -0.012f, 0f), link[6] + new Vector3(0f, -0.016f, 0.004f), 0.019f, 0.019f, 14, true, true);
        goldMesh = g.Build("Goliath grouper gold");

        // A gill cover: a broad plate over the side of the head, hinged at its front edge, with a dark rim and three
        // sharp spines at its back edge.
        var gill = new WildlifeKit.Kit(Parts);
        gill.Use(Back).Ellipsoid(new Vector3(0.004f, 0f, -0.055f), new Vector3(0.015f, 0.14f, 0.08f), 5, 16);
        gill.Use(Blotch).Ellipsoid(new Vector3(0.009f, -0.01f, -0.12f), new Vector3(0.01f, 0.11f, 0.016f), 4, 10);
        gill.Use(Scar).Ellipsoid(new Vector3(0.018f, 0.03f, -0.05f), new Vector3(0.003f, 0.004f, 0.035f), 3, 8, Quaternion.Euler(30f, 0f, 0f));
        gill.Use(Ray);
        for (int k = 0; k < 3; k++)
        {
            Vector3 root = new Vector3(0.008f, 0.03f - k * 0.03f, -0.125f);
            gill.Tube(root, root + new Vector3(0.006f, -0.004f, -0.035f + k * 0.006f), 0.006f, 0.0006f, 5, false, true);
        }
        gillMesh = gill.Build("Goliath grouper gill cover");

        // Big, rounded, ragged pectoral fins, fanned with rays.
        Mesh Pectoral(float side)
        {
            var kit = new WildlifeKit.Kit(Parts);
            Quaternion turn = Quaternion.Euler(0f, side * 90f, 0f) * Quaternion.Euler(0f, 0f, 90f);
            FinFan(kit, Vector3.zero, new Vector3(side * 0.105f, 0f, 0f), new Vector3(0.007f, 0.09f, 0.115f), turn, 9, side > 0f ? 5 : 6, 0.9f);
            return kit.Build("Goliath grouper pectoral " + (side > 0f ? "R" : "L"));
        }
        pectoralRight = Pectoral(1f);
        pectoralLeft = Pectoral(-1f);

        // The thick tail stock and its broad tail fan, a chunk bitten out of it.
        var tailKit = new WildlifeKit.Kit(Parts);
        tailKit.Use(Back).Tube(new List<Vector3> { new Vector3(0f, 0f, 0.03f), new Vector3(0f, 0f, -0.03f), new Vector3(0f, 0f, -0.065f) },
            new List<float> { 0.065f, 0.054f, 0.032f }, 16, false, true);
        tailKit.Use(Blotch).Ellipsoid(new Vector3(0f, 0f, -0.02f), new Vector3(0.056f, 0.044f, 0.03f), 4, 10);
        FinFan(tailKit, new Vector3(0f, 0f, -0.04f), new Vector3(0f, 0f, -0.16f), new Vector3(0.008f, 0.17f, 0.125f), Quaternion.identity, 13, 7, 0.95f);
        tailMesh = tailKit.Build("Goliath grouper tail");
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || model == null) return;
        // How hard it's swimming, from how fast it's being moved.
        float moving = (transform.position - lastPosition).magnitude / dt;
        lastPosition = transform.position;
        swim = Mathf.MoveTowards(swim, Mathf.Clamp01(moving / 3f), dt * 2f);

        float wantGlare = 0f, wantWarn = 0f, wantYaw = 0f, wantRage = 0f, wantGape = 0f, thrash = 0f;
        if (Driven)
        {
            wantRage = driveRage;
            wantGape = driveGape;
            thrash = driveThrash;
        }
        else
        {
            bool guarding = boss == null || boss.State == ShallowsFishBoss.Phase.Guarding;
            if (guarding && WildlifeRobot.TryGet(out Vector3 robot))
            {
                Vector3 local = transform.InverseTransformPoint(robot);
                float distance = local.magnitude;
                if (distance < watchRadius)
                {
                    wantGlare = 1f;
                    wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -35f, 35f);
                }
                wantWarn = Mathf.Clamp01((warnRadius - distance) / (warnRadius * 0.4f));
            }
            wantRage = wantWarn * 0.6f + wantGlare * 0.15f;
        }
        glare = Mathf.MoveTowards(glare, wantGlare, dt * 0.6f);
        warn = Mathf.MoveTowards(warn, wantWarn, dt * 1.5f);
        rage = Mathf.MoveTowards(rage, wantRage, dt * 2.5f);
        gape = Mathf.MoveTowards(gape, wantGape, dt * (wantGape > gape ? 4f : 2f));
        // Idle, it sweeps its head slowly from side to side; it turns to glare when the robot is about, and thrashes
        // when told to.
        sweep += dt * 0.25f;
        float yaw = Mathf.Lerp(Mathf.Sin(sweep) * 12f, wantYaw, glare) + Mathf.Sin(Time.time * 9f) * 14f * thrash;

        // Tail and body: a slow idle beat, much stronger and quicker while swimming hard or enraged, the body countering it.
        beat += dt * Mathf.PI * 2f * (Mathf.Lerp(0.35f, 1.1f, swim) + rage * 0.5f);
        float tailSwing = Mathf.Sin(beat) * Mathf.Lerp(7f, 26f, Mathf.Max(swim, rage * 0.7f));
        tail.localRotation = tailRest * Quaternion.Euler(0f, tailSwing, 0f);
        model.localRotation = Quaternion.Euler(0f, yaw * (1f - swim * 0.7f) - tailSwing * 0.14f, Mathf.Sin(beat * 0.5f) * 2f * swim);
        // Puffing itself up a touch in warning or rage.
        model.localScale = Vector3.one * (length * (1f + Mathf.Max(warn, rage) * 0.04f));

        // Pectorals sculling to hold it in place, folded back while it swims.
        float scull = Mathf.Sin(Time.time * 2.2f) * Mathf.Lerp(22f, 6f, swim);
        float fold = swim * 40f;
        finRight.localRotation = finRightRest * Quaternion.Euler(scull * 0.5f, fold, scull);
        finLeft.localRotation = finLeftRest * Quaternion.Euler(scull * 0.5f, -fold, scull);

        // Breathing: the jaw and gill covers working together; a slow yawn now and then; a wide gape in warning or attack.
        breath += dt * Mathf.PI * 2f / Mathf.Lerp(3.2f, 1.2f, rage);
        float breathe = 0.5f + 0.5f * Mathf.Sin(breath);
        nextYawn -= dt;
        if (nextYawn <= 0f && yawn <= 0f && !Driven) { yawn = 2.4f; nextYawn = Random.Range(12f, 22f); }
        float yawnOpen = 0f;
        if (yawn > 0f)
        {
            yawn -= dt;
            yawnOpen = Mathf.Sin(Mathf.Clamp01(1f - yawn / 2.4f) * Mathf.PI);
        }
        float open = Mathf.Max(Mathf.Max(warn * (0.75f + 0.25f * Mathf.Sin(Time.time * 3f)), yawnOpen), gape);
        jaw.localRotation = jawRest * Quaternion.Euler(breathe * 5f + open * 34f, 0f, 0f);
        float flare = breathe * 9f + Mathf.Max(Mathf.Max(warn, yawnOpen * 0.6f), Mathf.Max(gape, rage * 0.5f)) * 28f;
        // Their back edges swing out: the right cover turns one way, the mirrored left the other.
        gillRight.localRotation = gillRightRest * Quaternion.Euler(0f, -flare, 0f);
        gillLeft.localRotation = gillLeftRest * Quaternion.Euler(0f, flare, 0f);

        // The eyes smoulder, and burn when it's enraged.
        if (bodyRenderer != null)
        {
            float flicker = 0.9f + 0.1f * Mathf.Sin(Time.time * 13f) * Mathf.Sin(Time.time * 7.3f);
            block.SetColor(EmissionId, EyeGlow * ((0.35f + rage * 3.2f) * flicker));
            bodyRenderer.SetPropertyBlock(block, Eye);
        }
    }
}
