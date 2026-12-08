using System;
using System.Collections.Generic;
using UnityEngine;
using static HudStyle;

/// <summary>
/// Something the SCANNER picks up: a light in the dark. When a sweep reaches it, it gets an amber SIGNAL marker on the
/// HUD (WorldMarkerLayer: through walls, with its distance) and raises Scanned, so its owner can react (a lure flares, a
/// data case's screen lights up). Every signal is marked the same way, whether it is a blueprint collectible or an angler
/// fish's lure, so a scan alone can't tell them apart. Disable the
/// component to take it off the scanner, as a downloaded cache does.
/// </summary>
[DisallowMultipleComponent]
public class ScanTarget : MonoBehaviour
{
    public const string Label = "SIGNAL";

    /// <summary>Every enabled scan target, in any loaded scene.</summary>
    public static readonly List<ScanTarget> All = new List<ScanTarget>();

    [Tooltip("Where its HUD marker points, from this object's position, in world space.")]
    [SerializeField] private Vector3 markerOffset = Vector3.zero;
    [Tooltip("Seconds it stays marked after a sweep finds it.")]
    [SerializeField, Min(1f)] private float markerSeconds = 12f;

    /// <summary>Raised when a sweep reaches it.</summary>
    public event Action Scanned;

    /// <summary>When a sweep last reached it, or a long time ago.</summary>
    public float LastScanned { get; private set; } = -100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => All.Clear();

    private void OnEnable() => All.Add(this);

    private void OnDisable()
    {
        All.Remove(this);
        WorldMarkerLayer.Clear(transform);
    }

    /// <summary>Marks it as a signal on the HUD and raises Scanned; the SCANNER calls this as its sweep passes.</summary>
    public void Scan()
    {
        LastScanned = Time.time;
        WorldMarkerLayer.Mark(transform, markerOffset, Amber, markerSeconds, Label);
        GameAudio.PlayUI(SoundId.SignalBlip);
        Scanned?.Invoke();
    }

    /// <summary>
    /// A faint hint from a sweep that didn't quite reach it: a barely visible marker with no name or distance. It doesn't
    /// count as scanned: nothing reacts, and a real scan later marks it properly.
    /// </summary>
    public void HintFaint(float seconds)
    {
        WorldMarkerLayer.MarkFaint(transform, markerOffset, Amber, seconds, "FAINT " + Label);
    }
}
