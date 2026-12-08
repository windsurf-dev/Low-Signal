using System;
using UnityEngine;

/// <summary>
/// Loud moments the robot makes, for fish that hunt by ear (RoamingFish with hearsMovement): a BOOST burst or smashing
/// through a breakable wall. Each carries a radius in metres: how far away it can be heard. The robot's steady swimming
/// noise isn't sent here; listening fish judge that from its speed (see RoamingFish.MovementNoise).
/// </summary>
public static class RobotNoise
{
    public const float BoostRadius = 30f;
    public const float SmashRadius = 45f;

    /// <summary>Raised with where the noise was made and how far it carries.</summary>
    public static event Action<Vector3, float> Made;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Made = null;

    public static void Make(Vector3 at, float radius) => Made?.Invoke(at, radius);
}
