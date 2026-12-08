using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A few seahorses with their tails curled round litter standing up out of the seabed: a bent drinking straw and a
/// snapped cable. They sway in the current; when the robot comes close they let go and drift a little way off, and
/// settle back once it's gone. It drops onto the seabed under where it was placed and builds its own models when the
/// level loads (WildlifeKit), tinting copies of `paint` (any URP Lit material). Harmless, with no colliders.
/// </summary>
public class SeahorseCluster : MonoBehaviour
{
    [SerializeField] private Material paint;
    [Tooltip("Metres: how near the robot comes before they let go.")]
    [SerializeField] private float shyRadius = 3f;
    [Tooltip("Size of each seahorse (1 is about 35 cm tall).")]
    [SerializeField] private float size = 1.4f;

    private sealed class Seahorse
    {
        public Transform body;
        public Vector3 anchor, drift;
        public Quaternion rest;
        public float phase;
    }

    private static Mesh seahorseMesh, strawMesh, cableMesh;
    private static readonly Color[] Colours =
    {
        new Color(0.95f, 0.62f, 0.12f), new Color(0.92f, 0.82f, 0.35f), new Color(0.85f, 0.35f, 0.2f), new Color(0.72f, 0.66f, 0.52f),
    };
    // Where the tail's curl sits on the seahorse's own model.
    private static readonly Vector3 Grip = new Vector3(0f, -0.03f, -0.07f);

    private readonly List<Seahorse> seahorses = new List<Seahorse>();
    private float scared;

    public bool Scattered => scared > 0f;

    private void Awake()
    {
        if (WildlifeKit.Ground(transform.position + Vector3.up * 0.5f, 40f, out RaycastHit ground))
            transform.position = ground.point;
        Build();
    }

