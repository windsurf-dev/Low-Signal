using UnityEngine;
using static HudStyle;

/// <summary>
/// A space where the robot's LIGHT doesn't work (the freighter's engine room): while the robot is inside this trigger
/// volume the light is out and can't be switched on (Flashlight.Suppressed), and on leaving it comes back as it was.
/// A notice says so on the way in. Give it several colliders to fit an odd shape (a hull that narrows): inside any
/// of them counts.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BlackoutZone : MonoBehaviour
{
    [SerializeField] private string zoneName = "ENGINE ROOM";
    [SerializeField] private string hint = "Light offline. SCAN and SONAR still work";

    private Collider[] zones;
    private Flashlight torch;
    private UnderwaterSwimController robot;
    private Collider robotBody;
    private bool inside;

    public bool RobotInside => inside;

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
        if (now == inside) return;
        inside = now;
        if (torch != null) torch.Suppressed = inside;
        if (inside) HudToast.Show("BLACKOUT ZONE", zoneName, hint, Red, 3.5f, AbilityIcons.For(AbilityId.Light), SoundId.UiDenied);
    }

    private void OnDisable()
    {
        if (inside && torch != null) torch.Suppressed = false;
        inside = false;
    }
}
