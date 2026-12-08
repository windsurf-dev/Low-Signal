using UnityEngine;

/// <summary>
/// A drifting plastic bag that has taken to living like a jellyfish: its body ("Bag") pulses, each pulse lifting it a
/// little before it sinks back, and its handles and torn strips (children named "Strip...") trail and sway. It tumbles
/// slowly, wanders on the current and is pushed aside in the robot's wake. Harmless, with no colliders.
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

    private Transform bag;
    private Transform[] strips;
    private Quaternion[] stripRest;
    private Vector3[] stripHome;
    private Vector3 home, velocity, drift;
    private float clock, period, offset, spin, nextDrift;

    public Vector3 Home => home;
    public float HomeRadius => homeRadius;

    private void Awake()
    {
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
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.9f, 0.9f, 1f, 0.5f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius);
    }
}
