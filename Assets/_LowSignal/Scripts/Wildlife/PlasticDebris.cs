using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A patch of plastic litter on the seabed around where it was placed: crushed bottles, cups, bottle caps, six-pack
/// rings, a food tray and a flattened bag or two that stir in the current. Each piece settles onto whatever is under
/// it, tipped to the slope. Builds its own models when the level loads (WildlifeKit), tinting copies of `paint` (any
/// URP Lit material) and `clear` (a see-through one, for bottles and bags). Scenery only: no colliders.
/// </summary>
public class PlasticDebris : MonoBehaviour
{
    [SerializeField] private Material paint;
    [SerializeField] private Material clear;
    [SerializeField, Range(1, 30)] private int count = 8;
    [Tooltip("Metres: the litter lies within this far of where it was placed.")]
    [SerializeField] private float radius = 7f;
    [Tooltip("Size of each piece (1 is life size).")]
    [SerializeField] private float size = 4f;
    [SerializeField] private int seed = 1;

    private enum Kind { Bottle, Cup, Cap, SixPack, Tray, Bag }

    private static Dictionary<Kind, Mesh> meshes;
    private readonly List<(Transform piece, Quaternion rest, float phase)> bags = new List<(Transform, Quaternion, float)>();

    private static readonly Color[] Bright =
    {
        new Color(0.85f, 0.12f, 0.1f), new Color(0.1f, 0.35f, 0.85f), new Color(0.95f, 0.78f, 0.12f), new Color(0.92f, 0.92f, 0.88f),
        new Color(0.15f, 0.62f, 0.3f), new Color(0.95f, 0.45f, 0.1f),
    };

