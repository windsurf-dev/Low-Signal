using UnityEngine;

/// <summary>
/// Attach to the Player. The LIGHT ability: a spot light shining from the robot's eye, toggled on and off by using
/// the ability (right click with LIGHT selected on the ability wheel). The beam is part of the robot model, so it turns
/// with it, bobs and sways with it, and points along the robot's head once it leans horizontal to swim.
/// The light itself starts just clear of the robot's body, whichever way it leans, so the beam never lights the robot.
/// A soft visible cone (Low Signal/Light Beam) and specks of drifting silt show the beam in open water, where it
/// lights nothing. Drains the shared energy while on and switches off when it runs out. It switches off when another ability is equipped on the wheel (IToggledAbility).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerEnergy))]
public class Flashlight : MonoBehaviour, IRobotAbility, IToggledAbility
{
    [Header("Beam")]
    [Tooltip("A cool white with a hint of cyan cuts through murky water without looking warm and out of place.")]
    [SerializeField] private Color beamColor = new Color(0.78f, 0.94f, 1f);
    [SerializeField, Min(0f)] private float beamIntensity = 90f;
    [Tooltip("How far the beam reaches, in metres.")]
    [SerializeField, Min(0.1f)] private float beamRange = 40f;
    [Tooltip("Width of the beam's cone, in degrees.")]
    [SerializeField, Range(1f, 179f)] private float beamAngle = 60f;
    [Tooltip("Width of the beam's bright core, in degrees.")]
    [SerializeField, Range(0f, 179f)] private float innerBeamAngle = 32f;
    [Tooltip("Where the beam starts, relative to the robot model (Robot Visual): just in front of its eye.")]
    [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 0.42f, 0.5f);
    [SerializeField] private LightShadows shadows = LightShadows.Soft;

    [Header("Visible Beam")]
    [Tooltip("Draws the beam as a soft cone of light in the water, so it shows even where it lights nothing.")]
    [SerializeField] private bool visibleBeam = true;
    [Tooltip("How bright the visible cone is.")]
    [SerializeField, Range(0f, 1f)] private float beamOpacity = 0.14f;
    [Tooltip("Length of the visible cone, as a fraction of the beam's range.")]
    [SerializeField, Range(0.1f, 1f)] private float visibleLength = 0.7f;
    [Tooltip("Specks of silt drifting in the beam.")]
    [SerializeField] private bool silt = true;

    [Header("Robot Glow")]
    [Tooltip("A soft point light near the eye, so the robot itself glows while the beam is on. Off by default: it washes "
        + "over the robot.")]
    [SerializeField] private bool robotGlow;
    [SerializeField, Min(0f)] private float glowIntensity = 1.5f;
    [SerializeField, Min(0.1f)] private float glowRange = 1.8f;

    [Header("Energy")]
    [Tooltip("Seconds a full charge lasts with the light on.")]
    [SerializeField, Min(0.1f)] private float fullDrainSeconds = 60f;
    [Tooltip("Shared player energy. Found on this object when left empty.")]
    [SerializeField] private PlayerEnergy energySource;

    [Header("State")]
    [SerializeField] private bool startOn;

    private UnderwaterSwimController controller;
    private Transform pivot;
    private Light beam;
    private Light glow;
    private Transform body;
    private Bounds bodyBounds;
    private bool hasBodyBounds;
    private MeshRenderer cone;
    private ParticleSystem specks;
    private float rangeScale = 1f, intensityScale = 1f;
    private static Mesh coneMesh;
    private static Material coneMaterial;

    public AbilityId Id => AbilityId.Light;
    public bool IsOn => beam != null && beam.enabled;
    public bool IsActive => IsOn;
    public string Status => Suppressed ? "OFFLINE" : IsOn ? "ON" : "OFF";
    /// <summary>The beam itself, for things that react to being lit (such as the freighter's light boxes).</summary>
    public Light Beam => beam;

    /// <summary>
    /// Scales the beam's reach and brightness for a level (RobotGlow does in the pitch-black city), the visible cone
    /// and silt with it. 1 and 1 are the normal beam.
    /// </summary>
    public void SetReach(float range, float intensity)
    {
        rangeScale = Mathf.Max(0.1f, range);
        intensityScale = Mathf.Max(0f, intensity);
        ApplyReach();
    }

    private void ApplyReach()
    {
        if (beam == null) return;
        beam.range = beamRange * rangeScale;
        beam.intensity = beamIntensity * intensityScale;
        if (cone != null)
        {
            float length = beam.range * visibleLength;
            float across = 2f * length * Mathf.Tan(beamAngle * 0.5f * 0.85f * Mathf.Deg2Rad);
            cone.transform.localScale = new Vector3(across, across, length);
        }
        if (specks != null)
        {
            var shape = specks.shape;
            shape.length = Mathf.Min(16f * rangeScale, beam.range * 0.45f);
        }
    }

