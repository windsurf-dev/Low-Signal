using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using static HudStyle;

/// <summary>
/// A hidden data cache holding one blueprint (placeholder art for now: a dark crate with a faint screen). It glows only
/// faintly until a SONAR BLAST ping reaches it (SonarBlast.Pinged); then it lights up and gets a cyan BLUEPRINT
/// marker on the HUD for a while, even through walls. The robot downloads it by holding the interact key next to it;
/// BlueprintTracker in the same area handles that and counts progress. Downloaded caches go dark, stay downloaded in
/// saves (SaveGameService calls CaptureDownloaded and RestoreDownloaded), and are no longer found by the sonar.
/// </summary>
[DisallowMultipleComponent]
public class BlueprintCache : MonoBehaviour
{
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    /// <summary>Every enabled cache, in any loaded scene.</summary>
    public static readonly List<BlueprintCache> All = new List<BlueprintCache>();
    /// <summary>Raised when any cache is downloaded in play (not when a save restores it).</summary>
    public static event Action<BlueprintCache> AnyDownloaded;

    [Tooltip("What the blueprint is, shown when it is downloaded.")]
    [SerializeField] private string blueprintName = "Blueprint";
    [Tooltip("Renderers that glow, such as the screen and status lamp. Their materials need emission on.")]
    [SerializeField] private Renderer[] glowParts = Array.Empty<Renderer>();
    [Tooltip("Optional light that glows with the screen.")]
    [SerializeField] private Light lamp;
    [SerializeField] private Color glowColor = new Color(0.15f, 0.88f, 1f);
    [Tooltip("Glow before the sonar has found it, as a fraction of full: faint, so it is hard to spot by eye.")]
    [SerializeField, Range(0f, 1f)] private float idleGlow = 0.12f;
    [Tooltip("Seconds the cache stays lit and marked on the HUD after a ping finds it.")]
    [SerializeField, Min(1f)] private float revealSeconds = 15f;
    [Tooltip("Where its HUD marker points, from the cache's origin.")]
    [SerializeField] private Vector3 markerOffset = new Vector3(0f, 0.9f, 0f);

    private MaterialPropertyBlock block;
    private float lampIntensity = 1f;
    private float revealedUntil = -1f;

    public string BlueprintName => blueprintName;
    public bool IsDownloaded { get; private set; }
    public bool IsRevealed => !IsDownloaded && Time.time < revealedUntil;
    /// <summary>Where the robot reaches to download it: the middle of the crate.</summary>
    public Vector3 Centre => transform.position + transform.up * 0.3f;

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
        SonarBlast.Pinged += OnPing;
        UpdateGlow();
    }

    private void OnDisable()
    {
        All.Remove(this);
        SonarBlast.Pinged -= OnPing;
    }

    private void OnPing(SonarPing ping)
    {
        if (IsDownloaded || !ping.Reaches(transform.position)) return;
        StartCoroutine(RevealAfter(ping.DelayTo(transform.position)));
    }

    private IEnumerator RevealAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        Reveal();
    }

    /// <summary>Lights the cache and marks it on the HUD, as a sonar ping does.</summary>
    public void Reveal()
    {
        if (IsDownloaded) return;
        revealedUntil = Time.time + revealSeconds;
        WorldMarkerLayer.Mark(transform, markerOffset, Cyan, revealSeconds, "BLUEPRINT");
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
        if (downloaded)
        {
            revealedUntil = -1f;
            WorldMarkerLayer.Clear(transform);
        }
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
        Gizmos.DrawWireCube(Centre, new Vector3(1f, 0.7f, 0.7f));
    }
}