    private void Build()
    {
        if (seahorseMesh == null) BuildMeshes();
        var litter = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.92f, 0.92f, 0.9f), 0.75f), WildlifeKit.Paint(paint, new Color(0.85f, 0.15f, 0.2f), 0.75f),
            WildlifeKit.Paint(paint, new Color(0.05f, 0.05f, 0.06f), 0.5f), WildlifeKit.Paint(paint, new Color(0.8f, 0.45f, 0.2f), 0.7f),
        };
        WildlifeKit.Part(transform, "Drinking straw", strawMesh, litter, Vector3.zero, Quaternion.identity, true);
        WildlifeKit.Part(transform, "Snapped cable", cableMesh, litter, new Vector3(0.65f, 0f, 0.3f), Quaternion.Euler(0f, 40f, 0f), true);

        // Where along each stalk a seahorse holds on, and which way it faces.
        var holds = new (Vector3 at, float yaw)[]
        {
            (new Vector3(0f, 0.28f, 0f), 20f), (new Vector3(0f, 0.5f, 0f), 200f),
            (new Vector3(0.65f, 0.0f, 0.3f) + Quaternion.Euler(0f, 40f, 0f) * new Vector3(0.04f, 0.32f, 0.02f), 120f),
            (new Vector3(0.65f, 0.0f, 0.3f) + Quaternion.Euler(0f, 40f, 0f) * new Vector3(0.03f, 0.62f, 0.05f), 300f),
        };
        for (int i = 0; i < holds.Length; i++)
        {
            var colour = new[]
            {
                WildlifeKit.Paint(paint, Colours[i % Colours.Length], 0.45f), WildlifeKit.Paint(paint, Colours[i % Colours.Length] * 0.7f, 0.45f),
                WildlifeKit.Paint(paint, new Color(0.02f, 0.02f, 0.02f), 0.9f),
            };
            var pivot = new GameObject("Seahorse " + (i + 1)).transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = holds[i].at;
            pivot.localRotation = Quaternion.Euler(0f, holds[i].yaw, 0f);
            pivot.localScale = Vector3.one * size;
            // The model hangs from its tail's grip, so swaying turns it about the stalk.
            WildlifeKit.Part(pivot, "Body", seahorseMesh, colour, -Grip, Quaternion.identity);
            seahorses.Add(new Seahorse { body = pivot, anchor = pivot.localPosition, rest = pivot.localRotation, phase = i * 1.7f });
        }
    }

    private static void BuildMeshes()
    {
        // Parts: 0 body, 1 darker fin and snout, 2 eyes. Standing up, facing +Z, about 35 cm tall.
        var kit = new WildlifeKit.Kit(3);
        kit.Use(0).Ellipsoid(new Vector3(0f, 0.27f, 0.015f), new Vector3(0.028f, 0.034f, 0.042f), 6, 10);
        kit.Ellipsoid(new Vector3(0f, 0.305f, 0f), new Vector3(0.012f, 0.02f, 0.014f), 4, 8);
        kit.Use(1).Tube(new Vector3(0f, 0.27f, 0.045f), new Vector3(0f, 0.252f, 0.115f), 0.013f, 0.009f, 8);
        var spine = new List<Vector3>
        {
            new Vector3(0f, 0.26f, -0.005f), new Vector3(0f, 0.22f, -0.012f), new Vector3(0f, 0.18f, 0.0f), new Vector3(0f, 0.13f, 0.018f),
            new Vector3(0f, 0.09f, 0.012f), new Vector3(0f, 0.055f, -0.012f), new Vector3(0f, 0.025f, -0.03f), new Vector3(0f, 0.0f, -0.045f),
        };
        var radii = new List<float> { 0.024f, 0.03f, 0.038f, 0.042f, 0.036f, 0.027f, 0.019f, 0.014f };
        // The tail curls round the stalk at Grip, turning about it.
        for (int k = 1; k <= 9; k++)
        {
            float a = k * 0.75f;
            spine.Add(Grip + new Vector3(Mathf.Sin(a) * 0.026f, -k * 0.004f + 0.025f, Mathf.Cos(a) * 0.026f));
            radii.Add(Mathf.Lerp(0.012f, 0.005f, k / 9f));
        }
        kit.Use(0).Tube(spine, radii, 9, false, true);
        kit.Use(1).Ellipsoid(new Vector3(0f, 0.11f, -0.035f), new Vector3(0.004f, 0.028f, 0.016f), 4, 8);
        // Little ridges down the front, like a seahorse's armour.
        for (int k = 0; k < 6; k++) kit.Torus(new Vector3(0f, 0.2f - k * 0.03f, 0.005f + Mathf.Sin(k * 0.6f) * 0.012f), Vector3.up, 0.036f - Mathf.Abs(k - 2) * 0.004f, 0.0035f, 12, 4);
        kit.Use(2);
        foreach (float side in new[] { -1f, 1f }) kit.Ellipsoid(new Vector3(side * 0.022f, 0.278f, 0.03f), Vector3.one * 0.008f, 4, 6);
        seahorseMesh = kit.Build("Seahorse");

        // Parts: 0 white, 1 red, 2 black, 3 copper. A straw in red and white bands, bent over at the top.
        var straw = new WildlifeKit.Kit(4);
        var line = new List<Vector3>();
        for (int i = 0; i <= 8; i++) line.Add(new Vector3(0f, i * 0.08f, 0f));
        line.Add(new Vector3(0.03f, 0.7f, 0f));
        line.Add(new Vector3(0.1f, 0.74f, 0f));
        line.Add(new Vector3(0.2f, 0.75f, 0f));
        for (int i = 0; i + 1 < line.Count; i++) straw.Use(i % 2).Tube(line[i], line[i + 1], 0.017f, 0.017f, 8, i == 0, i == line.Count - 2);
        strawMesh = straw.Build("Drinking straw");

        var cable = new WildlifeKit.Kit(4);
        var bend = new List<Vector3> { new Vector3(0f, -0.05f, 0f), new Vector3(0.05f, 0.3f, 0.02f), new Vector3(0.02f, 0.6f, 0.05f), new Vector3(0.07f, 0.88f, 0.03f) };
        cable.Use(2).Tube(bend, new List<float> { 0.032f, 0.03f, 0.03f, 0.028f }, 8, true, true);
        cable.Use(3);
        foreach (var (x, z, lean) in new[] { (0.0f, 0.0f, 0.03f), (0.012f, 0.008f, -0.02f), (-0.01f, 0.01f, 0.01f) })
            cable.Tube(new Vector3(0.07f + x, 0.88f, 0.03f + z), new Vector3(0.07f + x + lean, 0.97f, 0.03f + z + lean * 0.5f), 0.005f, 0.003f, 5);
        cableMesh = cable.Build("Snapped cable");
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 robot = default;
        if (WildlifeRobot.TryGet(out robot, out float robotSpeed)
            && (robot - transform.position).magnitude < shyRadius * (1f + Mathf.Clamp01(robotSpeed / 8f) * 0.5f))
            scared = 2.5f;
        scared = Mathf.Max(0f, scared - dt);
        float t = Time.time;
        foreach (var s in seahorses)
        {
            // Let go and drift off from the robot, up and away; back to its hold, slowly, once it's gone.
            Vector3 want = Vector3.zero;
            if (scared > 0f)
            {
                Vector3 away = transform.TransformPoint(s.anchor) - robot;
                away.y = 0f;
                want = transform.InverseTransformDirection(away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * 0.9f + Vector3.up * 0.45f;
            }
            s.drift = Vector3.MoveTowards(s.drift, want, dt * (scared > 0f ? 0.5f : 0.18f));
            s.body.localPosition = s.anchor + s.drift + Vector3.up * (Mathf.Sin(t * 1.3f + s.phase) * 0.01f * s.drift.magnitude);
            float loose = Mathf.Clamp01(s.drift.magnitude * 2f);
            s.body.localRotation = s.rest * Quaternion.Euler(Mathf.Sin(t * 0.55f + s.phase) * (7f + loose * 8f), Mathf.Sin(t * 0.37f + s.phase) * 14f, Mathf.Sin(t * 0.8f + s.phase) * 4f);
        }
    }
}
