using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static HudStyle;

/// <summary>
/// Attach to the Player. The CAMO ability: using it (right click with CAMO selected on the ability wheel) toggles a
/// cloak. While it is on, the robot fades to a faint, rippling glass and the screen edges tint, and creatures
/// (RoamingFish) cannot see it, unless it bumps right into one. It drains the shared energy (PlayerEnergy) while on and
/// drops by itself when the battery empties, when the LIGHT is switched on, or when the robot fires its CHAFF,
/// because both give it away (turning the cloak on switches the light off). Each drop raises Broken and shows a toast.
/// The ability is locked on the wheel until an area unlocks it (AbilityUnlockOnArrival in the UnderwaterCity).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerEnergy))]
public class Camouflage : MonoBehaviour, IRobotAbility, IToggledAbility
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    [Header("Energy")]
    [Tooltip("Seconds a full charge lasts with the cloak on.")]
    [SerializeField, Min(0.1f)] private float fullDrainSeconds = 25f;
    [Tooltip("Shared player energy. Found on this object when left empty.")]
    [SerializeField] private PlayerEnergy energySource;

    [Header("Robot")]
    [Tooltip("Transparent URP Lit material the robot's parts are drawn with while cloaked; each part keeps its own texture. " +
             "Assigned from Characters/Robot/Effects by the editor setup.")]
    [SerializeField] private Material cloakMaterial;
    [Tooltip("How see-through the robot is when fully cloaked: 0 is invisible.")]
    [SerializeField, Range(0f, 1f)] private float cloakedOpacity = 0.16f;
    [SerializeField] private Color cloakTint = new Color(0.6f, 0.9f, 0.95f);
    [Tooltip("Seconds to fade into or out of the cloak. Creatures stop seeing the robot halfway in.")]
    [SerializeField, Min(0.01f)] private float fadeSeconds = 0.4f;
    [Tooltip("How much the cloak's opacity ripples, as a fraction of it.")]
    [SerializeField, Range(0f, 1f)] private float shimmer = 0.45f;

    [Header("Screen")]
    [SerializeField, Range(0f, 1f)] private float vignette = 0.32f;
    [SerializeField] private Color vignetteColor = new Color(0.04f, 0.32f, 0.38f);
    [SerializeField, Range(0f, 1f)] private float chromaticAberration = 0.35f;

    private Flashlight flashlight;
    private UnderwaterSwimController controller;
    private float amount;
    private bool cloakApplied;
    private readonly List<(Renderer renderer, Material[] materials, ShadowCastingMode shadows)> originals =
        new List<(Renderer, Material[], ShadowCastingMode)>();
    private readonly Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
    private Volume volume;
    private VolumeProfile profile;

    public AbilityId Id => AbilityId.Camo;
    public bool IsOn { get; private set; }
    public bool IsActive => IsOn;
    /// <summary>True once the cloak has faded in far enough to hide the robot from creatures.</summary>
    public bool IsHidden => IsOn && amount >= 0.5f;
    /// <summary>0 with the robot fully visible, 1 fully cloaked.</summary>
    public float Amount => amount;
    public string Status => IsOn ? "ON" : energySource == null || energySource.HasEnergy ? "OFF" : "NO POWER";
    /// <summary>Why the cloak last dropped by itself (LIGHT, CHAFF or NO POWER), or null.</summary>
    public string LastBreak { get; private set; }
    /// <summary>Raised when the cloak drops by itself, with the reason.</summary>
    public event Action<string> Broken;

    private void Awake()
    {
        if (energySource == null) energySource = GetComponent<PlayerEnergy>();
        flashlight = GetComponent<Flashlight>();
        controller = GetComponent<UnderwaterSwimController>();
        BuildScreenEffect();
    }

    private void OnEnable() => Chaff.Deployed += OnChaff;

    private void OnDisable()
    {
        Chaff.Deployed -= OnChaff;
        IsOn = false;
        amount = 0f;
        ApplyLook();
    }

    private void OnDestroy()
    {
        RestoreLook();
        foreach (Material clone in clones.Values)
            if (clone != null) Destroy(clone);
        clones.Clear();
        if (volume != null) Destroy(volume.gameObject);
        if (profile != null) Destroy(profile);
    }

    public bool Use()
    {
        if (IsOn)
        {
            SetOn(false);
            return true;
        }
        // An empty battery cannot power the cloak.
        if (energySource != null && !energySource.HasEnergy) return false;
        SetOn(true);
        return true;
    }

    public void SwitchOff(bool quietly)
    {
        if (!IsOn) return;
        if (quietly) IsOn = false;
        else SetOn(false);
    }

    public void SetOn(bool on)
    {
        if (on == IsOn) return;
        IsOn = on;
        GameAudio.Play(on ? SoundId.CamoOn : SoundId.CamoOff, transform.position);
        if (!on) return;
        LastBreak = null;
        // A lit robot can't hide, so cloaking puts the light out; switching it back on drops the cloak.
        if (flashlight != null && flashlight.IsOn) flashlight.SetOn(false);
    }

    private void Break(string reason)
    {
        if (!IsOn) return;
        IsOn = false;
        LastBreak = reason;
        GameAudio.Play(SoundId.CamoOff, transform.position);
        Broken?.Invoke(reason);
        string detail = reason == "LIGHT" ? "Your light gave you away"
            : reason == "CHAFF" ? "The chaff's flash gave you away"
            : "Out of energy";
        HudToast.Show("CAMO", "CLOAK DROPPED", detail, Amber, 2.5f);
    }

    private void Update()
    {
        if (IsOn)
        {
            if (flashlight != null && flashlight.IsOn)
                Break("LIGHT");
            else if (energySource != null)
            {
                energySource.Consume(energySource.MaxEnergy * Time.deltaTime / Mathf.Max(0.1f, fullDrainSeconds));
                if (!energySource.HasEnergy) Break("NO POWER");
            }
        }
        amount = Mathf.MoveTowards(amount, IsOn ? 1f : 0f, Time.deltaTime / fadeSeconds);
        ApplyLook();
    }

    private void LateUpdate()
    {
        // Other abilities can empty the shared pool after this cloak's Update.
        if (IsOn && energySource != null && !energySource.HasEnergy) Break("NO POWER");
    }

    private void OnChaff(ChaffBurst burst)
    {
        if (burst.Source != null && burst.Source.gameObject == gameObject) Break("CHAFF");
    }

    // ---------- Look ----------

    private void ApplyLook()
    {
        if (amount > 0f && !cloakApplied) ApplyCloak();
        else if (amount <= 0f && cloakApplied) RestoreLook();
        float eased = SmoothStep01(amount);
        if (volume != null) volume.weight = eased;
        if (!cloakApplied) return;
        float ripple = 1f + shimmer * (Mathf.PerlinNoise(Time.time * 3.1f, 0.37f) * 2f - 1f);
        float opacity = Mathf.Lerp(1f, Mathf.Clamp01(cloakedOpacity * ripple), eased);
        Color glow = cloakTint * (0.25f * eased);
        foreach (Material clone in clones.Values)
        {
            if (clone == null) continue;
            Color color = clone.GetColor(BaseColorId);
            color.a = opacity;
            clone.SetColor(BaseColorId, color);
            clone.SetColor(EmissionId, glow);
        }
    }

    private void ApplyCloak()
    {
        Transform root = controller != null && controller.BodyVisual != null ? controller.BodyVisual : transform;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            // Effects keep their own look: jets and trails are already light, not body.
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
            Material[] materials = renderer.sharedMaterials;
            originals.Add((renderer, materials, renderer.shadowCastingMode));
            var cloaked = new Material[materials.Length];
            for (int i = 0; i < materials.Length; i++) cloaked[i] = CloneFor(materials[i]);
            renderer.sharedMaterials = cloaked;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        cloakApplied = true;
    }

    private void RestoreLook()
    {
        foreach (var (renderer, materials, shadows) in originals)
        {
            if (renderer == null) continue;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = shadows;
        }
        originals.Clear();
        cloakApplied = false;
    }

    private Material CloneFor(Material source)
    {
        if (source == null) return null;
        if (clones.TryGetValue(source, out Material existing) && existing != null) return existing;
        Material clone = cloakMaterial != null ? new Material(cloakMaterial) : CreateCloakMaterial();
        clone.name = source.name + " (camouflage)";
        if (source.HasProperty(BaseMapId) && source.GetTexture(BaseMapId) != null)
        {
            clone.SetTexture(BaseMapId, source.GetTexture(BaseMapId));
            clone.SetTextureScale(BaseMapId, source.GetTextureScale(BaseMapId));
            clone.SetTextureOffset(BaseMapId, source.GetTextureOffset(BaseMapId));
        }
        else if (source.HasProperty(MainTexId) && source.GetTexture(MainTexId) != null)
            clone.SetTexture(BaseMapId, source.GetTexture(MainTexId));
        Color baseColor = source.HasProperty(BaseColorId) ? source.GetColor(BaseColorId)
            : source.HasProperty(ColorId) ? source.GetColor(ColorId) : Color.white;
        Color tinted = Color.Lerp(baseColor, cloakTint, 0.35f);
        tinted.a = 1f;
        clone.SetColor(BaseColorId, tinted);
        clone.EnableKeyword("_EMISSION");
        clones[source] = clone;
        return clone;
    }

    /// <summary>A transparent URP Lit material, for when no cloak material is assigned (works in the Editor).</summary>
    private static Material CreateCloakMaterial()
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        MakeTransparent(material);
        return material;
    }

    /// <summary>Switches a URP Lit material to alpha-blended transparency, without depth or shadows.</summary>
    public static void MakeTransparent(Material material)
    {
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.EnableKeyword("_EMISSION");
        material.renderQueue = (int)RenderQueue.Transparent;
        material.SetShaderPassEnabled("DepthOnly", false);
        material.SetShaderPassEnabled("ShadowCaster", false);
    }

    private void BuildScreenEffect()
    {
        var holder = new GameObject("Camouflage Screen");
        holder.transform.SetParent(transform, false);
        volume = holder.AddComponent<Volume>();
        volume.isGlobal = true;
        // Under PowerFailure's low-energy grade (1000), which should win when both show.
        volume.priority = 900f;
        volume.weight = 0f;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Camouflage Screen (runtime)";
        Vignette edges = profile.Add<Vignette>(true);
        edges.intensity.Override(vignette);
        edges.smoothness.Override(0.6f);
        edges.color.Override(vignetteColor);
        ChromaticAberration fringe = profile.Add<ChromaticAberration>(true);
        fringe.intensity.Override(chromaticAberration);
        volume.sharedProfile = profile;
    }
}
