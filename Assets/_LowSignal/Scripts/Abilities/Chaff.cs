using System;
using System.Collections;
using UnityEngine;

/// <summary>One chaff burst, as felt by everything listening to Chaff.Deployed.</summary>
public readonly struct ChaffBurst
{
    /// <summary>The robot's chaff launcher that fired.</summary>
    public readonly Chaff Source;
    public readonly Vector3 Origin;
    /// <summary>Any fish this close to the burst, in metres, is scattered.</summary>
    public readonly float Radius;
    /// <summary>A fish hunting the robot is scattered from this far away, in metres: the sparks blind it as it closes in.</summary>
    public readonly float HuntRadius;
    /// <summary>Seconds a scattered fish stays confused.</summary>
    public readonly float ConfuseSeconds;

    public ChaffBurst(Chaff source, Vector3 origin, float radius, float huntRadius, float confuseSeconds)
    {
        Source = source;
        Origin = origin;
        Radius = radius;
        HuntRadius = huntRadius;
        ConfuseSeconds = confuseSeconds;
    }

    /// <summary>Whether a fish at this point, hunting the robot or not, is caught in the burst.</summary>
    public bool Catches(Vector3 point, bool hunting)
    {
        float reach = hunting ? Mathf.Max(Radius, HuntRadius) : Radius;
        return (point - Origin).sqrMagnitude <= reach * reach;
    }
}

