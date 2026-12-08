using UnityEngine;

/// <summary>
/// Attach to the Player in a level too dark to see anything else (the pitch-black UnderwaterCity). The robot gives off
/// a soft light of its own: a point light hung just above it on the camera's side, so it shows the robot and a few
/// metres of ground and wall round it, and nothing further. It is always on and costs no energy, and it goes out with
/// the power (SIGNAL LOST). Unlike the LIGHT ability's beam, it doesn't let fish see the robot from further away.
/// It also lengthens and brightens the LIGHT ability's beam for the dark (Flashlight.SetReach), and has the SCANNER
/// hint at faint signals beyond its range (Scanner.SetFaintHintRange).
/// </summary>
[DisallowMultipleComponent]
public class RobotGlow : MonoBehaviour
{
    [SerializeField] private Color colour = new Color(0.62f, 0.9f, 1f);
    [SerializeField, Min(0f)] private float intensity = 3f;
    [Tooltip("Metres the light reaches. Beyond it the city stays pitch black.")]
    [SerializeField, Min(0.1f)] private float range = 10f;
    [Tooltip("Where the light hangs: this far above the robot's middle...")]
    [SerializeField] private float height = 1.6f;
    [Tooltip("...and this far toward the camera, so it lights the side of the robot the player sees.")]
    [SerializeField] private float towardCamera = 1.4f;

    [Header("LIGHT ability")]
    [Tooltip("In the dark the LIGHT ability's beam reaches this much further than normal...")]
    [SerializeField, Min(0.1f)] private float beamReach = 1.5f;
    [Tooltip("...and shines this much brighter, so the robot can see a decent way down the streets.")]
    [SerializeField, Min(0f)] private float beamBrightness = 1.8f;

    [Header("SCANNER")]
    [Tooltip("In the dark the SCANNER also hints at signals beyond its range, out to this many metres.")]
    [SerializeField, Min(0f)] private float scannerHintRange = 220f;

    private Light lamp;
    private Collider body;
    private Transform view;
    private PowerFailure power;

    public Light Lamp => lamp;

    private void Start()
    {
        body = GetComponent<Collider>();
        power = GetComponent<PowerFailure>();
        Camera camera = GetComponentInChildren<Camera>();
        view = camera != null ? camera.transform : Camera.main != null ? Camera.main.transform : null;

        lamp = new GameObject("Robot Glow (own light)").AddComponent<Light>();
        lamp.transform.SetParent(transform, false);
        lamp.type = LightType.Point;
        lamp.color = colour;
        lamp.intensity = intensity;
        lamp.range = range;
        lamp.shadows = LightShadows.None;
        Place();
        GetComponent<Flashlight>()?.SetReach(beamReach, beamBrightness);
        GetComponent<Scanner>()?.SetFaintHintRange(scannerHintRange);
    }

    private void LateUpdate()
    {
        if (lamp == null)
            return;
        lamp.enabled = power == null || !power.IsDead;
        Place();
    }

    private void Place()
    {
        Vector3 middle = body != null ? body.bounds.center : transform.position;
        Vector3 toCamera = view != null ? view.position - middle : -transform.forward;
        toCamera.y = 0f;
        toCamera = toCamera.sqrMagnitude > 0.0001f ? toCamera.normalized : Vector3.zero;
        lamp.transform.position = middle + Vector3.up * height + toCamera * towardCamera;
    }
}
