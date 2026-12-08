using UnityEngine;

/// <summary>
/// Where the robot is, for the harmless wildlife (fish schools, plastic-bag jellies, giant crabs, the whale) to keep
/// clear of. A camouflaged robot goes unnoticed, as it does by the fish that hunt.
/// </summary>
public static class WildlifeRobot
{
    private static UnderwaterSwimController robot;
    private static Camouflage camo;
    private static Rigidbody body;
    private static float nextLook;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        robot = null;
        camo = null;
        body = null;
        nextLook = 0f;
    }

    /// <summary>The robot's position and speed, if there is one and it isn't hidden by its camouflage.</summary>
    public static bool TryGet(out Vector3 position, out float speed)
    {
        if (robot == null && Time.unscaledTime >= nextLook)
        {
            nextLook = Time.unscaledTime + 1f;
            robot = Object.FindFirstObjectByType<UnderwaterSwimController>();
            camo = robot != null ? robot.GetComponent<Camouflage>() : null;
            body = robot != null ? robot.GetComponent<Rigidbody>() : null;
        }
        if (robot == null || (camo != null && camo.IsHidden))
        {
            position = default;
            speed = 0f;
            return false;
        }
        position = robot.transform.position;
        speed = body != null ? body.linearVelocity.magnitude : 0f;
        return true;
    }

    public static bool TryGet(out Vector3 position) => TryGet(out position, out _);
}