/// <summary>
/// Attach to the Player. The CHAFF ability: using it (right click with CHAFF selected on the ability wheel) bursts a
/// cloud of crackling, sparking metal flecks out of the robot. It's a defence, not a sensor: every fish close to the
/// burst, and any fish hunting the robot from further off, is scattered. It flinches away from the sparks, forgets the
/// robot (its awareness drops to nothing) and drifts about confused for a few seconds, senses scrambled, before it
/// goes back to its route or post (RoamingFish.Mood.Confused). Fish further away and not hunting don't notice it. The
/// flash drops the robot's camouflage. Anything can listen through the static Deployed event. It runs on a cooldown,
/// not energy.
/// The look: a hard burst of white-hot sparks streaking outward, slowed by the water, a glittering cloud of flecks
/// left hanging and twinkling, little crackles of fresh sparks popping in the cloud while it lasts, and a flash of light.
/// </summary>
[DisallowMultipleComponent]
public class Chaff : MonoBehaviour, IRobotAbility
{
    /// <summary>Raised every time any robot fires its chaff.</summary>
    public static event Action<ChaffBurst> Deployed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Deployed = null;
        sparkMaterial = null;
    }

    [Header("Effect on fish")]
    [Tooltip("Seconds before the chaff can fire again.")]
    [SerializeField, Min(0f)] private float cooldown = 7f;
    [Tooltip("Any fish within this many metres of the robot is scattered.")]
    [SerializeField, Min(0.5f)] private float radius = 12f;
    [Tooltip("A fish hunting the robot is scattered from this far away.")]
    [SerializeField, Min(0.5f)] private float huntRadius = 25f;
    [Tooltip("Seconds a scattered fish flees and then drifts about confused before it gets back to normal.")]
    [SerializeField, Min(0.5f)] private float confuseSeconds = 5f;

    [Header("Look")]
    [SerializeField] private Color sparkColour = new Color(1f, 0.86f, 0.55f);
    [SerializeField] private Color flakeColour = new Color(0.75f, 0.92f, 1f);
    [Tooltip("Additive particle material. Left empty, it borrows the thrusters' glow material.")]
    [SerializeField] private Material sparkOverride;

    private static Material sparkMaterial;
    private float readyAt;

    public AbilityId Id => AbilityId.Chaff;
    public bool IsActive => Time.time < readyAt;
    public string Status => IsActive ? (readyAt - Time.time).ToString("0.0") + "s" : "READY";
    public float Radius => radius;
    public float HuntRadius => huntRadius;

    /// <summary>Makes it ready to fire again at once; for checks and tests.</summary>
    public void ResetCooldown() => readyAt = 0f;

    public bool Use()
    {
        if (Time.time < readyAt)
            return false;
        readyAt = Time.time + cooldown;
        Vector3 centre = Centre;
        StartCoroutine(Burst(centre));
        GameAudio.Play(SoundId.Debris, centre, 0.7f, 1.7f);
        GameAudio.Play(SoundId.SignalBlip, centre, 0.8f, 2.3f);
        Deployed?.Invoke(new ChaffBurst(this, centre, radius, huntRadius, confuseSeconds));
        int scattered = 0;
        foreach (RoamingFish fish in RoamingFish.All)
            if (fish.IsConfused && fish.ConfusedAt == Time.time) scattered++;
        if (scattered > 0)
        {
            HudToast.Show("CHAFF", scattered == 1 ? "FISH SCATTERED" : scattered + " FISH SCATTERED", "Senses scrambled for " + confuseSeconds.ToString("0") + "s", HudStyle.Cyan, 2f, null, SoundId.None);
            // The confirmation: a signal being scrambled, falling and staticky, not a reward chime.
            GameAudio.PlayUI(SoundId.ChaffScatter);
        }
        return true;
    }

    private Vector3 Centre
    {
        get
        {
            var body = GetComponent<Collider>();
            return body != null ? body.bounds.center : transform.position;
        }
    }

    // ---------- Sparks ----------

    private Material SparkMaterial()
    {
        if (sparkOverride != null) return sparkOverride;
        if (sparkMaterial != null) return sparkMaterial;
        var thrusters = GetComponentInChildren<RobotThrusterEffects>(true);
        if (thrusters != null && thrusters.GlowMaterial != null) return sparkMaterial = thrusters.GlowMaterial;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        return sparkMaterial = new Material(shader) { name = "Chaff sparks" };
    }

    private IEnumerator Burst(Vector3 centre)
    {
        var holder = new GameObject("Chaff burst");
        holder.transform.position = centre;
        Material material = SparkMaterial();

        // White-hot sparks streaking out in every direction, slowed hard by the water.
        ParticleSystem sparks = MakeSystem(holder.transform, "Sparks", material, 260);
        {
            var main = sparks.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = Color.white;
            Sphere(sparks, 0.4f);
            Fade(sparks, Color.white, sparkColour, 0.35f);
            Drag(sparks, 3.5f);
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.05f;
            renderer.lengthScale = 2f;
            sparks.Emit(220);
        }

        // The chaff itself: metal flecks left hanging in the water, glinting as they tumble and drift.
        ParticleSystem flakes = MakeSystem(holder.transform, "Flecks", material, 200);
        {
            var main = flakes.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startColor = flakeColour;
            main.gravityModifier = 0.015f;
            Sphere(flakes, 0.6f);
            Drag(flakes, 2.2f);
            var noise = flakes.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.8f;
            noise.scrollSpeed = 0.6f;
            // Glinting: each fleck's brightness flickers as it tumbles.
            var size = flakes.sizeOverLifetime;
            size.enabled = true;
            var glint = new AnimationCurve();
            for (int i = 0; i <= 16; i++) glint.AddKey(i / 16f, i % 2 == 0 ? 1f : 0.25f);
            size.size = new ParticleSystem.MinMaxCurve(1f, glint);
            Fade(flakes, Color.white, flakeColour, 0.55f);
            flakes.Emit(170);
        }

        // Crackles: little pops of fresh sparks here and there in the cloud while it hangs.
        ParticleSystem crackles = MakeSystem(holder.transform, "Crackles", material, 200);
        {
            var main = crackles.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = Color.white;
            Fade(crackles, Color.white, sparkColour, 0.3f);
            var renderer = crackles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 1.5f;
        }

        var flash = new GameObject("Chaff flash").AddComponent<Light>();
        flash.transform.SetParent(holder.transform, false);
        flash.type = LightType.Point;
        flash.color = Color.Lerp(sparkColour, Color.white, 0.4f);
        flash.range = radius * 1.4f;
        flash.shadows = LightShadows.None;

        const float duration = 3.2f;
        float nextCrackle = 0.15f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            // A hard flash that dies fast, then a faint flicker while the crackles go on.
            float t = elapsed / duration;
            float bang = Mathf.Exp(-elapsed * 9f) * 9f;
            float flicker = elapsed < 2.4f && UnityEngine.Random.value < 0.25f ? UnityEngine.Random.Range(0.4f, 1.4f) : 0f;
            flash.intensity = bang + flicker * (1f - t);
            if (elapsed >= nextCrackle && elapsed < 2.6f)
            {
                nextCrackle = elapsed + UnityEngine.Random.Range(0.06f, 0.22f);
                Vector3 at = centre + UnityEngine.Random.insideUnitSphere * Mathf.Lerp(1.5f, 4.5f, t * 1.5f);
                var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
                int count = UnityEngine.Random.Range(5, 12);
                for (int i = 0; i < count; i++)
                {
                    emit.position = at;
                    emit.velocity = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(2f, 6f);
                    crackles.Emit(emit, 1);
                }
            }
            yield return null;
        }
        flash.enabled = false;
        // Let the last flecks fade out on their own.
        yield return new WaitForSeconds(1f);
        Destroy(holder);
    }

    private static ParticleSystem MakeSystem(Transform parent, string name, Material material, int maxParticles)
    {
        var effect = new GameObject(name);
        effect.transform.SetParent(parent, false);
        var system = effect.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false;
        main.loop = false;
        main.maxParticles = maxParticles;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = system.emission;
        emission.enabled = false;
        var renderer = effect.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    private static void Sphere(ParticleSystem system, float size)
    {
        var shape = system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = size;
    }

    private static void Drag(ParticleSystem system, float drag)
    {
        var limit = system.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.drag = drag;
        limit.multiplyDragByParticleSize = false;
        limit.multiplyDragByParticleVelocity = false;
    }

    /// <summary>Blends from one colour to another and fades out from fadeOutFrom of the lifetime.</summary>
    private static void Fade(ParticleSystem system, Color from, Color to, float fadeOutFrom)
    {
        var colour = system.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, fadeOutFrom), new GradientAlphaKey(0f, 1f) });
        colour.color = gradient;
    }
}
