using UnityEngine;

/// <summary>
/// A school of small, harmless fish. They mill about a point in open water and wheel round together, scatter when the
/// robot comes through (further and faster if it's going fast), then gather again. Each fish is a body and a tail
/// ("Tail") that beats as it swims.
///
/// The fish have no colliders and never leave the sphere of homeRadius round the school's home; the wildlife builder
/// only puts a school where that sphere is open water, so they can't swim into anything.
/// </summary>
public class FishSchool : MonoBehaviour
{
    [Tooltip("One fish: a body facing +Z with a child named Tail, pivoted where it joins the body.")]
    [SerializeField] private GameObject fishPrefab;
    [SerializeField, Range(1, 80)] private int count = 24;
    [Tooltip("Metres. The fish never leave this sphere round where the school was placed.")]
    [SerializeField, Min(1f)] private float homeRadius = 5f;
    [SerializeField, Min(0.1f)] private float cruiseSpeed = 1.4f;
    [SerializeField, Min(0.1f)] private float fleeSpeed = 5f;
    [Tooltip("Metres: how near the robot comes before the fish dart away. Further when it's going fast.")]
    [SerializeField, Min(0.5f)] private float fleeRadius = 6f;
    [SerializeField] private Vector2 sizeRange = new Vector2(0.8f, 1.2f);
    [Tooltip("Tail beats, in radians a second, at cruising speed.")]
    [SerializeField] private float tailBeat = 10f;
    [Tooltip("Degrees the tail swings each way.")]
    [SerializeField] private float tailSwing = 24f;
    [Tooltip("Metres. Further than this from the camera the school is left still, lost in the murk.")]
    [SerializeField] private float activeDistance = 110f;
    [SerializeField] private int seed;

    private Transform[] fish;
    private Transform[] tails;
    private Vector3[] positions;
    private Vector3[] velocity;
    private Vector3[] slot;
    private float[] phase;
    private float[] pace;
    private Vector3 home, goal, goalTarget;
    private float nextGoal, alarm;

    public Vector3 Home => home;
    public float HomeRadius => homeRadius;
    public int Count => fish != null ? fish.Length : 0;
    public Transform Fish(int index) => fish[index];
    /// <summary>0 calm to 1 fleeing hard.</summary>
    public float Alarm => alarm;

    private void Awake()
    {
        home = transform.position;
        goal = goalTarget = home;
        if (fishPrefab == null)
        {
            Debug.LogWarning(name + " has no fish to school.", this);
            enabled = false;
            return;
        }
        var random = new System.Random(seed != 0 ? seed : name.GetHashCode());
        float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        fish = new Transform[count];
        tails = new Transform[count];
        positions = new Vector3[count];
        velocity = new Vector3[count];
        slot = new Vector3[count];
        phase = new float[count];
        pace = new float[count];
        float heading = Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            // A loose, flattened ball: each fish keeps to its own place in it.
            Vector3 inBall = Quaternion.Euler(0f, Range(0f, 360f), 0f) * new Vector3(0f, 0f, Mathf.Sqrt(Range(0f, 1f)));
            slot[i] = new Vector3(inBall.x * homeRadius * 0.32f, Range(-1f, 1f) * homeRadius * 0.14f, inBall.z * homeRadius * 0.32f);
            Vector3 at = home + slot[i] + new Vector3(Range(-0.3f, 0.3f), Range(-0.2f, 0.2f), Range(-0.3f, 0.3f));
            Vector3 forward = Quaternion.Euler(0f, heading + Range(-15f, 15f), 0f) * Vector3.forward;
            var made = Instantiate(fishPrefab, at, Quaternion.LookRotation(forward), transform);
            made.name = fishPrefab.name + " " + (i + 1);
            made.transform.localScale = Vector3.one * Range(sizeRange.x, sizeRange.y);
            fish[i] = made.transform;
            tails[i] = made.transform.Find("Tail");
            positions[i] = at;
            velocity[i] = forward * cruiseSpeed;
            phase[i] = Range(0f, Mathf.PI * 2f);
            pace[i] = Range(0.85f, 1.15f);
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || fish == null) return;
        var view = Camera.main;
        if (view != null && (view.transform.position - home).sqrMagnitude > activeDistance * activeDistance) return;

