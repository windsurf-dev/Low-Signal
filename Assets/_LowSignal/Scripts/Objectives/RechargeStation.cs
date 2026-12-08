using UnityEngine;
using static HudStyle;

/// <summary>
/// An energy recharge station: press F nearby to refill the robot's battery over a couple of seconds (the robot must
/// stay in reach). Its lamp pulses while charging. Usable any number of times.
/// </summary>
public class RechargeStation : Interactable
{
    [Tooltip("Seconds to fill an empty battery.")]
    [SerializeField, Min(0.1f)] private float fullChargeSeconds = 2.5f;
    [SerializeField] private Light lamp;
    [SerializeField] private Renderer glow;

    private PlayerEnergy charging;
    private UnderwaterSwimController robot;
    private SoundLoop hum;
    private float lampIntensity;
    private MaterialPropertyBlock block;

    public bool IsCharging => charging != null;
    public override string Prompt => "RECHARGE ENERGY";
    public override bool Available => !IsCharging && Energy != null && Energy.Energy01 < 0.995f;

    private PlayerEnergy Energy
    {
        get
        {
            if (robot == null) robot = FindFirstObjectByType<UnderwaterSwimController>();
            return robot != null ? robot.GetComponent<PlayerEnergy>() : null;
        }
    }

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (lamp != null) lampIntensity = lamp.intensity;
    }

    public override void Interact(UnderwaterSwimController who)
    {
        robot = who;
        charging = who != null ? who.GetComponent<PlayerEnergy>() : null;
        if (charging == null) return;
        hum = GameAudio.Loop(SoundId.RechargeLoop, transform);
    }

    private void Update()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (IsCharging ? 9f : 2f));
        if (lamp != null) lamp.intensity = lampIntensity * (IsCharging ? 1.2f + pulse : 0.6f + 0.4f * pulse);
        if (glow != null)
        {
            glow.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", Cyan * (IsCharging ? 2f + 3f * pulse : 1f + pulse));
            glow.SetPropertyBlock(block);
        }
        if (!IsCharging) return;
        Collider body = robot != null ? robot.GetComponent<Collider>() : null;
        Vector3 at = body != null ? body.bounds.center : robot != null ? robot.transform.position : Focus;
        bool inReach = robot != null && robot.isActiveAndEnabled && Vector3.Distance(at, Focus) <= Reach + 1f;
        if (!inReach)
        {
            Stop(false);
            return;
        }
        charging.Restore(charging.MaxEnergy * Time.deltaTime / fullChargeSeconds);
        if (hum != null) hum.Pitch = Mathf.Lerp(0.8f, 1.3f, charging.Energy01);
        if (charging.Energy01 >= 0.999f) Stop(true);
    }

    private void Stop(bool full)
    {
        hum?.Stop(0.2f);
        hum = null;
        charging = null;
        if (full) HudToast.Show("RECHARGE STATION", "ENERGY RESTORED", "Battery full", Cyan, 2f, null, SoundId.RechargeDone);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        hum?.Stop(0.1f);
        hum = null;
        charging = null;
    }
}
