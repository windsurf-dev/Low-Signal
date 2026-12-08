using UnityEngine;

/// <summary>
/// A drifting plastic bag that has taken to living like a jellyfish: its body ("Bag") pulses, each pulse lifting it a
/// little before it sinks back, and its handles and torn strips (children named "Strip...") trail and sway. It tumbles
/// slowly, wanders on the current and is pushed aside in the robot's wake. It has no colliders, but it stings: a robot
/// that comes within zapRange of it gets a little electric shock (a crackling bolt and a flash) that takes zapEnergy,
/// then the jelly needs a few seconds to charge again. Camouflage doesn't help: it's a reflex, not a hunt.
///
/// It never leaves the sphere of homeRadius round where it was placed; the wildlife builder checks that's open water.
/// </summary>
public class PlasticBagJelly : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float homeRadius = 3f;
    [Tooltip("Seconds between pulses.")]
    [SerializeField] private Vector2 pulseEvery = new Vector2(2.4f, 3.6f);
    [Tooltip("Upward speed each pulse gives it, in metres a second.")]
    [SerializeField] private float pulseLift = 0.35f;
    [Tooltip("Metres a second it sinks between pulses; about what each pulse lifts it, so it hangs in the water.")]
    [SerializeField] private float sinkSpeed = 0.1f;
    [SerializeField] private float driftSpeed = 0.18f;
    [Tooltip("Metres: the robot pushes it away within this distance.")]
    [SerializeField] private float wakeRadius = 2.6f;

    [Header("Sting")]
    [Tooltip("Metres from the jelly's middle to the robot's hull at which it zaps.")]
    [SerializeField, Min(0f)] private float zapRange = 1.3f;
    [Tooltip("Energy a zap takes, out of PlayerEnergy's maximum (100 by default).")]
    [SerializeField, Min(0f)] private float zapEnergy = 12f;
    [Tooltip("Seconds before this jelly can zap again.")]
    [SerializeField, Min(0.1f)] private float zapCooldown = 3f;
    [SerializeField] private Color zapColour = new Color(0.55f, 0.9f, 1f);

    // Any two zaps, by different jellies too, are at least this far apart, so a cluster can't drain the battery at once.
    private const float AnyZapGap = 0.8f;
    private const float BoltSeconds = 0.18f;
    private static float lastAnyZap = -100f;
    private static UnderwaterSwimController robot;
    private static Collider robotHull;
    private static PlayerEnergy robotEnergy;
    private static PowerFailure robotPower;
    private static float nextRobotLook;
    private static Material boltMaterial;

    private float lastZap = -100f;
    private LineRenderer bolt;
    private Light flash;

    private Transform bag;
    private Transform[] strips;
    private Quaternion[] stripRest;
    private Vector3[] stripHome;
    private Vector3 home, velocity, drift;
    private float clock, period, offset, spin, nextDrift;

    public Vector3 Home => home;
    /// <summary>Times this jelly has zapped the robot; for checks and tests.</summary>
    public int Zaps { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        lastAnyZap = -100f;
        robot = null;
        robotHull = null;
        robotEnergy = null;
        robotPower = null;
        nextRobotLook = 0f;
    }
    public float HomeRadius => homeRadius;

    private void Awake()
    {
        // Wherever it was placed, it drifts clear of the seabed below it.
        if (WildlifeKit.Ground(new Vector3(transform.position.x, transform.position.y + 60f, transform.position.z), 160f, out RaycastHit ground) &&
            transform.position.y < ground.point.y + homeRadius + 2f)
            transform.position = new Vector3(transform.position.x, ground.point.y + homeRadius + 2f, transform.position.z);
        home = transform.position;
        bag = transform.Find("Bag");
        var found = new System.Collections.Generic.List<Transform>();
        foreach (Transform child in transform) if (child.name.StartsWith("Strip")) found.Add(child);
        strips = found.ToArray();
        stripRest = new Quaternion[strips.Length];
        stripHome = new Vector3[strips.Length];
        for (int i = 0; i < strips.Length; i++)
        {
            stripRest[i] = strips[i].localRotation;
            stripHome[i] = strips[i].localPosition;
        }
        offset = Random.Range(0f, 100f);
        period = Random.Range(pulseEvery.x, pulseEvery.y);
        clock = Random.Range(0f, period);
        spin = Random.Range(-10f, 10f);
    }

    /// <summary>0 at rest to 1 fully squeezed: a quick squeeze, then a slow release.</summary>
    private static float Squeeze(float t) => t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f) : Mathf.SmoothStep(1f, 0f, (t - 0.25f) / 0.75f);

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float before = clock / period;
        clock += dt;
        if (clock >= period)
        {
            clock -= period;
            period = Random.Range(pulseEvery.x, pulseEvery.y);
        }
        float t = clock / period, squeeze = Squeeze(t);
        // Each squeeze adds pulseLift of upward speed in all, spread over the squeeze.
        if (t < 0.25f && before <= t) velocity += transform.up * (pulseLift * dt / (0.25f * period));

        if (Time.time >= nextDrift)
        {
            nextDrift = Time.time + Random.Range(4f, 9f);
            drift = Random.insideUnitSphere * driftSpeed;
            drift.y *= 0.4f;
        }
        Vector3 push = drift + Vector3.down * sinkSpeed;
        if (WildlifeRobot.TryGet(out Vector3 robot, out float robotSpeed))
        {
            Vector3 away = transform.position - robot;
            float distance = away.magnitude, reach = wakeRadius * (1f + Mathf.Clamp01(robotSpeed / 6f));
            if (distance < reach) push += away / (distance + 0.001f) * (1f - distance / reach) * (0.8f + robotSpeed * 0.3f);
        }
        Vector3 fromHome = transform.position - home;
        float over = fromHome.magnitude - homeRadius * 0.6f;
        if (over > 0f) push -= fromHome.normalized * over * 0.6f;

        velocity += (push - velocity) * Mathf.Min(1f, dt * 0.9f);
        Vector3 next = transform.position + velocity * dt;
        fromHome = next - home;
        float limit = homeRadius - 0.6f;
        if (fromHome.sqrMagnitude > limit * limit) next = home + fromHome.normalized * limit;
        transform.position = next;

        // Tumbling slowly, never quite upside down.
        float time = Time.time + offset;
        transform.rotation = Quaternion.Euler(Mathf.Sin(time * 0.31f) * 16f, time * spin, Mathf.Cos(time * 0.23f) * 14f);
        var shape = new Vector3(1f - 0.2f * squeeze, 1f + 0.14f * squeeze, 1f - 0.2f * squeeze);
        if (bag != null) bag.localScale = shape;
        for (int i = 0; i < strips.Length; i++)
        {
            // Hanging from the bag's mouth as it squeezes.
            strips[i].localPosition = Vector3.Scale(stripHome[i], shape);
            float lag = squeeze * 18f - Squeeze(Mathf.Repeat(t - 0.12f, 1f)) * 10f;
            strips[i].localRotation = stripRest[i] * Quaternion.Euler(Mathf.Sin(time * 1.3f + i * 1.7f) * 14f + lag, 0f, Mathf.Cos(time * 1.1f + i * 2.3f) * 11f);
        }
        Sting();
    }

    // ---------- Sting ----------

    private static bool FindRobot()
    {
        if (robot == null && Time.unscaledTime >= nextRobotLook)
        {
            nextRobotLook = Time.unscaledTime + 1f;
            robot = FindFirstObjectByType<UnderwaterSwimController>();
            robotHull = robot != null ? robot.GetComponent<Collider>() : null;
            robotEnergy = robot != null ? robot.GetComponent<PlayerEnergy>() : null;
            robotPower = robot != null ? robot.GetComponent<PowerFailure>() : null;
        }
        return robot != null && robot.isActiveAndEnabled && (robotPower == null || !robotPower.IsDead)
            && !ShallowsCrashIntro.IsPlaying && !GuardianIntroCutscene.IsPlaying;
    }

    private void Sting()
    {
        float since = Time.time - lastZap;
        if (since < BoltSeconds)
        {
            DrawBolt(1f - since / BoltSeconds);
            return;
        }
        if (bolt != null && bolt.enabled) bolt.enabled = false;
        if (flash != null && flash.enabled) flash.enabled = false;
        if (zapEnergy <= 0f || since < zapCooldown || Time.time - lastAnyZap < AnyZapGap || !FindRobot()) return;
        Vector3 middle = transform.position;
        Vector3 hull = robotHull != null ? robotHull.ClosestPoint(middle) : robot.transform.position;
        if (Vector3.Distance(middle, hull) > zapRange) return;

        lastZap = lastAnyZap = Time.time;
        Zaps++;
        float before = robotEnergy != null ? robotEnergy.CurrentEnergy : 0f;
        if (robotEnergy != null) robotEnergy.Consume(zapEnergy);
        float taken = robotEnergy != null ? before - robotEnergy.CurrentEnergy : 0f;
        // A little jolt away from the jelly, so a robot swimming through doesn't sit in it.
        var body = robot.GetComponent<Rigidbody>();
        if (body != null)
        {
            Vector3 away = hull - middle;
            away = away.sqrMagnitude < 0.0001f ? Vector3.up : away.normalized;
            body.linearVelocity += away * 3f;
        }
        GameAudio.Play(SoundId.ElectricShock, hull, 1f, Random.Range(0.92f, 1.06f));
        GameAudio.Play(SoundId.MetalHit, hull, 0.35f, 1.4f);
        FishThreatHUD.Zap(taken);
        DrawBolt(1f);
    }

    /// <summary>A jagged, flickering bolt from the jelly to the robot's hull, and a flash of light, fading out.</summary>
    private void DrawBolt(float strength)
    {
        if (bolt == null) BuildBolt();
        Vector3 from = transform.position;
        Vector3 to = robot != null ? (robotHull != null ? robotHull.ClosestPoint(from) : robot.transform.position) : from + Vector3.down;
        Vector3 along = to - from;
        Vector3 side = Vector3.Cross(along, Vector3.up);
        if (side.sqrMagnitude < 0.0001f) side = Vector3.right;
        side.Normalize();
        Vector3 lift = Vector3.Cross(side, along).normalized;
        int count = bolt.positionCount;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            // Jagged in the middle, pinned at both ends; a new shape every frame, so it crackles.
            float jag = Mathf.Sin(t * Mathf.PI) * 0.25f;
            bolt.SetPosition(i, from + along * t + side * Random.Range(-jag, jag) + lift * Random.Range(-jag, jag));
        }
        Color colour = zapColour;
        colour.a = strength;
        bolt.startColor = bolt.endColor = colour;
        bolt.widthMultiplier = 0.06f * (0.5f + strength);
        bolt.enabled = true;
        flash.transform.position = Vector3.Lerp(from, to, 0.5f);
        flash.intensity = 6f * strength;
        flash.enabled = true;
    }

    private void BuildBolt()
    {
        if (boltMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("UI/Default");
            boltMaterial = new Material(shader) { name = "Jelly zap" };
        }
        var holder = new GameObject("Zap");
        holder.transform.SetParent(transform, false);
        bolt = holder.AddComponent<LineRenderer>();
        bolt.useWorldSpace = true;
        bolt.positionCount = 9;
        bolt.sharedMaterial = boltMaterial;
        bolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bolt.receiveShadows = false;
        bolt.numCapVertices = 2;
        bolt.enabled = false;
        flash = new GameObject("Zap flash").AddComponent<Light>();
        flash.transform.SetParent(transform, false);
        flash.type = LightType.Point;
        flash.color = zapColour;
        flash.range = 6f;
        flash.shadows = LightShadows.None;
        flash.enabled = false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.9f, 0.9f, 1f, 0.5f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius);
        Gizmos.color = new Color(0.55f, 0.9f, 1f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, zapRange);
    }
}