    private void Awake()
    {
        if (meshes == null) BuildMeshes();
        var random = new System.Random(seed);
        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
        var kinds = new[] { Kind.Bottle, Kind.Cap, Kind.Cup, Kind.SixPack, Kind.Bag, Kind.Bottle, Kind.Cap, Kind.Tray, Kind.Cup, Kind.Cap, Kind.Bag, Kind.SixPack };
        for (int i = 0; i < count; i++)
        {
            Kind kind = kinds[(i + seed) % kinds.Length];
            float angle = Next(0f, Mathf.PI * 2f), distance = radius * Mathf.Sqrt(Next(0.05f, 1f));
            Vector3 at = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
            if (!WildlifeKit.Ground(at + Vector3.up * 3f, 45f, out RaycastHit ground)) continue;
            Vector3 up = Vector3.Slerp(Vector3.up, ground.normal, 0.8f);
            Quaternion lie = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, Next(0f, 360f), 0f);

            Color colour = Bright[random.Next(Bright.Length)];
            Material[] materials = kind switch
            {
                Kind.Bottle => new[] { WildlifeKit.Paint(clear, new Color(0.7f, 0.9f, 0.85f, 0.45f), 0.9f), WildlifeKit.Paint(paint, colour, 0.7f), WildlifeKit.Paint(paint, new Color(0.9f, 0.9f, 0.85f), 0.5f) },
                Kind.Bag => new[] { WildlifeKit.Paint(clear, new Color(0.93f, 0.95f, 0.97f, 0.38f), 0.85f) },
                Kind.SixPack => new[] { WildlifeKit.Paint(clear, new Color(0.88f, 0.92f, 0.9f, 0.6f), 0.85f) },
                Kind.Tray => new[] { WildlifeKit.Paint(paint, new Color(0.93f, 0.92f, 0.88f), 0.3f) },
                _ => new[] { WildlifeKit.Paint(paint, colour, 0.7f), WildlifeKit.Paint(paint, colour * 0.7f, 0.5f) },
            };
            var piece = WildlifeKit.Part(transform, kind + " " + (i + 1), meshes[kind], materials, Vector3.zero, Quaternion.identity, kind == Kind.Tray || kind == Kind.Cup);
            piece.SetPositionAndRotation(ground.point + up * 0.01f, lie);
            piece.localScale = Vector3.one * size * Next(0.85f, 1.15f);
            if (kind == Kind.Bag) bags.Add((piece, piece.rotation, Next(0f, 10f)));
        }
    }

    private void Update()
    {
        // The bags lift and settle a little in the current.
        float t = Time.time;
        foreach (var (piece, rest, phase) in bags)
            piece.rotation = rest * Quaternion.Euler(Mathf.Sin(t * 0.7f + phase) * 6f, 0f, Mathf.Sin(t * 0.53f + phase * 1.3f) * 8f);
    }

    private static void BuildMeshes()
    {
        meshes = new Dictionary<Kind, Mesh>();

        // A drinks bottle lying on its side, a little crushed: clear body, coloured cap, a white label band.
        var bottle = new WildlifeKit.Kit(3);
        var line = new List<Vector3>();
        var radii = new List<float>();
        float[] zs = { -0.12f, -0.11f, 0.02f, 0.06f, 0.1f, 0.115f, 0.13f };
        float[] rs = { 0.028f, 0.034f, 0.034f, 0.026f, 0.014f, 0.012f, 0.012f };
        for (int i = 0; i < zs.Length; i++) { line.Add(new Vector3(0f, 0.03f, zs[i])); radii.Add(rs[i]); }
        bottle.Use(0).Tube(line, radii, 12, true, false);
        bottle.Use(1).Tube(new Vector3(0f, 0.03f, 0.125f), new Vector3(0f, 0.03f, 0.145f), 0.0135f, 0.0135f, 12);
        bottle.Use(2).Tube(new Vector3(0f, 0.03f, -0.06f), new Vector3(0f, 0.03f, -0.01f), 0.0355f, 0.0355f, 12, false, false);
        meshes[Kind.Bottle] = Squash(bottle.Build("Litter bottle"), 0.75f);

        // A cup on its side, open at the wide end, with a rim.
        var cup = new WildlifeKit.Kit(2);
        cup.Use(0).Tube(new Vector3(0f, 0.035f, -0.05f), new Vector3(0f, 0.035f, 0.05f), 0.025f, 0.037f, 14, true, false);
        cup.Use(0).Tube(new List<Vector3> { new Vector3(0f, 0.035f, -0.05f), new Vector3(0f, 0.035f, 0.05f) }, new List<float> { 0.023f, 0.035f }, 14, false, false, true);
        cup.Use(1).Torus(new Vector3(0f, 0.035f, 0.05f), Vector3.forward, 0.037f, 0.003f, 14, 4);
        meshes[Kind.Cup] = cup.Build("Litter cup");

        // A ribbed bottle cap, upside down.
        var cap = new WildlifeKit.Kit(2);
        var rings = new List<Vector3[]>();
        foreach (float y in new[] { 0f, 0.012f })
        {
            var ring = new Vector3[20];
            for (int j = 0; j < ring.Length; j++)
            {
                float a = j * Mathf.PI * 2f / ring.Length, r = 0.016f * (j % 2 == 0 ? 1.06f : 0.96f);
                ring[j] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            rings.Add(ring);
        }
        cap.Use(0).Loft(rings, true, false);
        cap.Use(1).Torus(new Vector3(0f, 0.012f, 0f), Vector3.up, 0.015f, 0.002f, 16, 4);
        meshes[Kind.Cap] = cap.Build("Litter cap");

        // A six-pack ring, flat on the sand.
        var six = new WildlifeKit.Kit(1);
        for (int x = 0; x < 3; x++)
            for (int z = 0; z < 2; z++)
                six.Torus(new Vector3((x - 1) * 0.07f, 0.004f, (z - 0.5f) * 0.07f), Vector3.up, 0.033f, 0.004f, 16, 4);
        meshes[Kind.SixPack] = six.Build("Litter six-pack ring");

        // A foam food tray, a little bent.
        var tray = new WildlifeKit.Kit(1);
        var outer = new List<Vector3[]>();
        foreach (var (inset, y) in new[] { (1f, 0.03f), (0.85f, 0.005f) })
        {
            var ring = new Vector3[16];
            for (int j = 0; j < ring.Length; j++)
            {
                float a = j * Mathf.PI * 2f / ring.Length;
                float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                // A rounded rectangle.
                float sx = Mathf.Sign(cx) * Mathf.Pow(Mathf.Abs(cx), 0.4f), sz = Mathf.Sign(cz) * Mathf.Pow(Mathf.Abs(cz), 0.4f);
                ring[j] = new Vector3(sx * 0.11f * inset, y + sx * 0.008f, sz * 0.08f * inset);
            }
            outer.Add(ring);
        }
        tray.Loft(outer, false, true);
        tray.Loft(outer, false, true, true);
        meshes[Kind.Tray] = tray.Build("Litter tray");

        // A plastic bag, flattened and crumpled on the seabed, one handle lifting.
        var bag = new WildlifeKit.Kit(1);
        var random = new System.Random(5);
        bag.Ellipsoid(new Vector3(0f, 0.02f, 0f), new Vector3(0.2f, 0.02f, 0.26f), 6, 16, null, p =>
            new Vector3(p.x * (1f + (float)(random.NextDouble() - 0.5) * 0.25f), p.y + (float)(random.NextDouble() - 0.3) * 0.02f, p.z));
        bag.Tube(new List<Vector3> { new Vector3(-0.06f, 0.03f, 0.24f), new Vector3(-0.03f, 0.09f, 0.33f), new Vector3(0.03f, 0.09f, 0.33f), new Vector3(0.06f, 0.03f, 0.24f) },
            new List<float> { 0.01f, 0.008f, 0.008f, 0.01f }, 5, false, false);
        meshes[Kind.Bag] = bag.Build("Litter bag");
    }

    /// <summary>The same mesh, flattened (crushed) toward the ground.</summary>
    private static Mesh Squash(Mesh mesh, float by)
    {
        var vertices = mesh.vertices;
        for (int i = 0; i < vertices.Length; i++) vertices[i].y *= by;
        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
