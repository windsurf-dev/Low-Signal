using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// A banner across the top of the screen for objective news, in the HUD's angular style:
///  - "!! NEW OBJECTIVE !!" with the new objective under it, whenever an area's objective changes. The quest trackers
///    (the Shallows guardian's, level 2's and the city's) call Report with their objective every frame. Arriving in an
///    area (a new game, or travelling on) announces the objective it opens on; loading a save or a checkpoint doesn't.
///  - Warn, for other objective-related warnings, such as going somewhere too early (AreaWarning).
/// It has its own place on screen, so it never replaces a toast shown at the same moment (CODE FRAGMENT B and the
/// objective that follows it, say). It waits while a cutscene, the mission transmission or a full-screen panel (the
/// keypad) is up, then shows the latest news, and it hides while the game is paused.
/// </summary>
public class ObjectiveAlert : MonoBehaviour
{
    // Narrow enough to sit between the energy panel (top left) and the objective panel (top right).
    private const float Width = 400f;
    private const float Seconds = 4.5f;

    private static ObjectiveAlert current;
    private static Object lastTracker;
    private static string lastObjective;
    // Set when an area has just been arrived in, until its tracker's first objective has been announced.
    private static bool announceArrival;

    private CanvasGroup group;
    private Image glow, outline;
    private Text kicker, title;
    private Color accent;
    private float shownAt = -1f;
    private bool waiting;
    private string pendingKicker, pendingTitle;
    private Color pendingAccent;
    private SoundId pendingSound;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
        lastTracker = null;
        lastObjective = null;
        announceArrival = false;
    }

    // After SaveGameService clears its events (SubsystemRegistration), before the first scene loads.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SaveGameService.AreaReady -= AreaReady;
        SaveGameService.AreaReady += AreaReady;
    }

    private static void AreaReady(Scene scene)
    {
        // An arrival saves once the area is ready; loading a save doesn't.
        bool arrived = SaveGameService.Instance != null && SaveGameService.Instance.ArrivalSavePending;
        announceArrival = false;
        if (!arrived) return;
        if (lastTracker is Component tracker && tracker != null && tracker.gameObject.scene == scene) Show(lastObjective);
        else announceArrival = true;
    }

    /// <summary>The objective most recently reported by any tracker, or null.</summary>
    public static string CurrentObjective => lastTracker != null ? lastObjective : null;

    /// <summary>The banner's text while it is showing (or waiting to show), or null; for checks and tests.</summary>
    public static string Showing => current == null ? null
        : current.waiting ? current.pendingKicker + " " + current.pendingTitle
        : current.shownAt >= 0f ? current.kicker.text + " " + current.title.text : null;

    /// <summary>
    /// A quest tracker's objective, reported every frame (or whenever it may have changed). A change from what this same
    /// tracker reported before is announced as a new objective. A tracker's first report is announced only on arriving
    /// in the area (not on loading a save), or if announceFirst says the quest has only just begun.
    /// </summary>
    public static void Report(Object tracker, string objective, bool announceFirst = false)
    {
        if (tracker == null || string.IsNullOrEmpty(objective)) return;
        bool first = tracker != lastTracker;
        bool changed = first ? announceFirst || announceArrival : objective != lastObjective;
        if (first) announceArrival = false;
        lastTracker = tracker;
        lastObjective = objective;
        if (changed && !Loading) Show(objective);
    }

    /// <summary>Announces an objective as new, such as the first one once the mission transmission has ended.</summary>
    public static void Show(string objective) => Display("!! NEW OBJECTIVE !!", objective, Amber, SoundId.ObjectiveAlert);

    /// <summary>A warning in the same place, such as being somewhere ahead of the objective.</summary>
    public static void Warn(string heading, string text) => Display("!! " + heading + " !!", text, Red, SoundId.UiDenied);

    private static bool Loading => SaveGameService.Instance != null && SaveGameService.Instance.IsLoading;

    private static void Display(string kickerText, string titleText, Color colour, SoundId sound)
    {
        if (string.IsNullOrEmpty(titleText)) return;
        if (current == null) current = Build();
        current.pendingKicker = kickerText;
        current.pendingTitle = titleText;
        current.pendingAccent = colour;
        current.pendingSound = sound;
        current.waiting = true;
    }

    /// <summary>Cutscenes, the transmission, full-screen panels and a fade between areas hold the banner back until they're done.</summary>
    private static bool Held => GuardianIntroCutscene.IsPlaying || ShallowsCrashIntro.IsPlaying || MissionBriefing.IsPlaying
                                || ExitCutscene.IsPlaying || ScreenFade.Showing || InteractionPrompt.PanelOwnsInput;

    private static ObjectiveAlert Build()
    {
        GameObject canvas = CreateCanvas("Objective Alert", new Vector2(1280f, 720f), 26);
        var alert = canvas.AddComponent<ObjectiveAlert>();
        Font heading = LoadFont("Michroma-Regular", alert), body = LoadFont("TitilliumWeb-SemiBold", alert);
        RectTransform panel = CreateRect("Alert", canvas.transform);
        // Top centre, clear of the quest tracker (top right) and the toasts (above the robot).
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, -28f);
        panel.sizeDelta = new Vector2(Width, 92f);
        alert.group = panel.gameObject.AddComponent<CanvasGroup>();
        alert.group.alpha = 0f;
        alert.group.blocksRaycasts = false;
        BuildAngularPanel(panel, 14, out alert.glow, out alert.outline);
        alert.kicker = AddText(Place(CreateRect("Kicker", panel), 0f, 10f, Width, 20f), heading, 15, "", Amber, TextAnchor.MiddleCenter);
        alert.title = AddText(Place(CreateRect("Objective", panel), 18f, 32f, Width - 36f, 52f), body, 16, "", Ice, TextAnchor.MiddleCenter);
        alert.title.horizontalOverflow = HorizontalWrapMode.Wrap;
        // Truncate, so best fit shrinks a long objective to fit rather than letting it spill out of the panel.
        alert.title.verticalOverflow = VerticalWrapMode.Truncate;
        alert.title.resizeTextForBestFit = true;
        alert.title.resizeTextMinSize = 11;
        alert.title.resizeTextMaxSize = 16;
        return alert;
    }

    private void Update()
    {
        if (waiting && !Held && !SaveGameService.IsPaused)
        {
            waiting = false;
            kicker.text = pendingKicker;
            title.text = pendingTitle;
            accent = pendingAccent;
            kicker.color = accent;
            glow.color = WithAlpha(accent, 0.35f);
            outline.color = WithAlpha(accent, 0.9f);
            shownAt = Time.unscaledTime;
            GameAudio.PlayUI(pendingSound);
        }
        if (shownAt < 0f)
        {
            group.alpha = 0f;
            return;
        }
        float age = Time.unscaledTime - shownAt;
        // Drops in, holds, then fades over its last half second; the !! heading blinks three times as it arrives.
        float alpha = Mathf.Clamp01(age / 0.2f) * Mathf.Clamp01((Seconds - age) / 0.5f);
        group.alpha = SaveGameService.IsPaused || Held ? 0f : alpha;
        group.transform.localScale = Vector3.one * Mathf.Lerp(1.1f, 1f, SmoothStep01(Mathf.Clamp01(age / 0.25f)));
        bool blinkOff = age < 1.2f && Mathf.Repeat(age, 0.4f) > 0.26f;
        kicker.color = WithAlpha(accent, blinkOff ? 0.25f : 1f);
        if (age >= Seconds) shownAt = -1f;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }
}
