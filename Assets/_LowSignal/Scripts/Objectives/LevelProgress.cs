using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// An area's puzzle progress as a set of named flags ("fragment-a", "captain-door", "breakpoint:Vent hatch"...), saved
/// with the area at every checkpoint (SaveGameService calls Capture and Restore). Puzzle pieces set a flag when
/// something happens, and on Restored put themselves back the way the flags say, so after SIGNAL LOST the area is
/// as it was at the last checkpoint. One is made in each area on first use; nothing needs setting up.
/// </summary>
[DisallowMultipleComponent]
public class LevelProgress : MonoBehaviour
{
    private static readonly List<LevelProgress> All = new List<LevelProgress>();

    private readonly HashSet<string> flags = new HashSet<string>();

    /// <summary>Raised when a flag is newly set during play.</summary>
    public event Action<string> Changed;
    /// <summary>Raised after a save has replaced the flags; pieces should match them again.</summary>
    public event Action Restored;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => All.Clear();

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    /// <summary>The progress of the area this object is in, made if it doesn't exist yet.</summary>
    public static LevelProgress For(Component inArea) => For(inArea.gameObject.scene);

    public static LevelProgress For(Scene scene)
    {
        foreach (LevelProgress progress in All)
            if (progress != null && progress.gameObject.scene == scene) return progress;
        var made = new GameObject("Level Progress").AddComponent<LevelProgress>();
        if (scene.IsValid() && scene.isLoaded && made.gameObject.scene != scene) SceneManager.MoveGameObjectToScene(made.gameObject, scene);
        return made;
    }

    public bool Has(string flag) => flags.Contains(flag);

    /// <summary>Sets a flag; returns true if it wasn't set before.</summary>
    public bool Set(string flag)
    {
        if (string.IsNullOrEmpty(flag) || !flags.Add(flag)) return false;
        Changed?.Invoke(flag);
        return true;
    }

    /// <summary>Every flag, for tests and debugging.</summary>
    public IEnumerable<string> Flags => flags;

    public static void Capture(Scene scene, List<string> into)
    {
        foreach (LevelProgress progress in All)
            if (progress != null && progress.gameObject.scene == scene) into.AddRange(progress.flags);
    }

    public static void Restore(Scene scene, List<string> from)
    {
        LevelProgress progress = For(scene);
        progress.flags.Clear();
        if (from != null) foreach (string flag in from) progress.flags.Add(flag);
        progress.Restored?.Invoke();
    }
}
