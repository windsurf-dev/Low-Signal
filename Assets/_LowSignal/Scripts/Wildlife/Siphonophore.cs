using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A siphonophore: a long, thin chain of glowing bells behind a gas float, drifting slowly through open water about
/// where it was placed, the chain following the float's path. Pulses of light run down it; when the robot comes close
/// they quicken and it turns away. A soft light at the float lights its surroundings a little, which in the dark city
/// is something calm to watch. Builds its own model when the level loads (WildlifeKit), from `glowPaint` (a URP Lit
/// material with emission on, such as the lanternfish's photophores). Harmless, with no colliders.
/// </summary>
public class Siphonophore : MonoBehaviour
{
    [SerializeField] private Material glowPaint;
    [SerializeField] private Color colour = new Color(0.35f, 0.85f, 1f);
    [SerializeField] private Color tentacleColour = new Color(0.6f, 0.45f, 1f);
    [Tooltip("Metres: the float drifts within this far of where it was placed.")]
    [SerializeField, Min(1f)] private float homeRadius = 4f;
    [SerializeField] private float speed = 0.45f;
    [Tooltip("Size of the float and bells (1 is a bell about 20 cm across).")]
    [SerializeField, Min(0.2f)] private float size = 1.8f;
    [SerializeField, Range(4, 40)] private int segments = 24;
    [Tooltip("Metres between bells at size 1.")]
    [SerializeField] private float spacing = 0.22f;
    [Tooltip("Metres: how near the robot comes before it turns away.")]
    [SerializeField] private float shyRadius = 3.5f;
    [SerializeField] private float lightRange = 5f;
    [SerializeField] private float lightIntensity = 0.7f;

    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private static Mesh floatMesh, bellMesh;

    private Transform head;
    private Transform[] links;
    private Renderer[] glows;
    private MaterialPropertyBlock block;
    private Light glowLight;
    // The float's path, newest first, a point every few centimetres: the chain hangs along it.
    private readonly List<Vector3> path = new List<Vector3>();
    private const float Step = 0.05f;
    private Vector3 home, target;
    private float retarget, nextCheck, pulse, startled;

    public Vector3 Home => home;
    public float HomeRadius => homeRadius;
    public bool Startled => startled > 0f;

    private void Awake()
    {
        home = transform.position;
        if (floatMesh == null) BuildMeshes();
        var bell = WildlifeKit.Paint(glowPaint, colour * 0.5f, 0.8f, colour);
        var strand = WildlifeKit.Paint(glowPaint, tentacleColour * 0.4f, 0.6f, tentacleColour);
        var materials = new[] { bell, strand };
        block = new MaterialPropertyBlock();

        spacing *= size;
        head = WildlifeKit.Part(transform, "Float", floatMesh, materials, Vector3.zero, Quaternion.identity);
        head.localScale = Vector3.one * size;
        links = new Transform[segments];
        glows = new Renderer[segments + 1];
        glows[0] = head.GetComponent<Renderer>();
        for (int i = 0; i < segments; i++)
        {
            links[i] = WildlifeKit.Part(transform, "Bell " + (i + 1), bellMesh, materials, Vector3.zero, Quaternion.identity);
            float shrink = Mathf.Lerp(1f, 0.55f, i / (float)Mathf.Max(1, segments - 1));
            links[i].localScale = Vector3.one * (shrink * size);
            glows[i + 1] = links[i].GetComponent<Renderer>();
        }
        var lightObject = new GameObject("Glow");
        lightObject.transform.SetParent(head, false);
        lightObject.transform.localScale = Vector3.one / size;
        glowLight = lightObject.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = colour;
        glowLight.range = lightRange * Mathf.Sqrt(size);
        glowLight.intensity = lightIntensity;
        glowLight.shadows = LightShadows.None;

        // To start, the chain hangs in a loose coil round where it was placed, so it fits the open water there.
        float coil = Mathf.Min(1.6f, homeRadius * 0.4f);
        for (int i = 0; i * Step <= segments * spacing + 0.5f; i++)
        {
            float a = i * Step / coil;
            path.Add(home + new Vector3(Mathf.Cos(a) * coil - coil, -a * 0.12f, Mathf.Sin(a) * coil));
        }
        head.rotation = Quaternion.LookRotation(path[0] - path[1], Vector3.up);
        PickTarget();
        Place();
    }

