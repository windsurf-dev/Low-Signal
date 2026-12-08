using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using static HudStyle;

/// <summary>
/// A hidden collectible holding one blueprint, found with the SCANNER: its ScanTarget (`signal`) gets a SIGNAL marker on
/// the HUD when a sweep reaches it. It comes in two looks: a lure beacon, whose light (`lure`, a LureGlow) is made to look
/// like an angler fish's lure, so a light in the dark may be either; and a data case, whose screen (`glowParts`) glows
/// faintly until a scan lights it up for a while. The robot downloads it by holding the interact key next to it;
/// BlueprintTracker in the same area handles that and counts progress. Downloaded caches go dark, stay downloaded in
/// saves (SaveGameService calls CaptureDownloaded and RestoreDownloaded), and are no longer picked up by the scanner.
/// </summary>
[DisallowMultipleComponent]
public class BlueprintCache : MonoBehaviour
{
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    /// <summary>Every enabled cache, in any loaded scene.</summary>
    public static readonly List<BlueprintCache> All = new List<BlueprintCache>();
    /// <summary>Raised when any cache is downloaded in play (not when a save restores it).</summary>
    public static event Action<BlueprintCache> AnyDownloaded;

    [Tooltip("What the data entry is, shown when it is downloaded.")]
    [SerializeField] private string blueprintName = "Data entry";
    [Tooltip("What the SCANNER picks up. Switched off once downloaded.")]
    [SerializeField] private ScanTarget signal;
    [Tooltip("A lure beacon's light; it goes dark once downloaded.")]
    [SerializeField] private LureGlow lure;
    [Tooltip("Renderers that glow, such as the screen and status lamp. Their materials need emission on.")]
    [SerializeField] private Renderer[] glowParts = Array.Empty<Renderer>();
    [Tooltip("Optional light that glows with the screen.")]
    [SerializeField] private Light lamp;
    [SerializeField] private Color glowColor = new Color(0.15f, 0.88f, 1f);
    [Tooltip("Glow before a scan has found it, as a fraction of full: faint, so it is hard to spot by eye.")]
    [SerializeField, Range(0f, 1f)] private float idleGlow = 0.12f;
    [Tooltip("Seconds the glow parts stay lit after a scan finds it.")]
    [SerializeField, Min(1f)] private float revealSeconds = 15f;
    [Tooltip("Where the robot reaches to download it, from its origin.")]
    [SerializeField] private Vector3 reachPoint = new Vector3(0f, 0.3f, 0f);

    private MaterialPropertyBlock block;
    private float lampIntensity = 1f;
    private float revealedUntil = -1f;

    public string BlueprintName => blueprintName;
    public bool IsDownloaded { get; private set; }
    public bool IsRevealed => !IsDownloaded && Time.time < revealedUntil;
    /// <summary>Where the robot reaches to download it.</summary>
    public Vector3 Centre => transform.TransformPoint(reachPoint);
    /// <summary>What the SCANNER picks up, if anything.</summary>
    public ScanTarget Signal => signal;
    /// <summary>Whether it is a lure beacon, made to look like an angler's lure.</summary>
    public bool LooksLikeLure => lure != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        AnyDownloaded = null;
    }

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (lamp != null) lampIntensity = lamp.intensity;
    }

    private void OnEnable()
    {
        All.Add(this);
        if (signal != null) signal.Scanned += Reveal;
        UpdateGlow();
    }

    private void OnDisable()
    {
        All.Remove(this);
        if (signal != null) signal.Scanned -= Reveal;
    }

    /// <summary>Lights up its glow parts for a while, as a scan does.</summary>
    public void Reveal()
    {
        if (IsDownloaded) return;
        revealedUntil = Time.time + revealSeconds;
    }

    /// <summary>Downloads the blueprint: the cache goes dark and AnyDownloaded is raised.</summary>
    public void CompleteDownload()
    {
        if (IsDownloaded) return;
        SetDownloaded(true);
        AnyDownloaded?.Invoke(this);
    }

    /// <summary>Sets whether it has been downloaded, without raising AnyDownloaded (used when a save is restored).</summary>
    public void SetDownloaded(bool downloaded)
    {
        IsDownloaded = downloaded;
        if (downloaded) revealedUntil = -1f;
        if (signal != null) signal.enabled = !downloaded;
        if (lure != null) lure.Lit = !downloaded;
        UpdateGlow();
    }

    private void Update() => UpdateGlow();

    private void UpdateGlow()
    {
        if (block == null) return;
        float level = IsDownloaded ? 0f
            : IsRevealed ? 0.8f + 0.2f * Mathf.Sin(Time.time * 6f)
            : idleGlow * (0.75f + 0.25f * Mathf.Sin(Time.time * 1.4f));
        Color emission = glowColor * (level * 3f);
        foreach (Renderer part in glowParts)
        {
            if (part == null) continue;
            part.GetPropertyBlock(block);
            block.SetColor(EmissionId, emission);
            part.SetPropertyBlock(block);
        }
        if (lamp != null)
        {
            lamp.intensity = lampIntensity * level;
            lamp.enabled = level > 0.01f;
        }
    }

    // ---------- Saving ----------

    /// <summary>Adds the save identities of the scene's downloaded caches.</summary>
    public static void CaptureDownloaded(Scene scene, List<string> into)
    {
        foreach (BlueprintCache cache in FindObjectsByType<BlueprintCache>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (cache.gameObject.scene == scene && cache.IsDownloaded) into.Add(SaveIdentity.For(cache));
    }

    /// <summary>Marks exactly the listed caches of the scene as downloaded; a missing list means none.</summary>
    public static void RestoreDownloaded(Scene scene, List<string> downloaded)
    {
        var ids = new HashSet<string>(downloaded ?? new List<string>());
        foreach (BlueprintCache cache in FindObjectsByType<BlueprintCache>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (cache.gameObject.scene == scene) cache.SetDownloaded(ids.Contains(SaveIdentity.For(cache)));
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = IsDownloaded ? Color.grey : Color.cyan;
        Gizmos.DrawWireSphere(Centre, 0.5f);
    }
}
