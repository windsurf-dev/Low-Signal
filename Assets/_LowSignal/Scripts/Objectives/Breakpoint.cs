using System.Collections;
using UnityEngine;
using static HudStyle;

/// <summary>
/// A cracked wall, hatch or window that BOOST smashes through: when the robot rams it mid-burst it bursts into
/// tumbling pieces and its collider goes, opening the way. It's loud (RobotNoise), and remembered in LevelProgress,
/// so it stays broken after a checkpoint loads. The first time the robot comes close, a hint says to BOOST into it.
/// Put it on the wall object: its own colliders and renderers are what break.
/// </summary>
public class Breakpoint : MonoBehaviour
{
    [Tooltip("Names it in LevelProgress; keep it unique in the area.")]
    [SerializeField] private string id = "wall";
    [Tooltip("A window shatters like glass; anything else breaks like metal.")]
    [SerializeField] private bool glass;
    [Tooltip("How close the robot's surface must get to the wall while bursting, in metres.")]
    [SerializeField, Min(0f)] private float contactDistance = 0.9f;
    [Tooltip("Within this distance the BOOST hint shows (once).")]
    [SerializeField, Min(0f)] private float hintDistance = 7f;
    [SerializeField] private Material debrisMaterial;
    [SerializeField, Min(0)] private int debrisPieces = 14;
    [Tooltip("If set, it only gives way once this LevelProgress flag is set (until then it's just a wall, with no hint): "
        + "a window that must only break from inside, for instance.")]
    [SerializeField] private string requiredFlag = "";

    private Collider[] walls;
    private Renderer[] looks;
    private UnderwaterSwimController robot;
    private Collider robotBody;
    private LevelProgress progress;
    private bool hinted;

    public string Flag => "breakpoint:" + id;
    public bool IsBroken { get; private set; }
    /// <summary>Whether ramming it now would break it.</summary>
    public bool Breakable => !IsBroken && (string.IsNullOrEmpty(requiredFlag) || (progress != null && progress.Has(requiredFlag)));

    private void Awake()
    {
        walls = GetComponentsInChildren<Collider>();
        looks = GetComponentsInChildren<Renderer>();
    }

    private void Start()
    {
        progress = LevelProgress.For(this);
        progress.Restored += Restore;
        Restore();
    }

    private void OnDestroy()
    {
        if (progress != null) progress.Restored -= Restore;
    }

    private void Restore() => SetBroken(progress.Has(Flag));

    private void FixedUpdate()
    {
        if (!Breakable) return;
        if (robot == null)
        {
            robot = FindFirstObjectByType<UnderwaterSwimController>();
            robotBody = robot != null ? robot.GetComponent<Collider>() : null;
            if (robot == null) return;
        }
        Vector3 centre = robotBody != null ? robotBody.bounds.center : robot.transform.position;
        float radius = robotBody is CapsuleCollider capsule ? capsule.radius : 0.5f;
        float nearest = float.MaxValue;
        Vector3 nearestPoint = centre;
        foreach (Collider wall in walls)
        {
            if (wall == null || !wall.enabled) continue;
            Vector3 point = wall.ClosestPoint(centre);
            float d = Vector3.Distance(point, centre);
            if (d < nearest) { nearest = d; nearestPoint = point; }
        }
        if (!hinted && nearest < hintDistance)
        {
            hinted = true;
            HudToast.Show("STRUCTURE", "CRACKED " + (glass ? "WINDOW" : "PLATING"), "BOOST into it to break through", Amber, 3f, AbilityIcons.For(AbilityId.Boost));
        }
        // Ramming it: bursting, touching it, and heading into it.
        Vector3 toWall = nearestPoint - centre;
        bool heading = toWall.sqrMagnitude < 0.0001f || Vector3.Dot(toWall.normalized, robot.BurstDirection) > 0.2f;
        if (robot.IsBursting && nearest <= radius + contactDistance && heading) Smash();
    }

    /// <summary>Breaks it open, with the noise and the pieces; called when rammed (and by tests).</summary>
    public void Smash()
    {
        if (IsBroken) return;
        Vector3 at = Centre;
        SetBroken(true);
        progress?.Set(Flag);
        GameAudio.Play(glass ? SoundId.GlassBreak : SoundId.WallBreak, at);
        GameAudio.Play(SoundId.Debris, at, 0.8f);
        RobotNoise.Make(at, RobotNoise.SmashRadius);
        SpawnDebris(at);
    }

    private Vector3 Centre
    {
        get
        {
            Bounds b = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in looks)
            {
                if (r == null) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b.center;
        }
    }

    private void SetBroken(bool broken)
    {
        IsBroken = broken;
        foreach (Collider wall in walls) if (wall != null) wall.enabled = !broken;
        foreach (Renderer look in looks) if (look != null) look.enabled = !broken;
    }

    private void SpawnDebris(Vector3 at)
    {
        if (debrisPieces <= 0) return;
        Bounds size = new Bounds(at, Vector3.one);
        foreach (Renderer r in looks) if (r != null) size.Encapsulate(r.bounds);
        Vector3 push = robot != null ? robot.BurstDirection : transform.forward;
        for (int i = 0; i < debrisPieces; i++)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = "Debris";
            Destroy(piece.GetComponent<Collider>());
            piece.transform.position = at + Vector3.Scale(Random.insideUnitSphere, size.extents * 0.8f);
            piece.transform.rotation = Random.rotation;
            float s = Random.Range(0.15f, 0.55f) * (glass ? 0.6f : 1f);
            piece.transform.localScale = new Vector3(s, s * Random.Range(0.2f, 0.6f), s * Random.Range(0.6f, 1.4f));
            if (debrisMaterial != null) piece.GetComponent<Renderer>().sharedMaterial = debrisMaterial;
            StartCoroutine(Tumble(piece.transform, (push + Random.insideUnitSphere * 0.8f).normalized * Random.Range(3f, 8f), Random.insideUnitSphere * 360f));
        }
    }

    // Pieces drift on through the water, slowing and sinking, then are gone.
    private static IEnumerator Tumble(Transform piece, Vector3 velocity, Vector3 spin)
    {
        float life = Random.Range(2.5f, 4f);
        for (float t = 0f; t < life && piece != null; t += Time.deltaTime)
        {
            velocity = Vector3.Lerp(velocity, Vector3.down * 1.2f, Time.deltaTime * 1.5f);
            piece.position += velocity * Time.deltaTime;
            piece.Rotate(spin * Time.deltaTime, Space.World);
            if (t > life - 0.6f) piece.localScale *= 1f - Time.deltaTime * 3f;
            yield return null;
        }
        if (piece != null) Destroy(piece.gameObject);
    }
}
