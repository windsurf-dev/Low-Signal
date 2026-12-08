using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A level's way out as a short cutscene, on its LevelExit. When the robot reaches the exit with the area's goal done,
/// the controls and HUD go, the robot turns to face its heading, and the internal system speaks (a MissionBriefing
/// transmission; level 2's says there's an underwater city nearby). Then the robot swims off that way (on the swim
/// controller's autopilot) while the camera holds back and watches it go, the screen fades to black (ScreenFade) and
/// LevelExit travels on. The next area fades back in once it is ready.
/// </summary>
[RequireComponent(typeof(LevelExit))]
public class ExitCutscene : MonoBehaviour
{
    [Tooltip("What the internal system says on the way out (Audio/Voice/city_briefing.wav for level 2).")]
    [SerializeField] private Transmission transmission = new Transmission
    {
        voice = SoundId.CityBriefing,
        lines = new[] { "Data entry secured.", "Additional data entries detected.", "Sonar contact. Structures, close by: an underwater city.", "Head for it." },
        starts = new[] { 0.35f, 2.24f, 4.70f, 11.03f },
        length = 12.18f,
    };
    [Tooltip("Where the robot swims off to: a point out in open water, clear of the wreck (the level builder places it).")]
    [SerializeField] private Transform heading;
    [Tooltip("Seconds hovering, turning to face the heading, before the voice.")]
    [SerializeField, Min(0f)] private float settleSeconds = 1f;
    [Tooltip("Seconds swimming off before the screen starts to fade (it carries on swimming as it fades).")]
    [SerializeField, Min(0f)] private float swimSeconds = 2.5f;
    [SerializeField, Min(0.05f)] private float fadeOutSeconds = 1.5f;
    [Tooltip("Seconds for the next area to fade in, once it's ready.")]
    [SerializeField, Min(0.05f)] private float fadeInSeconds = 1.5f;
    [Tooltip("Where the camera watches from, from the robot: metres to the side, up, and back from the heading. It comes "
        + "in closer if something is in the way, and tries the other side first if that side is blocked.")]
    [SerializeField] private Vector3 cameraOffset = new Vector3(4.5f, 1.6f, 3f);
    [Tooltip("Seconds for the camera to move from where it was to where it watches from.")]
    [SerializeField, Min(0.05f)] private float cameraMoveSeconds = 1.6f;

    private const float CameraRadius = 0.3f;

    /// <summary>True from the robot reaching the exit until the next area has loaded (or the travel failed).</summary>
    public static bool IsPlaying { get; private set; }
    /// <summary>"Settle", "Voice", "Swim", "Fade" or "Travel" while playing, else empty; for checks and tests.</summary>
    public static string Stage { get; private set; } = "";