    private static void BuildMeshes()
    {
        // Parts: 0 bell, 1 strands. The float, long and smooth, facing +Z.
        var f = new WildlifeKit.Kit(2);
        f.Use(0).Ellipsoid(Vector3.zero, new Vector3(0.11f, 0.1f, 0.22f), 6, 12);
        f.Ellipsoid(new Vector3(0f, 0.08f, -0.02f), new Vector3(0.02f, 0.05f, 0.12f), 4, 8);
        floatMesh = f.Build("Siphonophore float");
        // One bell of the chain, with two strands trailing down and back from it.
        var b = new WildlifeKit.Kit(2);
        b.Use(0).Ellipsoid(Vector3.zero, new Vector3(0.085f, 0.065f, 0.095f), 5, 10, null, p => { if (p.z < 0f) p.z *= 0.6f; return p; });
        b.Use(1);
        foreach (float side in new[] { -1f, 1f })
            b.Tube(new List<Vector3> { new Vector3(side * 0.02f, -0.05f, -0.02f), new Vector3(side * 0.04f, -0.2f, -0.08f), new Vector3(side * 0.03f, -0.36f, -0.18f) },
                new List<float> { 0.008f, 0.005f, 0.002f }, 4, false, true);
        bellMesh = b.Build("Siphonophore bell");
    }

    private void PickTarget()
    {
        target = home + Random.insideUnitSphere * homeRadius;
        retarget = Random.Range(10f, 18f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || head == null) return;

        if (WildlifeRobot.TryGet(out Vector3 robot) && (robot - head.position).magnitude < shyRadius)
        {
            if (startled <= 0f)
            {
                Vector3 away = head.position - robot;
                target = home + Vector3.ClampMagnitude(head.position + away.normalized * 3f - home, homeRadius);
                retarget = 8f;
            }
            startled = 3f;
        }
        startled = Mathf.Max(0f, startled - dt);

        retarget -= dt;
        if (retarget <= 0f || (target - head.position).magnitude < 0.6f) PickTarget();
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.4f;
            if (WildlifeKit.Blocked(head.position, head.forward, 0.25f * size, 1.6f + size))
            {
                target = home + Random.insideUnitSphere * homeRadius * 0.3f;
                retarget = 6f;
            }
        }

        Vector3 to = target - head.position;
        if (to.sqrMagnitude > 0.001f)
            head.rotation = Quaternion.RotateTowards(head.rotation, Quaternion.LookRotation(to.normalized, Vector3.up), (startled > 0f ? 40f : 18f) * dt);
        // A slow, pulsing drift: each pulse of the bells pushes it along a little.
        float push = 0.7f + 0.3f * Mathf.Sin(pulse * 0.5f);
        head.position += head.forward * (speed * (startled > 0f ? 1.8f : 1f) * push * dt);
        // New points exactly a step apart, laid toward the float, so distances along the path stay true.
        while ((head.position - path[0]).magnitude >= Step)
            path.Insert(0, path[0] + (head.position - path[0]).normalized * Step);
        int keep = Mathf.CeilToInt((segments * spacing + 0.5f) / Step) + 2;
        if (path.Count > keep) path.RemoveRange(keep, path.Count - keep);
        Place();

        // Light running down the chain, quicker while startled.
        pulse += dt * (startled > 0f ? 5f : 1.6f);
        for (int i = 0; i < glows.Length; i++)
        {
            float wave = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(pulse - i * 0.45f)), 6f);
            float bright = (i == 0 ? 0.8f : 0.35f) + wave * 1.4f;
            block.SetColor(EmissionId, colour * bright);
            glows[i].SetPropertyBlock(block, 0);
            block.SetColor(EmissionId, tentacleColour * (0.25f + wave * 0.9f));
            glows[i].SetPropertyBlock(block, 1);
        }
        glowLight.intensity = lightIntensity * (0.8f + 0.4f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(pulse)), 4f));
    }

    /// <summary>Hangs each bell along the float's path, spaced evenly by distance along it, turned along it.</summary>
    private void Place()
    {
        float sway = Time.time * 0.9f, look = spacing * 0.5f;
        for (int i = 0; i < links.Length; i++)
        {
            float along = (i + 1) * spacing + 0.12f * size;
            Vector3 at = PathAt(along) + Bob(sway, along), ahead = PathAt(along - look) + Bob(sway, along - look);
            Vector3 facing = ahead - at;
            links[i].SetPositionAndRotation(at, facing.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(facing, Vector3.up) : links[i].rotation);
        }
    }

    // A slow wave running down the chain, by distance along it so it moves with the bells rather than past them.
    private Vector3 Bob(float sway, float along) => Vector3.up * (Mathf.Sin(sway - along / spacing * 0.4f) * 0.03f * size);

    /// <summary>
    /// The point a distance back along the path, measured from the float itself: first the stretch from the float to the
    /// newest point (which lags it by up to a step), then a step between each point after. Measured this way, the chain
    /// slides smoothly as the float moves instead of jumping a step whenever a point is added.
    /// </summary>
    private Vector3 PathAt(float distance)
    {
        distance = Mathf.Max(0f, distance);
        float lead = (head.position - path[0]).magnitude;
        if (distance <= lead) return lead > 1e-5f ? Vector3.Lerp(head.position, path[0], distance / lead) : head.position;
        float index = (distance - lead) / Step;
        int a = Mathf.Min(Mathf.FloorToInt(index), path.Count - 1), b = Mathf.Min(a + 1, path.Count - 1);
        return Vector3.Lerp(path[a], path[b], index - a);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.5f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius);
    }
}
