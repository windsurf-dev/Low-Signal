using UnityEngine;

/// <summary>
/// The glowing bulb at the end of a lure: an angler fish's, or a lure beacon's, which is made to look the same. Put it on
/// the bulb. The bulb (an emissive renderer), a halo and a small light pulse slowly together, each lure out of step with
/// the others, and the stalk sways gently. The halo uses the Low Signal/Lure Halo shader, which fades by distance rather
/// than with the fog, so in the dark city the light shows long after whatever holds it has vanished. A scan (ScanTarget
/// on the same object) makes it flare. AnglerLook tints it while its angler hunts; a downloaded beacon switches it off.
/// </summary>
[DisallowMultipleComponent]
public class LureGlow : MonoBehaviour
{
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [SerializeField] private Renderer bulb;
    [Tooltip("A quad using the Low Signal/Lure Halo shader.")]
    [SerializeField] private Renderer halo;
    [SerializeField] private Light lamp;
    [Tooltip("The stalk's base, which sways the bulb about.")]
    [SerializeField] private Transform swayPivot;

    [Header("Glow")]
    [SerializeField] private Color colour = new Color(0.45f, 1f, 0.85f);
    [Tooltip("Emission of the bulb at full glow.")]
    [SerializeField, Min(0f)] private float brightness = 3f;
    [SerializeField, Min(0f)] private float haloBrightness = 0.9f;
    [SerializeField, Min(0.1f)] private float pulseSeconds = 2.6f;
    [Tooltip("How far each pulse dims it, as a fraction of full.")]
    [SerializeField, Range(0f, 1f)] private float pulseDepth = 0.35f;
    [Tooltip("Seconds a scan's flare takes to fade.")]
    [SerializeField, Min(0.1f)] private float flareSeconds = 2f;

    [Header("Sway")]
    [SerializeField, Min(0f)] private float swayDegrees = 5f;
    [SerializeField, Min(0.1f)] private float swaySeconds = 3.8f;

    private MaterialPropertyBlock block;
    private ScanTarget scan;
    private Quaternion swayRest;
    private float phase, lampIntensity, flareAt = -100f;

    /// <summary>Whether it glows at all.</summary>
    public bool Lit { get; set; } = true;
    /// <summary>A colour to blend toward (0 to 1 of the way), such as a hunting angler's red.</summary>
    public Color Tint { get; set; } = Color.red;
    public float TintAmount { get; set; }
    public Color Colour => colour;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        scan = GetComponent<ScanTarget>();
        phase = Random.value * 20f;
        if (lamp != null) lampIntensity = lamp.intensity;
        if (swayPivot != null) swayRest = swayPivot.localRotation;
    }

    private SoundLoop hum;

    private void OnEnable()
    {
        if (scan != null) scan.Scanned += Flare;
        // Close up, a lure hums: a hint, in the dark, that something is there.
        hum = GameAudio.Loop(SoundId.LureHum, bulb != null ? bulb.transform : transform);
    }

    private void OnDisable()
    {
        if (scan != null) scan.Scanned -= Flare;
        hum?.Stop(0.5f);
        hum = null;
    }

    /// <summary>Flares brightly for a moment, then settles back.</summary>
    public void Flare() => flareAt = Time.time;

    private void LateUpdate()
    {
        float time = Time.time + phase;
        float pulse = 1f - pulseDepth * (0.5f + 0.5f * Mathf.Sin(time * Mathf.PI * 2f / pulseSeconds));
        float flare = Mathf.Clamp01(1f - (Time.time - flareAt) / flareSeconds);
        float level = Lit ? pulse * (1f + 1.5f * flare * flare) : 0f;
        Color shade = Color.Lerp(colour, Tint, Mathf.Clamp01(TintAmount));

        if (bulb != null)
        {
            bulb.GetPropertyBlock(block);
            block.SetColor(EmissionId, shade * (brightness * level));
            bulb.SetPropertyBlock(block);
        }
        if (halo != null)
        {
            halo.enabled = level > 0.01f;
            halo.GetPropertyBlock(block);
            block.SetColor(ColorId, shade * (haloBrightness * level));
            halo.SetPropertyBlock(block);
        }
        if (lamp != null)
        {
            lamp.color = shade;
            lamp.intensity = lampIntensity * level;
            lamp.enabled = level > 0.01f;
        }
        if (swayPivot != null)
        {
            float t = time * Mathf.PI * 2f / swaySeconds;
            swayPivot.localRotation = swayRest * Quaternion.Euler(Mathf.Sin(t) * swayDegrees, Mathf.Sin(t * 0.63f) * swayDegrees * 0.6f, 0f);
        }
    }
}
