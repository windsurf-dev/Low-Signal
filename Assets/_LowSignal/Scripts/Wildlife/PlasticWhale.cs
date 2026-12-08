using UnityEngine;

/// <summary>
/// A great whale crusted with plastic (caps, cups and bottle ends grown over it like barnacles) cruising slowly round a
/// wide loop high over the level, rising and falling a little as it goes. Its tail ("Tail", with "Flukes" under it)
/// beats, its flippers ("Flipper L/R") stir, and now and then it calls. Harmless, with no colliders; the wildlife
/// builder sets its loop where a whale-sized sphere swept all the way round touches nothing.
/// </summary>
public class PlasticWhale : MonoBehaviour
{
    [Tooltip("Centre of the loop it swims round.")]
    [SerializeField] private Vector3 centre;
    [SerializeField, Min(5f)] private float radius = 45f;
    [Tooltip("Metres it rises and falls round the loop.")]
    [SerializeField] private float rise = 4f;
    [SerializeField] private float speed = 2.6f;
    [SerializeField] private bool clockwise = true;
    [Tooltip("Seconds between its calls.")]
    [SerializeField] private Vector2 callEvery = new Vector2(18f, 40f);

    private Transform tail, flukes, flipperLeft, flipperRight;
    private Quaternion tailRest, flukesRest, leftRest, rightRest;
    private float angle, beat, nextCall;

    public Vector3 Centre => centre;
    public float Radius => radius;
    public float Rise => rise;
    public bool Clockwise => clockwise;

    /// <summary>The point on its loop at an angle (radians).</summary>
    public Vector3 PathPoint(float at) =>
        centre + new Vector3(Mathf.Cos(at) * radius, Mathf.Sin(at * 2f) * rise * 0.6f + Mathf.Sin(at + 1.3f) * rise * 0.4f, Mathf.Sin(at) * radius);

    /// <summary>Sets the loop (used by the builder) and puts the whale on it.</summary>
    public void SetPath(Vector3 loopCentre, float loopRadius, float loopRise, bool turnClockwise)
    {
        centre = loopCentre;
        radius = loopRadius;
        rise = loopRise;
        clockwise = turnClockwise;
        Place(0f);
    }

    private void Awake()
    {
        tail = transform.Find("Tail");
        flukes = tail != null ? tail.Find("Flukes") : null;
        flipperLeft = transform.Find("Flipper L");
        flipperRight = transform.Find("Flipper R");
        if (tail != null) tailRest = tail.localRotation;
        if (flukes != null) flukesRest = flukes.localRotation;
        if (flipperLeft != null) leftRest = flipperLeft.localRotation;
        if (flipperRight != null) rightRest = flipperRight.localRotation;
        Vector3 from = transform.position - centre;
        angle = Mathf.Atan2(from.z, from.x);
        nextCall = Time.time + Random.Range(4f, 12f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        angle += (clockwise ? -1f : 1f) * speed / radius * dt;
        Place(angle);

        beat += dt * Mathf.PI * 2f / 6.5f;
        if (tail != null) tail.localRotation = tailRest * Quaternion.Euler(Mathf.Sin(beat) * 7f, 0f, 0f);
        if (flukes != null) flukes.localRotation = flukesRest * Quaternion.Euler(Mathf.Sin(beat - 0.9f) * 16f, 0f, 0f);
        float stir = Mathf.Sin(beat * 0.5f + 0.6f) * 7f;
        if (flipperLeft != null) flipperLeft.localRotation = leftRest * Quaternion.Euler(0f, 0f, -stir);
        if (flipperRight != null) flipperRight.localRotation = rightRest * Quaternion.Euler(0f, 0f, stir);

        if (Time.time >= nextCall)
        {
            nextCall = Time.time + Random.Range(callEvery.x, callEvery.y);
            GameAudio.PlayAt(SoundId.WhaleCall, transform, 1f, Random.Range(0.85f, 1.1f));
        }
    }

    private void Place(float at)
    {
        float step = clockwise ? -0.02f : 0.02f;
        Vector3 here = PathPoint(at), ahead = PathPoint(at + step);
        Vector3 heading = ahead - here;
        // Banking a little into the turn.
        float bank = clockwise ? -7f : 7f;
        transform.SetPositionAndRotation(here, Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, bank));
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.6f, 0.8f, 1f, 0.6f);
        for (int i = 0; i < 64; i++) Gizmos.DrawLine(PathPoint(i * Mathf.PI / 32f), PathPoint((i + 1) * Mathf.PI / 32f));
    }
}
