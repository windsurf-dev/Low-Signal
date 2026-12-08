using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A green sea turtle with a six-pack ring caught round its shell, gliding slow, wide loops through open water about
/// where it was placed. Its front flippers beat in long strokes, the back ones steer; when the robot comes close it
/// banks away, unhurried. Harmless, with no colliders. It builds its own model when the level loads (WildlifeKit),
/// tinting copies of `paint` (any URP Lit material).
/// </summary>
public class SeaTurtle : MonoBehaviour
{
    [SerializeField] private Material paint;
    [Tooltip("Metres: it swims within this far of where it was placed.")]
    [SerializeField, Min(2f)] private float homeRadius = 7f;
    [SerializeField] private float cruiseSpeed = 0.9f;
    [SerializeField] private float shySpeed = 1.7f;
    [Tooltip("Metres: how near the robot comes before it banks away.")]
    [SerializeField] private float shyRadius = 4f;
    [Tooltip("Degrees a second it turns.")]
    [SerializeField] private float turnRate = 28f;

    private static Mesh shellMesh, headMesh, flipperRight, flipperLeft, rearRight, rearLeft;

    private Transform model, head, frontRight, frontLeft, backRight, backLeft;
    private Quaternion headRest, frRest, flRest, brRest, blRest;
    private Vector3 home, target;
    private float speed, stroke, retarget, nextCheck, shy;

    public Vector3 Home => home;
    public float HomeRadius => homeRadius;
    public bool Shy => shy > 0f;

    private void Awake()
    {
        home = transform.position;
        Build();
        speed = cruiseSpeed;
        PickTarget();
    }

    private void Build()
    {
        if (shellMesh == null)
        {
            // Parts: 0 shell, 1 belly plate, 2 scutes, 3 eyes, 4 skin, 5 plastic ring.
            var shell = new WildlifeKit.Kit(6);
            shell.Use(0).Ellipsoid(new Vector3(0f, 0.04f, 0f), new Vector3(0.42f, 0.2f, 0.56f), 9, 20, null, p => { if (p.y < 0f) p.y *= 0.3f; return p; });
            shell.Use(1).Ellipsoid(new Vector3(0f, -0.01f, 0.02f), new Vector3(0.36f, 0.06f, 0.48f), 5, 16);
            shell.Use(2);
            foreach (float z in new[] { -0.28f, -0.02f, 0.24f }) shell.Ellipsoid(new Vector3(0f, 0.225f, z), new Vector3(0.12f, 0.03f, 0.12f), 4, 10);
            foreach (float side in new[] { -1f, 1f })
                foreach (float z in new[] { -0.2f, 0.12f })
                    shell.Ellipsoid(new Vector3(side * 0.23f, 0.17f, z), new Vector3(0.11f, 0.03f, 0.13f), 4, 10, Quaternion.Euler(0f, 0f, -side * 28f));
            // The six-pack ring: one loop pulled tight round its middle, two more caught over the shell.
            shell.Use(5);
            var band = new List<Vector3>();
            var thick = new List<float>();
            for (int i = 0; i <= 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                float y = Mathf.Sin(a);
                band.Add(new Vector3(Mathf.Cos(a) * 0.425f, 0.03f + y * (y > 0f ? 0.205f : 0.07f), 0.16f));
                thick.Add(0.016f);
            }
            shell.Tube(band, thick, 5, false, false);
            shell.Torus(new Vector3(0.13f, 0.215f, 0.17f), new Vector3(0.15f, 1f, 0f), 0.085f, 0.013f, 14, 5);
            shell.Torus(new Vector3(-0.1f, 0.218f, 0.2f), new Vector3(-0.12f, 1f, 0.05f), 0.08f, 0.013f, 14, 5);
            shellMesh = shell.Build("Sea turtle shell");

            var h = new WildlifeKit.Kit(6);
            h.Use(4).Tube(new Vector3(0f, -0.01f, -0.14f), new Vector3(0f, 0.01f, 0.08f), 0.085f, 0.075f, 10, false, false);
            h.Ellipsoid(new Vector3(0f, 0.02f, 0.15f), new Vector3(0.095f, 0.075f, 0.13f), 6, 12);
            h.Use(3);
            foreach (float side in new[] { -1f, 1f }) h.Ellipsoid(new Vector3(side * 0.072f, 0.045f, 0.2f), Vector3.one * 0.02f, 4, 8);
            headMesh = h.Build("Sea turtle head");

            Mesh Flipper(float side, Vector3 radii, string name)
            {
                var kit = new WildlifeKit.Kit(6);
                kit.Use(4).Ellipsoid(new Vector3(side * radii.x * 0.92f, 0f, 0f), radii, 5, 12, null, p =>
                {
                    // Tapering to a point at the tip, broad at the root, with a swept trailing edge.
                    float t = Mathf.Clamp01((p.x * side + radii.x) / (2f * radii.x));
                    p.z *= Mathf.Lerp(1.1f, 0.45f, t);
                    p.z -= t * t * radii.z * 0.6f;
                    return p;
                });
                return kit.Build(name);
            }
            flipperRight = Flipper(1f, new Vector3(0.34f, 0.022f, 0.1f), "Sea turtle flipper R");
            flipperLeft = Flipper(-1f, new Vector3(0.34f, 0.022f, 0.1f), "Sea turtle flipper L");
            rearRight = Flipper(1f, new Vector3(0.13f, 0.02f, 0.08f), "Sea turtle rear flipper R");
            rearLeft = Flipper(-1f, new Vector3(0.13f, 0.02f, 0.08f), "Sea turtle rear flipper L");
        }

        var colours = new[]
        {
            WildlifeKit.Paint(paint, new Color(0.24f, 0.2f, 0.11f), 0.55f), WildlifeKit.Paint(paint, new Color(0.78f, 0.7f, 0.46f), 0.3f),
            WildlifeKit.Paint(paint, new Color(0.33f, 0.26f, 0.13f), 0.6f), WildlifeKit.Paint(paint, new Color(0.02f, 0.02f, 0.02f), 0.9f),
            WildlifeKit.Paint(paint, new Color(0.36f, 0.38f, 0.28f), 0.35f), WildlifeKit.Paint(paint, new Color(0.86f, 0.9f, 0.88f), 0.85f),
        };
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        WildlifeKit.Part(model, "Shell", shellMesh, colours, Vector3.zero, Quaternion.identity, true);
        head = WildlifeKit.Part(model, "Head", headMesh, colours, new Vector3(0f, 0.02f, 0.58f), Quaternion.identity);
        frontRight = WildlifeKit.Part(model, "Flipper R", flipperRight, colours, new Vector3(0.3f, 0f, 0.3f), Quaternion.Euler(0f, 28f, 0f));
        frontLeft = WildlifeKit.Part(model, "Flipper L", flipperLeft, colours, new Vector3(-0.3f, 0f, 0.3f), Quaternion.Euler(0f, -28f, 0f));
        backRight = WildlifeKit.Part(model, "Rear flipper R", rearRight, colours, new Vector3(0.22f, -0.01f, -0.44f), Quaternion.Euler(0f, 62f, 0f));
        backLeft = WildlifeKit.Part(model, "Rear flipper L", rearLeft, colours, new Vector3(-0.22f, -0.01f, -0.44f), Quaternion.Euler(0f, -62f, 0f));
        headRest = head.localRotation;
        frRest = frontRight.localRotation;
        flRest = frontLeft.localRotation;
        brRest = backRight.localRotation;
        blRest = backLeft.localRotation;
    }

