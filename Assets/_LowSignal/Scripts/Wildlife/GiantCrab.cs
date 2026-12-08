using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A giant crab picking its way over the seabed, sideways as crabs do: it ambles between spots near where it was put,
/// stops to pick at the silt with its claws, and when the robot comes close it rears up with its claws raised and
/// scuttles off. Harmless, with no colliders of its own.
///
/// It follows the ground under it (a ray down) and won't walk into anything steep or over a drop. Its legs are
/// animated from code: children of "Body" named "Leg ..." each with a "Knee", and "Arm ..." each with a "Claw/Pincer".
/// </summary>
public class GiantCrab : MonoBehaviour
{
    [Tooltip("Metres: it wanders within this far of where it was placed.")]
    [SerializeField, Min(1f)] private float homeRadius = 7f;
    [SerializeField] private float walkSpeed = 0.55f;
    [SerializeField] private float scuttleSpeed = 2.2f;
    [Tooltip("Metres: how near the robot comes before it scuttles off. Further when the robot is going fast.")]
    [SerializeField] private float shyRadius = 4.5f;
    [Tooltip("Height of the body above the ground.")]
    [SerializeField] private float bodyHeight = 0.7f;

    private sealed class Limb
    {
        public Transform hip, knee;
        public Quaternion hipRest, kneeRest;
        public float phase;
    }

    private Transform body;
    private readonly List<Limb> legs = new List<Limb>();
    private readonly List<Limb> arms = new List<Limb>();
    private readonly List<Transform> pincers = new List<Transform>();
    private readonly List<Quaternion> pincerRest = new List<Quaternion>();
    private Vector3 home, target, up = Vector3.up;
    private float gait, stride, rest, scared, nextCheck, nip, rear;
    private bool walking;
    // The model's size: distances and speeds above are for a crab at scale 1.
    private float size = 1f;
    // A big crab ranges a little wider, but not so far it wanders off its patch of seabed.
    private float Roam => Mathf.Min(size, 2.5f);
    // ...and moves with a heavier, slower stride than its size alone would give.
    private float Pace => Mathf.Pow(size, 0.75f);
    private Vector3 bodyRest;
    private static readonly RaycastHit[] hits = new RaycastHit[16];

    public Vector3 Home => home;
    public float HomeRadius => homeRadius * Roam;
    public bool Scared => scared > 0f;