    /// <summary>
    /// While true the light is out and can't be switched on (a BlackoutZone). Lifting it switches the light back on if
    /// it was on when the blackout began.
    /// </summary>
    public bool Suppressed
    {
        get => suppressed;
        set
        {
            if (value == suppressed) return;
            suppressed = value;
            if (suppressed)
            {
                onBeforeBlackout = IsOn;
                SetOn(false);
            }
            else if (onBeforeBlackout)
                SetOn(true);
        }
    }

    private bool suppressed;
    private bool onBeforeBlackout;

    private void Awake()
    {
        if (energySource == null)
            energySource = GetComponent<PlayerEnergy>();
        controller = GetComponent<UnderwaterSwimController>();
    }

    private void Start()
    {
        // The swim controller sets up the robot model in its own Awake, so the beam is attached here.
        body = controller != null && controller.BodyVisual != null ? controller.BodyVisual : transform;
        MeasureBody();
        pivot = new GameObject("Light Ability").transform;
        pivot.SetParent(body, false);
        pivot.localPosition = eyeOffset;

        beam = pivot.gameObject.AddComponent<Light>();
        beam.type = LightType.Spot;
        beam.color = beamColor;
        beam.intensity = beamIntensity;
        beam.range = beamRange;
        beam.spotAngle = beamAngle;
        beam.innerSpotAngle = Mathf.Min(innerBeamAngle, beamAngle);
        beam.shadows = shadows;

        if (robotGlow)
        {
            glow = new GameObject("Robot Glow").AddComponent<Light>();
            glow.transform.SetParent(pivot, false);
            // Just behind the beam, so it washes over the head and visor.
            glow.transform.localPosition = new Vector3(0f, 0f, -0.25f);
            glow.type = LightType.Point;
            glow.color = beamColor;
            glow.intensity = glowIntensity;
            glow.range = glowRange;
            glow.shadows = LightShadows.None;
        }

        if (visibleBeam) BuildCone();
        if (silt) BuildSpecks();

        beam.enabled = false;
        if (glow != null)
            glow.enabled = false;
        if (cone != null) cone.enabled = false;
        ApplyReach();
        SetOn(startOn);
        AimBeam();
    }

    private void Update()
    {
        if (!IsOn)
            return;
        energySource.Consume(energySource.MaxEnergy * Time.deltaTime / Mathf.Max(0.1f, fullDrainSeconds));
        if (!energySource.HasEnergy)
            SetOn(false);
    }

    private void LateUpdate()
    {
        // Other abilities can empty the shared pool after this light's Update.
        if (IsOn && !energySource.HasEnergy)
            SetOn(false);
        AimBeam();
    }

    /// <summary>
    /// Upright, the robot faces along its forward axis. Leaned over to swim, its head leads, so the beam tips up the
    /// body by the same amount the body leans forward.
    /// </summary>
    private void AimBeam()
    {
        if (pivot == null)
            return;
        float lean = controller != null ? controller.Lean01 : 0f;
        pivot.localRotation = Quaternion.Euler(-90f * lean, 0f, 0f);
        // Out in front of the whole robot along the beam, so none of the robot is inside the cone: a spot light
        // only lights what is ahead of it.
        Vector3 direction = pivot.localRotation * Vector3.forward;
        pivot.localPosition = eyeOffset + direction * ClearOfBody(eyeOffset, direction);
    }

