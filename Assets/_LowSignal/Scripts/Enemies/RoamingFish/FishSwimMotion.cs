using UnityEngine;

/// <summary>
/// The look of a swimming fish, for models without a skeleton such as the Arapaima: each frame it bends the body
/// mesh into a travelling wave, so the tail swings and the head sways a little against it, faster and wider the faster
/// the fish swims; and it lights the eyes in the colour its mood calls for. RoamingFish calls Drive every frame.
/// The body mesh must be laid out in fish space: the long axis along +Z with the head forward, one unit long and
/// centred (RoamingFishSetup bakes such a copy of the Arapaima), with the body's transform scaled to the real length.
/// </summary>
[DisallowMultipleComponent]
public class FishSwimMotion : MonoBehaviour
{
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    [Tooltip("The body, whose mesh is bent to swim.")]
    [SerializeField] private MeshFilter body;
    [Tooltip("Eye renderers; their materials need emission on.")]
    [SerializeField] private Renderer[] eyes = new Renderer[0];
    [Tooltip("A light at the head that glows with the eyes.")]
    [SerializeField] private Light eyeLight;

    [Header("Tail")]
    [Tooltip("Tail beats per second when cruising.")]
    [SerializeField, Min(0f)] private float beatsPerSecond = 0.8f;
    [Tooltip("How much faster it beats at full speed.")]
    [SerializeField, Min(1f)] private float fullSpeedBeats = 2.6f;
    [Tooltip("How far the tail tip swings to each side, as a fraction of the body's length.")]
    [SerializeField, Range(0f, 0.3f)] private float swing = 0.07f;
    [Tooltip("Length of the wave running down the body, in body lengths.")]
    [SerializeField, Min(0.2f)] private float waveLength = 1.2f;
    [Tooltip("How much the head sways against the tail, as a fraction of the tail's swing.")]
    [SerializeField, Range(0f, 1f)] private float headSway = 0.15f;

    private Mesh mesh;
    private Vector3[] rest, restNormals, bent, bentNormals;
    private float phase, speed01;
    private Color eyeColour = Color.cyan;
    private float eyeGlow = 1f;
    private float lightIntensity = 1f;
    private MaterialPropertyBlock block;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (eyeLight != null) lightIntensity = eyeLight.intensity;
        // Start each fish at a different point of its beat.
        phase = Random.value * Mathf.PI * 2f;
        if (body == null || body.sharedMesh == null) return;
        mesh = Instantiate(body.sharedMesh);
        mesh.name = body.sharedMesh.name + " (swimming)";
        mesh.MarkDynamic();
        body.sharedMesh = mesh;
        rest = mesh.vertices;
        restNormals = mesh.normals;
        bent = new Vector3[rest.Length];
        bentNormals = new Vector3[rest.Length];
        // The bend moves vertices sideways, so widen the bounds once rather than recalculating them every frame.
        Bounds bounds = mesh.bounds;
        bounds.Expand(new Vector3(swing * 4f, 0.05f, 0.05f));
        mesh.bounds = bounds;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    /// <summary>Whether it has eyes to look out of.</summary>
    public bool HasEyes
    {
        get
        {
            foreach (Renderer eye in eyes) if (eye != null) return true;
            return false;
        }
    }

    /// <summary>The point between its eyes, in world space, or its own position if it has none.</summary>
    public Vector3 EyesCentre
    {
        get
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (Renderer eye in eyes)
            {
                if (eye == null) continue;
                sum += eye.transform.position;
                count++;
            }
            return count > 0 ? sum / count : transform.position;
        }
    }

    /// <summary>How fast it is swimming (0 to 1 of its top speed), and its eyes' colour and brightness.</summary>
    public void Drive(float speedFraction, Color eyes, float glow)
    {
        speed01 = Mathf.Clamp01(speedFraction);
        eyeColour = eyes;
        eyeGlow = glow;
    }

    private void LateUpdate()
    {
        Bend(Time.deltaTime);
        GlowEyes();
    }

    private void Bend(float dt)
    {
        if (mesh == null || rest == null || restNormals == null || restNormals.Length != rest.Length) return;
        phase += Mathf.PI * 2f * beatsPerSecond * Mathf.Lerp(1f, fullSpeedBeats, speed01) * dt;
        float amplitude = swing * Mathf.Lerp(1f, 1.5f, speed01);
        float wave = Mathf.PI * 2f / waveLength;
        const float e = 0.01f;
        for (int i = 0; i < rest.Length; i++)
        {
            Vector3 v = rest[i];
            float offset = Offset(v.z, amplitude, wave);
            // Turn each normal with the body's local bend, so the lighting follows the swing.
            float slope = (Offset(v.z + e, amplitude, wave) - Offset(v.z - e, amplitude, wave)) / (2f * e);
            float angle = Mathf.Atan(slope);
            float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
            Vector3 n = restNormals[i];
            bent[i] = new Vector3(v.x + offset, v.y, v.z);
            bentNormals[i] = new Vector3(n.x * cos + n.z * sin, n.y, -n.x * sin + n.z * cos);
        }
        mesh.SetVertices(bent);
        mesh.SetNormals(bentNormals);
    }

    // Sideways offset of the body at z (from -0.5 at the tail to +0.5 at the nose): nothing just behind the head,
    // growing to the full swing at the tail, with a small counter-sway at the nose.
    private float Offset(float z, float amplitude, float wave)
    {
        float tail = Mathf.InverseLerp(0.2f, -0.5f, z);
        float nose = Mathf.InverseLerp(0.2f, 0.5f, z);
        float weight = tail * tail - headSway * nose;
        return amplitude * weight * Mathf.Sin(phase - z * wave);
    }

    private void GlowEyes()
    {
        Color emission = eyeColour * (eyeGlow * 2f);
        foreach (Renderer eye in eyes)
        {
            if (eye == null) continue;
            eye.GetPropertyBlock(block);
            block.SetColor(EmissionId, emission);
            eye.SetPropertyBlock(block);
        }
        if (eyeLight != null)
        {
            eyeLight.color = eyeColour;
            eyeLight.intensity = lightIntensity * eyeGlow;
        }
    }
}
