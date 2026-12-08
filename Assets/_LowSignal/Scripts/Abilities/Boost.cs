using UnityEngine;

/// <summary>
/// Attach to the Player. The BOOST ability: a short, fast burst in the direction the robot is facing (where the camera
/// looks, up and down included), whether hovering or swimming. It costs a chunk of energy and has a short cooldown.
/// Ramming a cracked wall (Breakpoint) mid-burst smashes through it. It is loud: fish that hunt by ear hear it from
/// far off (RobotNoise). Unlocked on the wheel in the Deep Reach (AbilityUnlockOnArrival).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UnderwaterSwimController), typeof(PlayerEnergy))]
public class Boost : MonoBehaviour, IRobotAbility
{
    [Tooltip("Top speed of the burst, in metres per second. The robot swims at 12.")]
    [SerializeField, Min(1f)] private float burstSpeed = 26f;
    [Tooltip("Seconds the burst lasts, easing off towards the end.")]
    [SerializeField, Min(0.05f)] private float burstSeconds = 0.6f;
    [Tooltip("Seconds before it can be used again.")]
    [SerializeField, Min(0f)] private float cooldown = 2.5f;
    [Tooltip("Energy each burst costs, out of PlayerEnergy's maximum (100 by default). The whole cost must be available.")]
    [SerializeField, Min(0f)] private float energyCost = 12f;

    private UnderwaterSwimController controller;
    private PlayerEnergy energySource;
    private float readyAt;

    public AbilityId Id => AbilityId.Boost;
    public bool IsActive => Time.time < readyAt;
    public string Status => IsActive ? (readyAt - Time.time).ToString("0.0") + "s"
        : energySource == null || energySource.CurrentEnergy >= energyCost ? "READY" : "NO POWER";
    /// <summary>True while the burst is carrying the robot.</summary>
    public bool IsBursting => controller != null && controller.IsBursting;

    private void Awake()
    {
        controller = GetComponent<UnderwaterSwimController>();
        energySource = GetComponent<PlayerEnergy>();
    }

    public bool Use()
    {
        if (Time.time < readyAt || controller == null || !controller.isActiveAndEnabled) return false;
        if (energySource != null && !energySource.TryConsume(energyCost)) return false;
        readyAt = Time.time + cooldown;
        controller.Burst(controller.LookDirection, burstSpeed, burstSeconds);
        GameAudio.Play(SoundId.Boost, transform.position);
        GameAudio.Play(SoundId.Bubbles, transform.position);
        RobotNoise.Make(transform.position, RobotNoise.BoostRadius);
        return true;
    }
}