    private UnderwaterSwimController robot;
    private Transform view;
    private Collider robotBody;
    private readonly List<Behaviour> paused = new List<Behaviour>();
    private readonly List<Canvas> hidden = new List<Canvas>();
    private bool lookWasBlocked, tookControl, holdCamera;
    private Vector3 cameraFrom, cameraSpot, lookPoint, lookVelocity;
    private Quaternion cameraFromRotation;
    private float cameraAge;
    private int side = 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPlaying = false;
        Stage = "";
    }

    /// <summary>The way the robot leaves: toward the heading, or straight on without one.</summary>
    public Vector3 Way(Vector3 from) =>
        heading != null && (heading.position - from).sqrMagnitude > 1f ? (heading.position - from).normalized : transform.forward;

    public Transform Heading => heading;

    /// <summary>Plays the cutscene, then calls travel (LevelExit's); if that fails, the robot gets its controls back.</summary>
    public void Play(Func<bool> travel)
    {
        if (IsPlaying) return;
        StartCoroutine(Run(travel));
    }

    private IEnumerator Run(Func<bool> travel)
    {
        IsPlaying = true;
        robot = FindFirstObjectByType<UnderwaterSwimController>();
        Camera camera = robot != null ? robot.GetComponentInChildren<Camera>() : null;
        if (robot == null || camera == null || !robot.isActiveAndEnabled)
        {
            Finish(travel());
            yield break;
        }
        view = camera.transform;
        robotBody = robot.GetComponent<Collider>();
        TakeControl();

        Stage = "Settle";
        robot.SetAutopilot(Way(Centre), false);
        yield return Seconds(settleSeconds);

        Stage = "Voice";
        if (MissionBriefing.Play(transmission, false))
        {
            // Paused with the game, like the voice; a little longer than the voice in case its clip is missing.
            for (float waited = 0f; MissionBriefing.IsPlaying && waited < transmission.length + 4f; waited += Time.deltaTime)
            {
                robot.SetAutopilot(Way(Centre), false);
                yield return null;
            }
        }

        Stage = "Swim";
        holdCamera = true;
        robot.SetAutopilot(Way(Centre), true);
        yield return Seconds(swimSeconds);

        Stage = "Fade";
        ScreenFade.ToBlack(fadeOutSeconds, fadeInSeconds);
        while (ScreenFade.Alpha < 1f) yield return null;

        Stage = "Travel";
        Finish(travel());
    }

    private static IEnumerator Seconds(float seconds)
    {
        for (float waited = 0f; waited < seconds; waited += Time.deltaTime) yield return null;
    }

    private Vector3 Centre => robotBody != null ? robotBody.bounds.center : robot.transform.position;

    // Travelling on, this area (and this) goes with the load; if it couldn't, play carries on here.
    private void Finish(bool travelling)
    {
        if (travelling) return;
        ReturnControl();
        ScreenFade.Clear(0.5f);
        IsPlaying = false;
        Stage = "";
    }

    private void OnDestroy()
    {
        if (!IsPlaying) return;
        IsPlaying = false;
        Stage = "";
    }

    // ---------- Taking and giving back ----------

    private void TakeControl()
    {
        paused.Clear();
        var wheel = robot.GetComponent<AbilityWheel>();
        if (wheel != null && wheel.enabled) { wheel.enabled = false; paused.Add(wheel); }
        lookWasBlocked = robot.LookBlocked;
        robot.LookBlocked = true;
        hidden.Clear();
        // The pause menu (sorting order 100 and up) stays available; the transmission and the fade are made after this.
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.enabled && canvas.sortingOrder < 100) { canvas.enabled = false; hidden.Add(canvas); }
        cameraFrom = view.position;
        cameraFromRotation = view.rotation;
        lookPoint = Centre;
        lookVelocity = Vector3.zero;
        cameraAge = 0f;
        holdCamera = false;
        side = PickSide();
        tookControl = true;
    }

    private void ReturnControl()
    {
        if (!tookControl) return;
        tookControl = false;
        if (robot != null)
        {
            robot.EndAutopilot();
            robot.LookBlocked = lookWasBlocked;
        }
        foreach (Behaviour behaviour in paused) if (behaviour != null) behaviour.enabled = true;
        paused.Clear();
        foreach (Canvas canvas in hidden) if (canvas != null) canvas.enabled = true;
        hidden.Clear();
    }

    // ---------- The camera ----------

    // After the swim controller has placed the camera (it runs earlier), put it where the cutscene wants it: easing
    // from where play left it to a spot beside and behind the robot, following the robot as it settles and speaks,
    // then holding there to watch it swim away.
    private void LateUpdate()
    {
        if (!tookControl || view == null || robot == null) return;
        Vector3 centre = Centre;
        if (!holdCamera) cameraSpot = Spot(centre, side);
        cameraAge += Time.deltaTime;
        float u = Mathf.SmoothStep(0f, 1f, cameraAge / cameraMoveSeconds);
        Vector3 position = Vector3.Lerp(cameraFrom, cameraSpot, u);
        // Look at the robot, a little ahead of it along its way while it waits.
        Vector3 wanted = holdCamera ? centre : centre + Way(centre) * 2f;
        lookPoint = Vector3.SmoothDamp(lookPoint, wanted, ref lookVelocity, 0.25f);
        Quaternion look = (lookPoint - position).sqrMagnitude > 0.0001f ? Quaternion.LookRotation(lookPoint - position) : view.rotation;
        view.SetPositionAndRotation(position, Quaternion.Slerp(cameraFromRotation, look, u));
    }

    private Vector3 Offset(Vector3 centre, int onSide)
    {
        Vector3 way = Way(centre);
        Vector3 across = Vector3.Cross(Vector3.up, way);
        across = across.sqrMagnitude < 0.0001f ? robot.transform.right : across.normalized;
        return across * (cameraOffset.x * onSide) + Vector3.up * cameraOffset.y - way * cameraOffset.z;
    }

    // The side with more room for the camera.
    private int PickSide()
    {
        Vector3 centre = Centre;
        return Room(centre, Offset(centre, 1)) >= Room(centre, Offset(centre, -1)) ? 1 : -1;
    }

    private Vector3 Spot(Vector3 centre, int onSide)
    {
        Vector3 offset = Offset(centre, onSide);
        return centre + offset.normalized * Room(centre, offset);
    }

    // How far the camera can go from the robot along an offset before touching anything (the robot aside).
    private float Room(Vector3 centre, Vector3 offset)
    {
        float distance = offset.magnitude, room = distance;
        foreach (RaycastHit hit in Physics.SphereCastAll(centre, CameraRadius, offset.normalized, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit.distance > 0f && !hit.collider.transform.IsChildOf(robot.transform)) room = Mathf.Min(room, hit.distance - 0.1f);
        return Mathf.Max(0.5f, room);
    }
}
