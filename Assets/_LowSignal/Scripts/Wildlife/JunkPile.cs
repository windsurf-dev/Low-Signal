using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Heavy junk dumped on the seabed: a stack of rusted pipes, a heap of old tyres and wheels, or the stripped, rusting
/// chassis of a car. It settles onto whatever is under where it was placed, tipped a little to the slope, and is solid
/// (a mesh collider). Builds its own model when the level loads (WildlifeKit), tinting copies of `paint` (any URP Lit
/// material); `seed` varies the arrangement.
/// </summary>
public class JunkPile : MonoBehaviour
{
    public enum Kind { PipeStack, TyreHeap, CarChassis }

    [SerializeField] private Material paint;
    [SerializeField] private Kind kind = Kind.PipeStack;
    [SerializeField] private int seed = 1;
    [Tooltip("Size of the whole pile (1 is life size).")]
    [SerializeField] private float size = 1f;
    [Tooltip("Metres it sinks into the sand.")]
    [SerializeField] private float sink = 0.15f;

    // Parts of every mesh: 0 rust, 1 dark rust, 2 bare metal, 3 rubber, 4 weed, 5 dark inside.
    private const int Rust = 0, DarkRust = 1, Metal = 2, Rubber = 3, Weed = 4, Inside = 5, Parts = 6;
    private const float TyreRadius = 0.34f, TyreTube = 0.12f;

    private void Awake()
    {
        var random = new System.Random(seed);
        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);

