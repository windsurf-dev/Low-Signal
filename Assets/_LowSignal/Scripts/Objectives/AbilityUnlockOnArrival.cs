using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using static HudStyle;

/// <summary>
/// Put one in an area to unlock an ability on the robot's wheel when the area loads (the UnderwaterCity unlocks CAMO).
/// It acts on SaveGameService.AreaReady, after any save or carried state is restored and before the arrival autosave,
/// so the unlock is in that checkpoint (played straight from the editor, it unlocks a few frames in). The first time, a NEW ABILITY toast shows with a hint; arriving again, or
/// loading a save that already has it, unlocks silently.
/// </summary>
public class AbilityUnlockOnArrival : MonoBehaviour
{
    [SerializeField] private AbilityId ability = AbilityId.Camo;
    [Tooltip("Shown under the ability's name the first time it unlocks.")]
    [SerializeField] private string hint = "Hold TAB to equip. Fish can't see you while it's on";
    [SerializeField, Min(1f)] private float noticeSeconds = 6f;

    public AbilityId Ability => ability;
    /// <summary>True once this area has unlocked the ability (rather than finding it already unlocked).</summary>
    public bool UnlockedHere { get; private set; }

    private bool areaReady;

    private void OnEnable() => SaveGameService.AreaReady += Ready;
    private void OnDisable() => SaveGameService.AreaReady -= Ready;

    // AreaReady comes the frame after the area loads. When the area is played straight from the editor it never
    // comes (the scene was open before the save service was listening), so unlock once nothing is loading.
    private IEnumerator Start()
    {
        int started = Time.frameCount;
        while (!areaReady && (Time.frameCount < started + 3 || SaveGameService.Instance.IsLoading)) yield return null;
        if (!areaReady) Ready(gameObject.scene);
    }

    /// <summary>Hints are written with the default TAB; show whichever key the ability wheel is bound to now.</summary>
    private static string WithWheelKey(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\bTAB\b", GameControls.GetBindingLabel(GameControls.Action.Hub));

    private void Ready(Scene scene)
    {
        if (scene != gameObject.scene) return;
        areaReady = true;
        var wheel = FindFirstObjectByType<AbilityWheel>();
        if (wheel == null || !wheel.Unlock(ability)) return;
        UnlockedHere = true;
        HudToast.Show("NEW ABILITY", AbilityNames.Label(ability), WithWheelKey(hint), Cyan, noticeSeconds, AbilityIcons.For(ability));
    }
}