    private void PickTarget()
    {
        Vector2 flat = Random.insideUnitCircle * homeRadius;
        target = home + new Vector3(flat.x, Random.Range(-0.3f, 0.3f) * homeRadius, flat.y);
        retarget = Random.Range(8f, 14f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // The robot close: bank away from it, staying near home.
        if (WildlifeRobot.TryGet(out Vector3 robot, out float robotSpeed)
            && (robot - transform.position).magnitude < shyRadius * (1f + Mathf.Clamp01(robotSpeed / 8f) * 0.5f))
        {
            if (shy <= 0f)
            {
                Vector3 away = transform.position - robot;
                target = home + Vector3.ClampMagnitude(transform.position + away.normalized * 6f - home, homeRadius);
                retarget = 6f;
            }
            shy = 3f;
        }
        shy = Mathf.Max(0f, shy - dt);

        retarget -= dt;
        if (retarget <= 0f || (target - transform.position).magnitude < 1.5f) PickTarget();
        // Something ahead: turn back toward the middle of its patch, which is open water.
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.3f;
            if (WildlifeKit.Blocked(transform.position, transform.forward, 0.55f, 2.8f))
            {
                target = home + Random.insideUnitSphere * homeRadius * 0.3f;
                retarget = 5f;
            }
        }

        Vector3 to = target - transform.position;
        if (to.sqrMagnitude > 0.01f)
        {
            Vector3 want = to.normalized;
            // No steeper than 30 degrees up or down.
            float flat = new Vector2(want.x, want.z).magnitude;
            if (Mathf.Abs(want.y) > 0.5f && flat > 0.001f)
                want = new Vector3(want.x / flat * 0.866f, Mathf.Sign(want.y) * 0.5f, want.z / flat * 0.866f);
            else if (flat <= 0.001f) want = transform.forward;
            Quaternion facing = Quaternion.LookRotation(want, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, turnRate * (shy > 0f ? 1.6f : 1f) * dt);
        }
        speed = Mathf.MoveTowards(speed, shy > 0f ? shySpeed : cruiseSpeed, dt * 0.8f);
        transform.position += transform.forward * (speed * dt);

        // Long beats of the front flippers, a little quicker when it's hurrying; the back ones trim.
        stroke += dt * Mathf.PI * 2f * 0.32f * (speed / Mathf.Max(0.1f, cruiseSpeed));
        float beat = Mathf.Sin(stroke), feather = Mathf.Cos(stroke);
        frontRight.localRotation = frRest * Quaternion.Euler(feather * 14f, 0f, beat * 34f);
        frontLeft.localRotation = flRest * Quaternion.Euler(feather * 14f, 0f, -beat * 34f);
        backRight.localRotation = brRest * Quaternion.Euler(0f, Mathf.Sin(stroke * 0.5f) * 10f, beat * 8f);
        backLeft.localRotation = blRest * Quaternion.Euler(0f, -Mathf.Sin(stroke * 0.5f) * 10f, -beat * 8f);
        head.localRotation = headRest * Quaternion.Euler(Mathf.Sin(stroke * 0.5f + 1f) * 4f, Mathf.Sin(Time.time * 0.31f) * 9f, 0f);
        model.localPosition = Vector3.up * (-beat * 0.025f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.9f, 0.6f, 0.5f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, homeRadius);
    }
}