    /// <summary>How far along the direction from the point the robot's whole body is behind it, in body space.</summary>
    private float ClearOfBody(Vector3 from, Vector3 direction)
    {
        if (!hasBodyBounds) return 0f;
        Vector3 min = bodyBounds.min, max = bodyBounds.max;
        float ahead = 0f;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            ahead = Mathf.Max(ahead, Vector3.Dot(corner - from, direction));
        }
        return ahead + 0.05f;
    }

    /// <summary>The robot model's extent, in its own space at rest.</summary>
    private void MeasureBody()
    {
        hasBodyBounds = false;
        foreach (Renderer part in body.GetComponentsInChildren<Renderer>(true))
        {
            if (!(part is MeshRenderer || part is SkinnedMeshRenderer)) continue;
            Bounds local = part.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 point = body.InverseTransformPoint(part.transform.TransformPoint(corner));
                if (!hasBodyBounds) { bodyBounds = new Bounds(point, Vector3.zero); hasBodyBounds = true; }
                else bodyBounds.Encapsulate(point);
            }
        }
    }

    // ---------- Visible beam ----------

    private void BuildCone()
    {
        if (coneMaterial == null)
        {
            Shader shader = Resources.Load<Shader>("LightBeam");
            if (shader == null)
            {
                Debug.LogWarning("Flashlight: the Low Signal/Light Beam shader is missing from Resources; no visible beam.", this);
                return;
            }
            coneMaterial = new Material(shader) { name = "Light beam" };
        }
        if (coneMesh == null) coneMesh = MakeConeMesh();
        var holder = new GameObject("Visible Beam");
        holder.transform.SetParent(pivot, false);
        // The mesh is a unit cone: one metre long and one metre across at its end.
        float length = beamRange * visibleLength;
        float across = 2f * length * Mathf.Tan(beamAngle * 0.5f * 0.85f * Mathf.Deg2Rad);
        holder.transform.localScale = new Vector3(across, across, length);
        holder.AddComponent<MeshFilter>().sharedMesh = coneMesh;
        cone = holder.AddComponent<MeshRenderer>();
        cone.sharedMaterial = coneMaterial;
        cone.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cone.receiveShadows = false;
        cone.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        cone.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        var block = new MaterialPropertyBlock();
        block.SetColor("_Color", beamColor);
        block.SetFloat("_Intensity", beamOpacity);
        cone.SetPropertyBlock(block);
    }

    /// <summary>An open cone from its tip at the origin to a ring one metre across at z = 1; uv.y runs along it.</summary>
    private static Mesh MakeConeMesh()
    {
        const int sides = 40, rings = 16;
        var vertices = new Vector3[(sides + 1) * (rings + 1)];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings;
            for (int s = 0; s <= sides; s++)
            {
                float angle = s / (float)sides * Mathf.PI * 2f;
                var round = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                int i = r * (sides + 1) + s;
                vertices[i] = new Vector3(round.x * 0.5f * t, round.y * 0.5f * t, t);
                normals[i] = new Vector3(round.x, round.y, -0.5f).normalized;
                uvs[i] = new Vector2(s / (float)sides, t);
            }
        }
        var triangles = new int[sides * rings * 6];
        int k = 0;
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int a = r * (sides + 1) + s, b = a + sides + 1;
                triangles[k++] = a; triangles[k++] = b; triangles[k++] = a + 1;
                triangles[k++] = a + 1; triangles[k++] = b; triangles[k++] = b + 1;
            }
        var mesh = new Mesh { name = "Light beam cone", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
        mesh.RecalculateBounds();
        return mesh;
    }

    private void BuildSpecks()
    {
        var thrusters = GetComponentInChildren<RobotThrusterEffects>(true);
        Material material = thrusters != null ? thrusters.GlowMaterial : null;
        if (material == null) return;
        var holder = new GameObject("Beam Silt");
        holder.transform.SetParent(pivot, false);
        specks = holder.AddComponent<ParticleSystem>();
        specks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = specks.main;
        main.playOnAwake = false;
        main.loop = true;
        main.maxParticles = 400;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
        Color speck = beamColor;
        speck.a = 0.55f;
        main.startColor = speck;
        // Left hanging in the water as the robot moves on, like real silt.
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = specks.emission;
        emission.rateOverTime = 70f;
        var shape = specks.shape;
        shape.shapeType = ParticleSystemShapeType.ConeVolume;
        shape.angle = beamAngle * 0.4f;
        shape.radius = 0.05f;
        shape.length = Mathf.Min(16f, beamRange * 0.45f);
        var noise = specks.noise;
        noise.enabled = true;
        noise.strength = 0.12f;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.2f;
        var colour = specks.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var renderer = holder.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    public bool Use()
    {
        bool wasOn = IsOn;
        SetOn(!wasOn);
        // Turning on with an empty battery does nothing.
        if (IsOn != wasOn) GameAudio.Play(IsOn ? SoundId.LightOn : SoundId.LightOff, transform.position);
        return IsOn != wasOn;
    }

    public void Toggle() => Use();

    public void SwitchOff(bool quietly)
    {
        // Put away during a blackout, it stays off when the blackout lifts.
        onBeforeBlackout = false;
        if (!IsOn) return;
        SetOn(false);
        if (!quietly) GameAudio.Play(SoundId.LightOff, transform.position);
    }

    public void SetOn(bool on)
    {
        if (beam == null)
            return;
        // An empty battery cannot power the light, and nothing can in a blackout.
        if (on && (energySource == null || !energySource.HasEnergy || suppressed))
            on = false;
        bool was = beam.enabled;
        beam.enabled = on;
        if (glow != null)
            glow.enabled = on;
        if (cone != null)
            cone.enabled = on;
        if (specks != null && on != was)
        {
            if (on) specks.Play();
            // Switched off, the silt stops catching the light at once.
            else specks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
