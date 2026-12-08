using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using static HudStyle;

/// <summary>
/// Put one in an area to unlock abilities on the robot's wheel when the area loads (the Deep Reach unlocks BOOST and
/// CHAFF, the UnderwaterCity CAMO). One toast announces everything it unlocks; after it, an optional UPGRADE toast
/// can tell of an ability that works better here (the city's SCANNER picks up faint signals far off).
/// It acts on SaveGameService.AreaReady, after any save or carried state is restored and before the arrival autosave,
/// so the unlock is in that checkpoint (played straight from the editor, it unlocks a few frames in). The first time, a NEW ABILITY toast shows with a hint; arriving again, or
/// loading a save that already has it, unlocks silently.
/// </summary>
public class AbilityUnlockOnArrival : MonoBehaviour
{
    [SerializeField] private AbilityId ability = AbilityId.Camo;
    [Tooltip("More abilities unlocked here too, announced in the same toast.")]
    [SerializeField] private AbilityId[] alsoUnlock = new AbilityId[0];
    [Tooltip("Shown under the abilities' names the first time they unlock.")]
    [SerializeField] private string hint = "Hold TAB to equip. Fish can't see you while it's on";
    [SerializeField, Min(1f)] private float noticeSeconds = 6f;

    [Header("Upgrade notice")]
    [Tooltip("An ability that works better in this area, announced after the unlock the first time. Empty for none.")]
    [SerializeField] private AbilityId upgraded = AbilityId.Empty;
    [SerializeField] private string upgradeHint = "";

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
        if (wheel == null) return;
        var unlocked = new System.Collections.Generic.List<AbilityId>();
        if (wheel.Unlock(ability)) unlocked.Add(ability);
        foreach (AbilityId other in alsoUnlock)
            if (wheel.Unlock(other)) unlocked.Add(other);
        if (unlocked.Count == 0) return;
        UnlockedHere = true;
        string names = string.Join(" + ", unlocked.ConvertAll(AbilityNames.Label));
        HudToast.Show(unlocked.Count == 1 ? "NEW ABILITY" : "NEW ABILITIES", names, WithWheelKey(hint), Cyan, noticeSeconds, AbilityIcons.For(unlocked[0]));
        if (upgraded != AbilityId.Empty && !string.IsNullOrEmpty(upgradeHint)) StartCoroutine(AnnounceUpgrade());
    }

    // After the unlock toast has had its time.
    private IEnumerator AnnounceUpgrade()
    {
        yield return new WaitForSeconds(noticeSeconds + 0.4f);
        HudToast.Show("UPGRADE", AbilityNames.Label(upgraded), WithWheelKey(upgradeHint), Amber, noticeSeconds, AbilityIcons.For(upgraded));
    }
}