    private void Awake()
    {
        home = target = transform.position;
        size = Mathf.Max(0.1f, transform.lossyScale.x);
        body = transform.Find("Body");
        if (body == null)
        {
            Debug.LogWarning(name + " has no Body.", this);
            enabled = false;
            return;
        }
        bodyRest = body.localPosition;
        int index = 0;
        foreach (Transform child in body)
        {
            bool leg = child.name.StartsWith("Leg"), arm = child.name.StartsWith("Arm");
            if (!leg && !arm) continue;
            var knee = child.Find("Knee") ?? child.Find("Claw");
            var limb = new Limb { hip = child, knee = knee, hipRest = child.localRotation, kneeRest = knee != null ? knee.localRotation : Quaternion.identity };
            // Alternate legs step together: first and third on one side with second and fourth on the other.
            int number = child.name.Length > 0 && char.IsDigit(child.name[child.name.Length - 1]) ? child.name[child.name.Length - 1] - '0' : index;
            limb.phase = ((number + (child.name.Contains(" L") ? 1 : 0)) % 2) * Mathf.PI;
            if (leg) { legs.Add(limb); index++; }
            else
            {
                arms.Add(limb);
                var pincer = child.Find("Claw/Pincer");
                if (pincer != null) { pincers.Add(pincer); pincerRest.Add(pincer.localRotation); }
            }
        }
        rest = Random.Range(1f, 4f);
        nip = Random.Range(2f, 6f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || body == null) return;

        // The robot coming close sends it scuttling off, claws up.
        if (WildlifeRobot.TryGet(out Vector3 robot, out float robotSpeed))
        {
            Vector3 away = transform.position - robot;
            away.y = 0f;
            if (away.magnitude < shyRadius * size * (1f + Mathf.Clamp01(robotSpeed / 8f) * 0.5f))
            {
                if (scared <= 0f || Time.time >= nextCheck)
                {
                    Vector3 flee = transform.position + (away.sqrMagnitude > 0.01f ? away.normalized : transform.right) * 4f * size;
                    Vector3 offset = Vector3.ClampMagnitude(flee - home, homeRadius * Roam * 0.9f);
                    target = home + offset;
                    walking = true;
                }
                scared = 2.5f;
            }
        }
        scared = Mathf.Max(0f, scared - dt);
        rear = Mathf.MoveTowards(rear, scared > 0f ? 1f : 0f, dt * 3f);

        float speed = 0f;
        if (!walking)
        {
            rest -= dt;
            if (rest <= 0f) PickTarget();
        }
        else
        {
            Vector3 to = target - transform.position;
            to -= Vector3.Dot(to, up) * up;
            if (to.magnitude < 0.3f * size)
            {
                walking = false;
                rest = Random.Range(2f, 6f);
            }
            else
            {
                Vector3 direction = to.normalized;
                // Face across the way it's going, whichever side is nearer.
                Vector3 facing = Vector3.Cross(direction, up);
                if (Vector3.Dot(facing, transform.forward) < 0f) facing = -facing;
                Quaternion turn = Quaternion.LookRotation(facing, up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, turn, (scared > 0f ? 160f : 50f) * dt);
                float lined = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(direction, transform.right)) * 1.4f - 0.4f);
                speed = (scared > 0f ? scuttleSpeed : walkSpeed) * Pace * lined;
                if (Time.time >= nextCheck)
                {
                    nextCheck = Time.time + 0.25f;
                    if (Blocked(direction)) { walking = false; rest = Random.Range(0.5f, 1.5f); speed = 0f; }
                }
                transform.position += direction * (speed * dt);
            }
        }

        // Settle onto the ground under it.
        if (Ground(transform.position, out RaycastHit ground))
        {
            Vector3 position = transform.position;
            position.y = Mathf.Lerp(position.y, ground.point.y, Mathf.Min(1f, dt * 8f));
            transform.position = position;
            Vector3 normal = Vector3.Angle(ground.normal, Vector3.up) > 25f ? Vector3.Slerp(Vector3.up, ground.normal, 25f / Vector3.Angle(ground.normal, Vector3.up)) : ground.normal;
            up = Vector3.Slerp(up, normal, Mathf.Min(1f, dt * 3f));
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, up);
            if (forward.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(forward, up);
        }

        Animate(dt, speed);
    }

    private void Animate(float dt, float speed)
    {
        stride = Mathf.MoveTowards(stride, speed > 0.01f ? 1f : 0f, dt * 4f);
        gait += dt * Mathf.PI * 2f * Mathf.Max(speed, 0.2f * size) / (0.45f * size);
        float idle = Time.time;
        foreach (var leg in legs)
        {
            float phase = gait + leg.phase;
            float lift = Mathf.Max(0f, Mathf.Cos(phase)) * 20f * stride + Mathf.Sin(idle * 0.7f + leg.phase) * 1.5f;
            float swing = Mathf.Sin(phase) * 9f * stride;
            float reach = Mathf.Sin(phase) * 14f * stride;
            leg.hip.localRotation = leg.hipRest * Quaternion.Euler(0f, swing, lift + rear * 6f);
            if (leg.knee != null) leg.knee.localRotation = leg.kneeRest * Quaternion.Euler(0f, 0f, reach - lift * 0.5f + rear * 10f);
        }
        // Picking at the silt now and then while it rests.
        nip -= dt;
        float pick = 0f;
        if (nip < 0f)
        {
            pick = Mathf.Sin(Mathf.Clamp01(-nip / 1.2f) * Mathf.PI);
            if (nip < -1.2f) nip = Random.Range(2.5f, 7f);
        }
        for (int i = 0; i < arms.Count; i++)
        {
            var arm = arms[i];
            float sway = Mathf.Sin(idle * 1.1f + i * 1.9f) * 4f;
            float side = i % 2 == 0 ? 1f : -1f;
            float dip = (i == 0 ? pick : 0f) * -22f;
            arm.hip.localRotation = arm.hipRest * Quaternion.Euler(0f, sway * side, dip + rear * 38f);
            if (arm.knee != null) arm.knee.localRotation = arm.kneeRest * Quaternion.Euler(0f, 0f, rear * 22f - dip * 0.5f);
        }
        for (int i = 0; i < pincers.Count; i++)
        {
            float open = rear > 0f ? (0.5f + 0.5f * Mathf.Sin(Time.time * 9f + i)) * rear : (i == 0 ? pick : 0f);
            pincers[i].localRotation = pincerRest[i] * Quaternion.Euler(0f, 0f, open * 28f);
        }
        body.localPosition = bodyRest + Vector3.up * (bodyHeight * 0.06f * Mathf.Abs(Mathf.Sin(gait)) * stride + rear * bodyHeight * 0.25f);
    }

    private void PickTarget()
    {
        for (int tries = 0; tries < 6; tries++)
        {
            Vector2 offset = Random.insideUnitCircle * homeRadius * Roam;
            Vector3 candidate = home + new Vector3(offset.x, 0f, offset.y);
            if ((candidate - transform.position).magnitude < 1.5f * size) continue;
            target = candidate;
            walking = true;
            return;
        }
        rest = Random.Range(1f, 3f);
    }

    /// <summary>Anything steep in the way, or no footing a little ahead.</summary>
    private bool Blocked(Vector3 direction)
    {
        Vector3 from = transform.position + up * ((bodyHeight + 0.3f) * size);
        if (Cast(new Ray(from, direction), 0.6f * size, 1.4f * size, out RaycastHit wall) && wall.normal.y < 0.7f) return true;
        if (!Ground(transform.position + direction * 1.2f * size, out RaycastHit ahead)) return true;
        return ahead.normal.y < 0.75f || Mathf.Abs(ahead.point.y - transform.position.y) > 1.2f * size;
    }

    private bool Ground(Vector3 at, out RaycastHit ground) => Cast(new Ray(at + Vector3.up * 2.5f * size, Vector3.down), 0f, 6f * size, out ground);

    /// <summary>The nearest hit on something fixed (not the robot or another fish), ignoring triggers.</summary>
    private static bool Cast(Ray ray, float radius, float distance, out RaycastHit nearest)
    {
        int count = radius > 0f
            ? Physics.SphereCastNonAlloc(ray, radius, hits, distance, ~0, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(ray, hits, distance, ~0, QueryTriggerInteraction.Ignore);
        nearest = default;
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            // The seabed and wreck have no rigidbodies; the robot and the fish do.
            if (hits[i].collider.attachedRigidbody != null) continue;
            if (hits[i].distance <= 0f && hits[i].point == Vector3.zero) continue;
            if (hits[i].distance < best) { best = hits[i].distance; nearest = hits[i]; }
        }
        return best < float.MaxValue;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0.3f, 0.5f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius * Mathf.Min(2.5f, Mathf.Max(0.1f, transform.lossyScale.x)));
    }
}
