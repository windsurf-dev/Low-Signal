using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A handful of little hermit crabs living in litter instead of shells: bottle caps and a dented drinks can. They
/// potter about the sand near where they were placed; when the robot comes close each pulls into its shell and keeps
/// still until it has gone. It drops onto the seabed under where it was placed and builds its own models when the level
/// loads (WildlifeKit), tinting copies of `paint` (any URP Lit material). Harmless, with no colliders.
/// </summary>
public class HermitCrabs : MonoBehaviour
{
    [SerializeField] private Material paint;
    [SerializeField, Range(1, 6)] private int count = 4;
    [Tooltip("Metres: they potter about within this far of where they were placed.")]
    [SerializeField] private float homeRadius = 2.2f;
    [SerializeField] private float walkSpeed = 0.18f;
    [Tooltip("Metres: how near the robot comes before they hide.")]
    [SerializeField] private float shyRadius = 3f;
    [Tooltip("Size of each crab (1 is about 25 cm across).")]
    [SerializeField] private float size = 1.4f;

    private sealed class Crab
    {
        public Transform root, shell, body;
        public Vector3 target, bodyOut, bodyIn;
        public float rest, hidden, gait, wait;
        public bool walking;
    }

    private static Mesh capMesh, canMesh, bodyMesh;
    private readonly List<Crab> crabs = new List<Crab>();

    public int Hiding { get; private set; }

