using UnityEngine;
using static HudStyle;

/// <summary>
/// A dark space (the freighter's engine room): while the robot is inside this trigger volume, the scene's ambient light
/// and reflections fade down, so the room is lit only by its own lamps, the robot's glow and its LIGHT, and fade back up
/// on the way out. With lightOut it is a blackout as well: the LIGHT is out and can't be switched on
/// (Flashlight.Suppressed) until the robot leaves, and a notice says so on the way in. Give it several colliders to fit
/// an odd shape (a hull that narrows): inside any of them counts.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BlackoutZone : MonoBehaviour
{
    [Tooltip("Puts the robot's LIGHT out inside, with a notice on the way in. Off, the space is only dark.")]
    [SerializeField] private bool lightOut = true;
    [SerializeField] private string zoneName = "ENGINE ROOM";
    [SerializeField] private string hint = "Light offline. SCAN and CHAFF still work";
    [Tooltip("How much of the scene's ambient light and reflections is left while the robot is inside: 1 changes nothing.")]
    [SerializeField, Range(0f, 1f)] private float ambientInside = 0.15f;
    [Tooltip("Seconds for the ambient light to fade down on the way in, and back up on the way out.")]
    [SerializeField, Min(0.01f)] private float fadeSeconds = 1.2f;

    private Collider[] zones;
    private Flashlight torch;
    private UnderwaterSwimController robot;
    private Collider robotBody;
    private bool inside;
    // The ambient light as it was before dimming, and how much of it is showing now (1 = all of it).
    private Color sky, equator, ground;
    private float reflections;
    private float shown = 1f;

    public bool RobotInside => inside;
    /// <summary>How much of the scene's ambient light is showing: 1 outside, falling to ambientInside within.</summary>
    public float AmbientShown => shown;
    /// <summary>How far into a blackout zone's dark the robot is: 0 outside every zone, 1 once one has fully dimmed.</summary>
    public static float Darkness
    {
        get
        {
            float dark = 0f;
            foreach (BlackoutZone zone in all)
                if (zone.ambientInside < 1f) dark = Mathf.Max(dark, Mathf.InverseLerp(1f, zone.ambientInside, zone.shown));
            return dark;
        }
    }

    private static readonly System.Collections.Generic.List<BlackoutZone> all = new System.Collections.Generic.List<BlackoutZone>();

    private void OnEnable() => all.Add(this);

    private void Awake()
    {
        zones = GetComponents<Collider>();
        foreach (Collider zone in zones) zone.isTrigger = true;
    }

    // Checked every frame rather than by trigger events, so it is right even after a checkpoint reload puts the robot inside.
    private void Update()
    {
        if (robot == null)
        {
            robot = FindFirstObjectByType<UnderwaterSwimController>();
            if (robot == null) return;
            robotBody = robot.GetComponent<Collider>();
            torch = robot.GetComponent<Flashlight>();
        }
        Vector3 at = robotBody != null ? robotBody.bounds.center : robot.transform.position;
        bool now = false;
        foreach (Collider zone in zones) now |= zone.enabled && zone.ClosestPoint(at) == at;
        if (now != inside)
        {
            inside = now;
            if (lightOut && torch != null) torch.Suppressed = inside;
            if (lightOut && inside) HudToast.Show("BLACKOUT ZONE", zoneName, hint, Red, 3.5f, AbilityIcons.For(AbilityId.Light), SoundId.UiDenied);
        }
        FadeAmbient(inside ? ambientInside : 1f, Time.deltaTime / fadeSeconds);
    }

    /// <summary>Moves the share of ambient light showing toward target, by at most step.</summary>
    private void FadeAmbient(float target, float step)
    {
        if (Mathf.Approximately(shown, target)) return;
        if (Mathf.Approximately(shown, 1f))
        {
            // Starting to dim: remember the scene's own values, so other changes to them made meanwhile aren't lost.
            sky = RenderSettings.ambientSkyColor;
            equator = RenderSettings.ambientEquatorColor;
            ground = RenderSettings.ambientGroundColor;
            reflections = RenderSettings.reflectionIntensity;
        }
        shown = Mathf.MoveTowards(shown, target, step);
        RenderSettings.ambientSkyColor = sky * shown;
        RenderSettings.ambientEquatorColor = equator * shown;
        RenderSettings.ambientGroundColor = ground * shown;
        RenderSettings.reflectionIntensity = reflections * shown;
    }

    private void OnDisable()
    {
        all.Remove(this);
        if (lightOut && inside && torch != null) torch.Suppressed = false;
        inside = false;
        FadeAmbient(1f, 1f);
    }
}
