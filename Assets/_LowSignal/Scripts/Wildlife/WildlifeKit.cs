using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shared help for the wildlife that builds its own model when the level loads (sea turtle, seahorses, hermit crabs,
/// moray eel, siphonophore): a small mesh kit, tinted copies of a base material, and finding the seabed.
/// </summary>
public static class WildlifeKit
{
    private static readonly Dictionary<string, Material> paints = new Dictionary<string, Material>();
    private static readonly RaycastHit[] hits = new RaycastHit[16];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => paints.Clear();

    /// <summary>A copy of source (URP Lit) in another colour, glowing if asked; shared between everything that asks for the same.</summary>
    public static Material Paint(Material source, Color colour, float smoothness = 0.4f, Color? glow = null)
    {
        string key = (source != null ? source.GetInstanceID() : 0) + "/" + colour + "/" + smoothness + "/" + glow;
        if (paints.TryGetValue(key, out Material made) && made != null) return made;
        made = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        made.name = "Wildlife paint " + paints.Count;
        made.SetColor("_BaseColor", colour);
        made.SetFloat("_Smoothness", smoothness);
        made.SetFloat("_Metallic", 0f);
        if (glow.HasValue)
        {
            made.EnableKeyword("_EMISSION");
            made.SetColor("_EmissionColor", glow.Value);
            made.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else if (made.HasProperty("_EmissionColor"))
        {
            made.SetColor("_EmissionColor", Color.black);
            made.DisableKeyword("_EMISSION");
        }
        made.enableInstancing = true;
        paints[key] = made;
        return made;
    }

    /// <summary>A child object showing a mesh.</summary>
    public static Transform Part(Transform parent, string name, Mesh mesh, Material[] materials, Vector3 at, Quaternion rotation, bool shadows = false)
    {
        var part = new GameObject(name).transform;
        part.SetParent(parent, false);
        part.SetLocalPositionAndRotation(at, rotation);
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
        return part;
    }

    /// <summary>The nearest fixed ground (not the robot or a fish, not a trigger) straight down from a point.</summary>
    public static bool Ground(Vector3 from, float distance, out RaycastHit ground)
    {
        int count = Physics.RaycastNonAlloc(new Ray(from, Vector3.down), hits, distance, ~0, QueryTriggerInteraction.Ignore);
        ground = default;
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider.attachedRigidbody != null) continue;
            if (hits[i].distance < best) { best = hits[i].distance; ground = hits[i]; }
        }
        return best < float.MaxValue;
    }

    /// <summary>Anything fixed in the way of a sphere moving from a point.</summary>
    public static bool Blocked(Vector3 from, Vector3 direction, float radius, float distance)
    {
        int count = Physics.SphereCastNonAlloc(new Ray(from, direction), radius, hits, distance, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (hits[i].collider.attachedRigidbody == null) return true;
        return false;
    }

    /// <summary>Builds a mesh in parts (one per material) from tubes, ellipsoids and rings, with smooth normals.</summary>
    public sealed class Kit
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int>[] parts;
        private int part;

        public Kit(int materials)
        {
            parts = new List<int>[materials];
            for (int i = 0; i < materials; i++) parts[i] = new List<int>();
        }

        public Kit Use(int material)
        {
            part = material;
            return this;
        }

        private int Add(Vector3 v)
        {
            vertices.Add(v);
            return vertices.Count - 1;
        }

        private Vector3 Normal(int a, int b, int c) => Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);

        /// <summary>
        /// Joins rings of points into a tube facing outward (or inward if asked), closing open ends if asked. Each face's
        /// part can be chosen from its centre.
        /// </summary>
        public void Loft(IList<Vector3[]> rings, bool capStart, bool capEnd, bool inward = false, System.Func<Vector3, int> material = null)
        {
            int n = rings[0].Length;
            var index = new int[rings.Count][];
            var centres = new Vector3[rings.Count];
            for (int r = 0; r < rings.Count; r++)
            {
                index[r] = new int[n];
                for (int j = 0; j < n; j++)
                {
                    index[r][j] = Add(rings[r][j]);
                    centres[r] += rings[r][j] / n;
                }
            }
            var faces = new List<(int part, int a, int b, int c)>();
            float outward = 0f;
            for (int r = 0; r + 1 < rings.Count; r++)
            {
                Vector3 axis = (centres[r] + centres[r + 1]) * 0.5f;
                for (int j = 0; j < n; j++)
                {
                    int k = (j + 1) % n;
                    int a = index[r][j], b = index[r + 1][j], c = index[r + 1][k], d = index[r][k];
                    foreach (var (x, y, z) in new[] { (a, b, c), (a, c, d) })
                    {
                        Vector3 centre = (vertices[x] + vertices[y] + vertices[z]) / 3f;
                        outward += Vector3.Dot(Normal(x, y, z), centre - axis);
                        faces.Add((material != null ? material(centre) : part, x, y, z));
                    }
                }
            }
            bool flip = (outward < 0f) != inward;
            foreach (var (into, a, b, c) in faces)
            {
                if (Normal(a, b, c).sqrMagnitude < 1e-16f) continue;
                parts[into].Add(a);
                parts[into].Add(flip ? c : b);
                parts[into].Add(flip ? b : c);
            }
            if (capStart) Fan(centres[0], rings[0], centres[0] - centres[Mathf.Min(1, rings.Count - 1)]);
            if (capEnd) Fan(centres[rings.Count - 1], rings[rings.Count - 1], centres[rings.Count - 1] - centres[Mathf.Max(0, rings.Count - 2)]);
        }

        /// <summary>A flat fan from a centre out to a ring of points, facing the given way.</summary>
        public void Fan(Vector3 centre, Vector3[] ring, Vector3 facing)
        {
            int middle = Add(centre);
            var index = new int[ring.Length];
            for (int j = 0; j < ring.Length; j++) index[j] = Add(ring[j]);
            float sign = 0f;
            for (int j = 0; j < ring.Length; j++) sign += Vector3.Dot(Normal(middle, index[j], index[(j + 1) % ring.Length]), facing);
            for (int j = 0; j < ring.Length; j++)
            {
                int k = (j + 1) % ring.Length;
                parts[part].Add(middle);
                parts[part].Add(sign >= 0f ? index[j] : index[k]);
                parts[part].Add(sign >= 0f ? index[k] : index[j]);
            }
        }

        /// <summary>An ellipsoid, optionally turned and reshaped point by point (before turning).</summary>
        public void Ellipsoid(Vector3 centre, Vector3 radii, int rings, int segments, Quaternion? turn = null, System.Func<Vector3, Vector3> reshape = null)
        {
            Quaternion q = turn ?? Quaternion.identity;
            var all = new List<Vector3[]>();
            for (int r = 0; r <= rings; r++)
            {
                float phi = Mathf.PI * r / rings;
                var ring = new Vector3[segments];
                for (int j = 0; j < segments; j++)
                {
                    float a = j * Mathf.PI * 2f / segments;
                    var p = new Vector3(Mathf.Cos(a) * Mathf.Sin(phi) * radii.x, Mathf.Cos(phi) * radii.y, Mathf.Sin(a) * Mathf.Sin(phi) * radii.z);
                    if (reshape != null) p = reshape(p);
                    ring[j] = centre + q * p;
                }
                all.Add(ring);
            }
            Loft(all, false, false);
        }

        /// <summary>A tube through a line of points, its radius at each, capped at the ends if asked.</summary>
        public void Tube(IList<Vector3> line, IList<float> radius, int segments, bool capStart, bool capEnd, bool inward = false)
        {
            var rings = new List<Vector3[]>();
            Vector3 side = Vector3.zero;
            for (int i = 0; i < line.Count; i++)
            {
                Vector3 axis = (line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                if (i == 0 || Vector3.Cross(axis, side).sqrMagnitude < 0.01f)
                    side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                side = Vector3.ProjectOnPlane(side, axis).normalized;
                Vector3 other = Vector3.Cross(axis, side);
                var ring = new Vector3[segments];
                for (int j = 0; j < segments; j++)
                {
                    float a = j * Mathf.PI * 2f / segments;
                    ring[j] = line[i] + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius[i];
                }
                rings.Add(ring);
            }
            Loft(rings, capStart, capEnd, inward);
        }

        public void Tube(Vector3 from, Vector3 to, float startRadius, float endRadius, int segments, bool capStart = true, bool capEnd = true) =>
            Tube(new[] { from, to }, new[] { startRadius, endRadius }, segments, capStart, capEnd);

        /// <summary>A ring like a doughnut round an axis.</summary>
        public void Torus(Vector3 centre, Vector3 axis, float radius, float thickness, int segments = 16, int sides = 6)
        {
            Quaternion q = Quaternion.FromToRotation(Vector3.up, axis.normalized);
            var line = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                line.Add(centre + q * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                radii.Add(thickness);
            }
            Tube(line, radii, sides, false, false);
        }

        /// <summary>A box with flat faces, turned about its centre.</summary>
        public void Box(Vector3 centre, Vector3 size, Quaternion turn)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => centre + turn * new Vector3(x * h.x, y * h.y, z * h.z);
            foreach (var (normal, u, v) in new[] { (Vector3.right, Vector3.up, Vector3.forward), (Vector3.up, Vector3.forward, Vector3.right), (Vector3.forward, Vector3.right, Vector3.up) })
                foreach (float s in new[] { 1f, -1f })
                {
                    var quad = new Vector3[4];
                    for (int k = 0; k < 4; k++)
                    {
                        float du = k == 0 || k == 3 ? -1f : 1f, dv = k < 2 ? -1f : 1f;
                        Vector3 c = normal * s + u * du + v * dv;
                        quad[k] = P(c.x, c.y, c.z);
                    }
                    Fan(P(normal.x * s, normal.y * s, normal.z * s), quad, turn * (normal * s));
                }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = parts.Length;
            for (int p = 0; p < parts.Length; p++) mesh.SetTriangles(parts[p], p, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