    private void Awake()
    {
        if (WildlifeKit.Ground(transform.position + Vector3.up * 0.5f, 40f, out RaycastHit ground))
            transform.position = ground.point;
        if (capMesh == null) BuildMeshes();

        var plastic = new[]
        {
            new Color(0.85f, 0.12f, 0.1f), new Color(0.1f, 0.35f, 0.85f), new Color(0.15f, 0.62f, 0.3f), new Color(0.95f, 0.78f, 0.12f),
        };
        var crabColours = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.85f, 0.38f, 0.22f), 0.4f), WildlifeKit.Paint(paint, new Color(0.95f, 0.75f, 0.6f), 0.3f),
            WildlifeKit.Paint(paint, new Color(0.02f, 0.02f, 0.02f), 0.9f),
        };
        for (int i = 0; i < count; i++)
        {
            var crab = new Crab();
            crab.root = new GameObject("Hermit crab " + (i + 1)).transform;
            crab.root.SetParent(transform, false);
            float a = i * Mathf.PI * 2f / count + 0.4f;
            crab.root.localPosition = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * homeRadius * 0.4f;
            crab.root.localRotation = Quaternion.Euler(0f, i * 97f, 0f);
            crab.root.localScale = Vector3.one * size;
            bool can = i == 1;
            Material[] shellColours = can
                ? new[] { WildlifeKit.Paint(paint, new Color(0.7f, 0.72f, 0.74f), 0.85f), WildlifeKit.Paint(paint, new Color(0.8f, 0.1f, 0.12f), 0.7f), WildlifeKit.Paint(paint, new Color(0.08f, 0.07f, 0.07f), 0.3f) }
                : new[] { WildlifeKit.Paint(paint, plastic[i % plastic.Length], 0.75f), WildlifeKit.Paint(paint, plastic[i % plastic.Length] * 0.75f, 0.6f), WildlifeKit.Paint(paint, new Color(0.08f, 0.07f, 0.07f), 0.3f) };
            crab.shell = WildlifeKit.Part(crab.root, can ? "Drinks can" : "Bottle cap", can ? canMesh : capMesh, shellColours, Vector3.zero, Quaternion.identity, true);
            crab.bodyOut = can ? new Vector3(0f, 0.07f, 0.05f) : new Vector3(0f, 0.06f, 0.07f);
            crab.bodyIn = can ? new Vector3(0f, 0.08f, -0.06f) : new Vector3(0f, 0.08f, -0.01f);
            crab.body = WildlifeKit.Part(crab.root, "Crab", bodyMesh, crabColours, crab.bodyOut, Quaternion.identity);
            crab.rest = Random.Range(0.5f, 4f);
            crab.target = crab.root.position;
            crabs.Add(crab);
        }
    }

    private static void BuildMeshes()
    {
        // Parts: 0 shell colour, 1 its rim or label, 2 dark inside. A ribbed bottle cap worn tipped back, open side down.
        var cap = new WildlifeKit.Kit(3);
        Quaternion tilt = Quaternion.Euler(-24f, 0f, 0f);
        Vector3 c = new Vector3(0f, 0.08f, -0.03f);
        var rings = new List<Vector3[]>();
        foreach (float y in new[] { -0.045f, 0.045f })
        {
            var ring = new Vector3[24];
            for (int j = 0; j < ring.Length; j++)
            {
                float a = j * Mathf.PI * 2f / ring.Length, r = 0.1f * (j % 2 == 0 ? 1.05f : 0.97f);
                ring[j] = c + tilt * new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            rings.Add(ring);
        }
        cap.Use(0).Loft(rings, false, true);
        cap.Use(2).Loft(new List<Vector3[]> { Shrink(rings[0], c, 0.92f), Shrink(rings[1], c, 0.92f) }, false, false, true);
        cap.Use(1).Torus(c + tilt * new Vector3(0f, -0.045f, 0f), tilt * Vector3.up, 0.098f, 0.008f, 20, 5);
        capMesh = cap.Build("Bottle cap shell");

        // A drinks can on its side, dented, its open end forward where the crab comes out.
        var can = new WildlifeKit.Kit(3);
        var line = new List<Vector3>();
        var radii = new List<float>();
        for (int i = 0; i <= 6; i++)
        {
            float z = Mathf.Lerp(-0.3f, 0.02f, i / 6f);
            line.Add(new Vector3(0f, 0.085f, z));
            radii.Add(i == 3 ? 0.075f : i == 0 || i == 6 ? 0.072f : 0.083f);
        }
        can.Use(0).Tube(line, radii, 16, true, false);
        can.Use(2).Tube(line, radii.ConvertAll(r => r * 0.94f), 16, false, false, true);
        can.Use(1).Tube(new Vector3(0f, 0.085f, -0.21f), new Vector3(0f, 0.085f, -0.09f), 0.0845f, 0.0845f, 16, false, false);
        canMesh = can.Build("Drinks can shell");

        // Parts: 0 shell (orange-red), 1 pale legs, 2 eyes. Head and claws forward (+Z), legs out to the sides.
        var body = new WildlifeKit.Kit(3);
        body.Use(0).Ellipsoid(Vector3.zero, new Vector3(0.045f, 0.035f, 0.05f), 5, 10);
        body.Ellipsoid(new Vector3(0.05f, -0.01f, 0.065f), new Vector3(0.035f, 0.026f, 0.055f), 5, 8, Quaternion.Euler(0f, -15f, 0f));
        body.Ellipsoid(new Vector3(-0.04f, -0.01f, 0.06f), new Vector3(0.022f, 0.018f, 0.038f), 4, 8, Quaternion.Euler(0f, 15f, 0f));
        body.Use(1);
        foreach (float side in new[] { -1f, 1f })
        {
            body.Tube(new Vector3(side * 0.012f, 0.02f, 0.035f), new Vector3(side * 0.02f, 0.065f, 0.05f), 0.005f, 0.004f, 5);
            for (int k = 0; k < 3; k++)
            {
                float z = 0.03f - k * 0.025f;
                body.Tube(new List<Vector3> { new Vector3(side * 0.035f, -0.005f, z), new Vector3(side * 0.085f, 0.0f, z + 0.01f), new Vector3(side * 0.11f, -0.055f, z + 0.015f) },
                    new List<float> { 0.009f, 0.007f, 0.003f }, 5, false, true);
            }
        }
        body.Use(2);
        foreach (float side in new[] { -1f, 1f }) body.Ellipsoid(new Vector3(side * 0.02f, 0.068f, 0.05f), Vector3.one * 0.008f, 4, 6);
        bodyMesh = body.Build("Hermit crab");
    }

    private static Vector3[] Shrink(Vector3[] ring, Vector3 centre, float by)
    {
        var made = new Vector3[ring.Length];
        for (int i = 0; i < ring.Length; i++)
        {
            Vector3 off = ring[i] - centre;
            made[i] = centre + new Vector3(off.x * by, off.y, off.z * by);
        }
        return made;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        bool robotSeen = WildlifeRobot.TryGet(out Vector3 robot, out float robotSpeed);
        float reach = shyRadius * (1f + Mathf.Clamp01(robotSpeed / 8f) * 0.5f);
        Hiding = 0;
        foreach (var crab in crabs)
        {
            if (robotSeen && (robot - crab.root.position).magnitude < reach) crab.wait = Random.Range(1.5f, 3f);
            else crab.wait = Mathf.Max(0f, crab.wait - dt);
            bool hide = crab.wait > 0f;
            crab.hidden = Mathf.MoveTowards(crab.hidden, hide ? 1f : 0f, dt * (hide ? 6f : 0.8f));
            if (crab.hidden > 0.5f) Hiding++;

            float speed = 0f;
            if (crab.hidden > 0.01f) crab.walking = false;
            else if (!crab.walking)
            {
                crab.rest -= dt;
                if (crab.rest <= 0f)
                {
                    Vector2 offset = Random.insideUnitCircle * homeRadius;
                    crab.target = transform.position + new Vector3(offset.x, 0f, offset.y);
                    crab.walking = true;
                }
            }
            else
            {
                Vector3 to = crab.target - crab.root.position;
                to.y = 0f;
                if (to.magnitude < 0.08f)
                {
                    crab.walking = false;
                    crab.rest = Random.Range(1.5f, 5f);
                }
                else
                {
                    crab.root.rotation = Quaternion.RotateTowards(crab.root.rotation, Quaternion.LookRotation(to, Vector3.up), 120f * dt);
                    speed = walkSpeed * Mathf.Clamp01(Vector3.Dot(crab.root.forward, to.normalized));
                    crab.root.position += crab.root.forward * (speed * dt);
                }
            }
            if (WildlifeKit.Ground(crab.root.position + Vector3.up * 0.4f, 1.5f, out RaycastHit ground))
                crab.root.position = new Vector3(crab.root.position.x, Mathf.Lerp(crab.root.position.y, ground.point.y, Mathf.Min(1f, dt * 8f)), crab.root.position.z);

            // Scuttling: the shell rocks and bobs as it goes; hidden, the crab tucks in and the shell sits still.
            crab.gait += dt * speed * 70f;
            float rock = Mathf.Sin(crab.gait) * 6f * Mathf.Clamp01(speed * 10f);
            crab.shell.localRotation = Quaternion.Euler(0f, 0f, rock);
            crab.shell.localPosition = Vector3.up * (Mathf.Abs(Mathf.Sin(crab.gait)) * 0.006f);
            crab.body.localPosition = Vector3.Lerp(crab.bodyOut, crab.bodyIn, crab.hidden) + Vector3.up * (Mathf.Abs(Mathf.Cos(crab.gait)) * 0.005f);
            crab.body.localScale = Vector3.one * Mathf.Lerp(1f, 0.55f, crab.hidden);
            crab.body.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 2.3f + crab.rest) * 3f * (1f - crab.hidden), Mathf.Sin(crab.gait * 0.5f) * 5f, 0f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.4f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, homeRadius);
    }
}