        if (WildlifeKit.Ground(transform.position + Vector3.up * 3f, 45f, out RaycastHit ground))
        {
            Vector3 up = Vector3.Slerp(Vector3.up, ground.normal, 0.6f);
            transform.SetPositionAndRotation(ground.point - up * sink, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
        }

        var kit = new WildlifeKit.Kit(Parts);
        switch (kind)
        {
            case Kind.PipeStack: PipeStack(kit, Next); break;
            case Kind.TyreHeap: TyreHeap(kit, Next); break;
            default: Chassis(kit, Next); break;
        }
        Mesh mesh = kit.Build(name + " junk");
        var colours = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.45f, 0.21f, 0.09f), 0.2f), WildlifeKit.Paint(paint, new Color(0.2f, 0.1f, 0.06f), 0.15f),
            WildlifeKit.Paint(paint, new Color(0.42f, 0.42f, 0.4f), 0.45f), WildlifeKit.Paint(paint, new Color(0.05f, 0.05f, 0.05f), 0.25f),
            WildlifeKit.Paint(paint, new Color(0.2f, 0.32f, 0.12f), 0.2f), WildlifeKit.Paint(paint, new Color(0.04f, 0.03f, 0.025f), 0.1f),
        };
        var part = WildlifeKit.Part(transform, "Model", mesh, colours, Vector3.zero, Quaternion.identity, true);
        part.localScale = Vector3.one * size;
        var solid = part.gameObject.AddComponent<MeshCollider>();
        solid.sharedMesh = mesh;
    }

    // ---------- Pipes ----------

    /// <summary>Big rusted pipes stacked three, two, one, each a different length, rolled and nudged a little.</summary>
    private static void PipeStack(WildlifeKit.Kit kit, System.Func<float, float, float> next)
    {
        const float r = 0.45f;
        var rows = new (float x, float y)[]
        {
            (-0.92f, r), (0f, r), (0.92f, r), (-0.46f, r + 0.797f), (0.46f, r + 0.797f), (0f, r + 1.594f),
        };
        int skip = next(0f, 1f) < 0.4f ? 5 : -1;
        for (int i = 0; i < rows.Length; i++)
        {
            if (i == skip) continue;
            float length = next(4.5f, 6.5f), shift = next(-0.8f, 0.8f), yaw = next(-4f, 4f);
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 centre = new Vector3(rows[i].x, rows[i].y, shift);
            Pipe(kit, centre - turn * Vector3.forward * (length * 0.5f), centre + turn * Vector3.forward * (length * 0.5f), r, next);
        }
    }

    private static void Pipe(WildlifeKit.Kit kit, Vector3 from, Vector3 to, float radius, System.Func<float, float, float> next)
    {
        var line = new[] { from, to };
        kit.Use(Rust).Tube(line, new[] { radius, radius }, 20, false, false);
        kit.Use(Inside).Tube(line, new[] { radius * 0.88f, radius * 0.88f }, 20, false, false, true);
        Vector3 along = (to - from).normalized;
        kit.Use(DarkRust);
        foreach (Vector3 end in line) kit.Torus(end, along, radius * 0.94f, radius * 0.07f, 20, 6);
        // A flange partway along, rust streaks, and weed on top.
        kit.Torus(Vector3.Lerp(from, to, next(0.3f, 0.7f)), along, radius * 1.02f, 0.05f, 20, 6);
        Quaternion lie = Quaternion.LookRotation(along, Vector3.up);
        for (int k = 0; k < 5; k++)
        {
            Vector3 at = Vector3.Lerp(from, to, next(0.1f, 0.9f));
            float a = next(-60f, 60f) * Mathf.Deg2Rad;
            Vector3 normal = lie * new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
            kit.Use(k < 3 ? DarkRust : Weed).Ellipsoid(at + normal * radius, new Vector3(next(0.12f, 0.25f), 0.02f, next(0.3f, 0.7f)), 3, 10, Quaternion.LookRotation(along, normal));
        }
    }

    // ---------- Tyres and wheels ----------

    /// <summary>A heap of old tyres lying flat and stacked askew, with a wheel or two leaning against it.</summary>
    private static void TyreHeap(WildlifeKit.Kit kit, System.Func<float, float, float> next)
    {
        int stacked = Mathf.RoundToInt(next(3f, 5.4f));
        float y = TyreTube;
        Vector3 drift = Vector3.zero;
        for (int i = 0; i < stacked; i++)
        {
            drift += new Vector3(next(-0.12f, 0.12f), 0f, next(-0.12f, 0.12f));
            Tyre(kit, new Vector3(drift.x, y, drift.z), Quaternion.Euler(next(-6f, 6f), 0f, next(-6f, 6f)));
            y += TyreTube * 1.9f;
        }
        // A couple more lying loose beside the stack, and wheels on their rims leaning on it.
        Tyre(kit, new Vector3(1.0f, TyreTube, next(-0.3f, 0.3f)), Quaternion.Euler(next(-5f, 5f), 0f, next(-5f, 5f)));
        Tyre(kit, new Vector3(1.3f, TyreTube * 2.9f, next(-0.2f, 0.4f)), Quaternion.Euler(0f, 0f, 14f));
        for (int i = 0; i < 2; i++)
        {
            float a = (i == 0 ? 200f : 290f) + next(-20f, 20f);
            Vector3 at = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0f, Mathf.Sin(a * Mathf.Deg2Rad)) * 0.85f;
            // Upright on its tread, axle level, leaning in toward the stack.
            Quaternion stand = Quaternion.LookRotation(-at.normalized, Vector3.up) * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(-14f, 0f, 0f);
            Wheel(kit, at + Vector3.up * (TyreRadius + TyreTube * 0.9f), stand, i == 1);
        }
    }

    /// <summary>A tyre lying with its axis along its local up: a fat ring with tread blocks round it.</summary>
    private static void Tyre(WildlifeKit.Kit kit, Vector3 centre, Quaternion turn)
    {
        kit.Use(Rubber);
        var line = new List<Vector3>();
        var radii = new List<float>();
        for (int i = 0; i <= 28; i++)
        {
            float a = i * Mathf.PI * 2f / 28f;
            line.Add(centre + turn * new Vector3(Mathf.Cos(a) * TyreRadius, 0f, Mathf.Sin(a) * TyreRadius));
            radii.Add(TyreTube);
        }
        kit.Tube(line, radii, 10, false, false);
        for (int i = 0; i < 18; i++)
        {
            float a = i * Mathf.PI * 2f / 18f;
            Vector3 out1 = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            kit.Box(centre + turn * (out1 * (TyreRadius + TyreTube * 0.92f)), new Vector3(0.05f, TyreTube * 1.4f, 0.07f), turn * Quaternion.LookRotation(Vector3.Cross(Vector3.up, out1), Vector3.up));
        }
    }

    /// <summary>A wheel: a tyre on a steel rim with a hub, its axle along its local up. Bare rim (no tyre) if asked.</summary>
    private static void Wheel(WildlifeKit.Kit kit, Vector3 centre, Quaternion turn, bool bare)
    {
        if (!bare) Tyre(kit, centre, turn);
        Vector3 axis = turn * Vector3.up;
        kit.Use(bare ? Rust : Metal).Tube(centre - axis * 0.09f, centre + axis * 0.09f, TyreRadius - 0.02f, TyreRadius - 0.02f, 20, true, true);
        kit.Use(DarkRust).Tube(centre + axis * 0.08f, centre + axis * 0.15f, 0.08f, 0.06f, 10, false, true);
        kit.Use(bare ? DarkRust : Rust).Torus(centre + axis * 0.09f, axis, TyreRadius - 0.03f, 0.025f, 20, 5);
        for (int k = 0; k < 5; k++)
        {
            float a = k * Mathf.PI * 2f / 5f;
            Vector3 at = centre + axis * 0.1f + turn * new Vector3(Mathf.Cos(a) * 0.12f, 0f, Mathf.Sin(a) * 0.12f);
            kit.Use(DarkRust).Tube(at, at + axis * 0.03f, 0.018f, 0.015f, 6, false, true);
        }
    }

    // ---------- Car chassis ----------

    /// <summary>The stripped, rusting chassis of a car: frame rails, cross members, floor pan, engine, axles, and
    /// three of its four wheels (one a bare rim), half sunk in the sand.</summary>
    private static void Chassis(WildlifeKit.Kit kit, System.Func<float, float, float> next)
    {
        const float axle = TyreRadius + TyreTube * 0.7f;
        Quaternion level = Quaternion.identity;
        kit.Use(Rust);
        foreach (float side in new[] { -1f, 1f })
        {
            // Frame rails, kicked up over the axles.
            kit.Box(new Vector3(side * 0.55f, axle + 0.12f, 0f), new Vector3(0.12f, 0.2f, 2.2f), level);
            foreach (float end in new[] { -1f, 1f })
            {
                kit.Box(new Vector3(side * 0.55f, axle + 0.2f, end * 1.5f), new Vector3(0.12f, 0.2f, 0.85f), Quaternion.Euler(end * -12f, 0f, 0f));
            }
        }
        kit.Use(DarkRust);
        foreach (float z in new[] { -1.8f, -0.75f, 0.35f, 1.8f }) kit.Box(new Vector3(0f, axle + 0.14f, z), new Vector3(1.22f, 0.1f, 0.12f), level);
        // A rusted floor pan with a ragged hole, and what's left of the firewall.
        kit.Use(Rust).Box(new Vector3(0f, axle + 0.04f, -0.55f), new Vector3(1.5f, 0.04f, 1.6f), Quaternion.Euler(next(-2f, 2f), 0f, next(-3f, 3f)));
        kit.Use(Inside).Ellipsoid(new Vector3(0.3f, axle + 0.065f, -0.7f), new Vector3(0.25f, 0.01f, 0.32f), 3, 10);
        kit.Use(DarkRust).Box(new Vector3(0f, axle + 0.45f, 0.45f), new Vector3(1.4f, 0.7f, 0.05f), Quaternion.Euler(-12f, 0f, next(-4f, 4f)));
        // The engine block and its head, and a steering column with its wheel.
        kit.Use(Rust).Box(new Vector3(0f, axle + 0.5f, 1.25f), new Vector3(0.55f, 0.48f, 0.7f), level);
        kit.Use(DarkRust).Box(new Vector3(0f, axle + 0.8f, 1.25f), new Vector3(0.45f, 0.14f, 0.62f), level);
        for (int k = 0; k < 4; k++) kit.Tube(new Vector3(0.28f, axle + 0.62f, 1.0f + k * 0.16f), new Vector3(0.45f, axle + 0.5f, 1.0f + k * 0.16f), 0.03f, 0.03f, 6);
        kit.Use(Metal).Tube(new Vector3(0.35f, axle + 0.3f, 0.6f), new Vector3(0.35f, axle + 0.75f, 0.05f), 0.025f, 0.025f, 6);
        kit.Torus(new Vector3(0.35f, axle + 0.77f, 0.03f), new Vector3(0f, 0.8f, -0.6f), 0.17f, 0.018f, 18, 5);
        // Seat springs where the seat was.
        kit.Use(DarkRust);
        for (int k = 0; k < 4; k++) kit.Torus(new Vector3(-0.35f + (k % 2) * 0.2f, axle + 0.1f, -0.6f - (k / 2) * 0.25f), Vector3.up, 0.08f, 0.012f, 10, 4);
        // Axles and three wheels: the back left one is gone, the front left is down to its rim.
        foreach (float z in new[] { -1.4f, 1.4f })
        {
            kit.Use(DarkRust).Tube(new Vector3(-0.8f, axle, z), new Vector3(0.8f, axle, z), 0.05f, 0.05f, 8);
            foreach (float side in new[] { -1f, 1f })
            {
                if (side < 0f && z < 0f) continue;
                Quaternion turn = Quaternion.Euler(0f, 0f, side * -90f) * Quaternion.Euler(0f, next(-6f, 6f), 0f);
                Wheel(kit, new Vector3(side * 0.85f, axle, z), turn, side < 0f);
            }
        }
        // Weed grown over the top of it.
        kit.Use(Weed);
        for (int k = 0; k < 6; k++)
            kit.Ellipsoid(new Vector3(next(-0.6f, 0.6f), axle + 0.25f, next(-1.8f, 1.6f)), new Vector3(next(0.1f, 0.2f), 0.03f, next(0.15f, 0.3f)), 3, 8);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.7f, 0.4f, 0.2f, 0.5f);
        Gizmos.DrawWireCube(transform.position + Vector3.up * size, new Vector3(3f, 2f, 5f) * size);
    }
}