        bool robotNear = WildlifeRobot.TryGet(out Vector3 robot, out float robotSpeed);
        float reach = fleeRadius * (1f + Mathf.Clamp01(robotSpeed / 8f) * 0.6f);

        // Where the school is heading: somewhere new now and then, or away from the robot.
        if (Time.time >= nextGoal)
        {
            nextGoal = Time.time + Random.Range(3f, 7f);
            goalTarget = home + Random.insideUnitSphere * homeRadius * 0.4f;
            goalTarget.y = Mathf.Lerp(home.y, goalTarget.y, 0.4f);
        }
        if (robotNear && (robot - goal).sqrMagnitude < (reach + homeRadius) * (reach + homeRadius))
        {
            Vector3 away = home - robot;
            away.y *= 0.3f;
            if (away.sqrMagnitude < 0.01f) away = Vector3.right;
            goalTarget = home + away.normalized * homeRadius * 0.45f;
        }
        goal = Vector3.MoveTowards(goal, goalTarget, dt * cruiseSpeed);
        alarm = Mathf.MoveTowards(alarm, 0f, dt * 0.3f);

        for (int i = 0; i < fish.Length; i++) positions[i] = fish[i].position;
        float limit = homeRadius - 0.3f;
        for (int i = 0; i < fish.Length; i++)
        {
            Vector3 p = positions[i], v = velocity[i];
            Vector3 steer = (goal + slot[i] - p) * 0.7f;

            // Keep apart from the nearest, and swim the way the neighbours swim.
            Vector3 apart = Vector3.zero, along = Vector3.zero;
            int neighbours = 0;
            for (int j = 0; j < fish.Length; j++)
            {
                if (j == i) continue;
                Vector3 d = p - positions[j];
                float square = d.sqrMagnitude;
                if (square < 0.25f) apart += d / (square + 0.02f);
                if (square < 2.25f) { along += velocity[j]; neighbours++; }
            }
            steer += apart * 0.25f;
            if (neighbours > 0) steer += (along / neighbours - v) * 0.9f;

            float top = cruiseSpeed * pace[i];
            if (robotNear)
            {
                Vector3 away = p - robot;
                float distance = away.magnitude;
                if (distance < reach)
                {
                    float push = 1f - distance / reach;
                    steer += away / (distance + 0.001f) * (push * push * 40f);
                    alarm = Mathf.Max(alarm, push);
                }
            }
            top = Mathf.Lerp(top, fleeSpeed * pace[i], alarm);

            // Back toward home well before the edge.
            Vector3 fromHome = p - home;
            float over = fromHome.magnitude - homeRadius * 0.75f;
            if (over > 0f) steer -= fromHome.normalized * over * 8f;

            v += steer * dt;
            v.y -= v.y * Mathf.Min(1f, dt * 1.2f);
            float speed = v.magnitude, slowest = top * 0.35f;
            if (speed > top) v *= top / speed;
            else if (speed < slowest) v = (speed > 0.0001f ? v / speed : fish[i].forward) * slowest;
            p += v * dt;
            fromHome = p - home;
            if (fromHome.sqrMagnitude > limit * limit) p = home + fromHome.normalized * limit;

            positions[i] = p;
            velocity[i] = v;
            fish[i].position = p;
            if (v.sqrMagnitude > 0.0001f) fish[i].rotation = Quaternion.Slerp(fish[i].rotation, Quaternion.LookRotation(v), Mathf.Min(1f, dt * 6f));
            phase[i] += dt * tailBeat * (0.5f + v.magnitude / cruiseSpeed * 0.5f);
            if (tails[i] != null) tails[i].localRotation = Quaternion.Euler(0f, Mathf.Sin(phase[i]) * tailSwing, 0f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.5f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius);
    }
}
