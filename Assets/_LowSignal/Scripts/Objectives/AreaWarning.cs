using UnityEngine;

/// <summary>
/// A warning for going somewhere ahead of the objective, such as the freighter's engine room before both halves of the
/// door code are found. While any of the required LevelProgress flags is missing, entering this volume (any of its
/// colliders, which become triggers) puts up a red "!! TOO FAR AHEAD !!" banner (ObjectiveAlert.Warn) with the current
/// objective, so the player knows where to go instead. It warns again on a later visit, at most every repeatSeconds.
/// </summary>
[RequireComponent(typeof(Collider))]
public class AreaWarning : MonoBehaviour
{
    [SerializeField] private string heading = "TOO FAR AHEAD";
    [Tooltip("The area, as the warning names it.")]
    [SerializeField] private string areaName = "This area";
    [Tooltip("LevelProgress flags that must all be set before this area is on the way.")]
    [SerializeField] private string[] requiredFlags = new string[0];
    [Tooltip("Said instead of the current objective if no quest tracker reports one.")]
    [SerializeField] private string advice = "";
    [SerializeField, Min(0f)] private float repeatSeconds = 25f;

    private Collider[] zones;
    private LevelProgress progress;
    private UnderwaterSwimController robot;
    private Collider robotBody;
    private bool inside;
    private float warnedAt = float.NegativeInfinity;

    /// <summary>True while every required flag is set, so the area is on the way.</summary>
    public bool Ready
    {
        get
        {
            if (progress == null) progress = LevelProgress.For(this);
            foreach (string flag in requiredFlags)
                if (!string.IsNullOrEmpty(flag) && !progress.Has(flag)) return false;
            return true;
        }
    }

    /// <summary>The warning's text for now, such as "Engine room comes later. First: find code fragment B".</summary>
    public string Message
    {
        get
        {
            string next = ObjectiveAlert.CurrentObjective ?? advice;
            return string.IsNullOrEmpty(next) ? areaName + " comes later." : areaName + " comes later. First: " + next;
        }
    }

    private void Awake()
    {
        zones = GetComponents<Collider>();
        foreach (Collider zone in zones) zone.isTrigger = true;
    }

    // Checked every frame rather than by trigger events, like BlackoutZone, so a reload that puts the robot inside counts.
    private void Update()
    {
        if (robot == null)
        {
            robot = FindFirstObjectByType<UnderwaterSwimController>();
            if (robot == null) return;
            robotBody = robot.GetComponent<Collider>();
        }
        Vector3 at = robotBody != null ? robotBody.bounds.center : robot.transform.position;
        bool now = false;
        foreach (Collider zone in zones) now |= zone.enabled && zone.ClosestPoint(at) == at;
        if (now == inside) return;
        inside = now;
        if (!inside || Ready || Time.time - warnedAt < repeatSeconds) return;
        warnedAt = Time.time;
        ObjectiveAlert.Warn(heading, Message);
    }
}
