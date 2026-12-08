using UnityEngine;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// A short message under the crosshair, in the HUD's angular style: a small label, a title and a line of detail, such
/// as DATA ENTRY ACQUIRED or NEW ABILITY. Call HudToast.Show from anywhere; a newer toast replaces the one showing.
/// It builds its own canvas in the active scene on first use, and hides while the game is paused or a cutscene plays.
/// </summary>
public class HudToast : MonoBehaviour
{
    private const float Width = 420f;

    private static HudToast current;

    private CanvasGroup group;
    private Image glow, outline, icon;
    private Text kicker, title, detail;
    private float shownAt = -1f, seconds;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;

    /// <summary>
    /// Shows a toast for the given seconds. The kicker is the small label above the title; icon is optional. It chimes
    /// as it appears; pass another sound to suit the message, or SoundId.None for silence.
    /// </summary>
    public static void Show(string kicker, string title, string detail, Color accent, float seconds, Sprite icon = null, SoundId sound = SoundId.UiToast)
    {
        GameAudio.PlayUI(sound);
        if (current == null) current = Build();
        current.Display(kicker, title, detail, accent, seconds, icon);
    }

    /// <summary>The title of the toast showing now, or null; for checks and tests.</summary>
    public static string Showing => current != null && current.group.alpha > 0f ? current.title.text : null;

    private static HudToast Build()
    {
        GameObject canvas = CreateCanvas("HUD Toast", new Vector2(1280f, 720f), 25);
        var toast = canvas.AddComponent<HudToast>();
        Font heading = LoadFont("Michroma-Regular", toast), body = LoadFont("TitilliumWeb-SemiBold", toast);
        RectTransform panel = CreateRect("Toast", canvas.transform);
        // Above the robot and just below the low-energy warning (which ends 236 px down), clear of both.
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = new Vector2(0f, 80f);
        panel.sizeDelta = new Vector2(Width, 78f);
        toast.group = panel.gameObject.AddComponent<CanvasGroup>();
        toast.group.alpha = 0f;
        toast.group.blocksRaycasts = false;
        BuildAngularPanel(panel, 14, out toast.glow, out toast.outline);
        toast.icon = AddImage(Place(CreateRect("Icon", panel), 18f, 21f, 36f, 36f), null);
        toast.kicker = AddText(Place(CreateRect("Kicker", panel), 0f, 10f, Width, 14f), heading, 10, "", Dim, TextAnchor.MiddleCenter);
        toast.title = AddText(Place(CreateRect("Title", panel), 0f, 26f, Width, 24f), heading, 18, "", Ice, TextAnchor.MiddleCenter);
        toast.detail = AddText(Place(CreateRect("Detail", panel), 0f, 52f, Width, 18f), body, 15, "", Dim, TextAnchor.MiddleCenter);
        return toast;
    }

    private void Display(string kickerText, string titleText, string detailText, Color accent, float showSeconds, Sprite iconSprite)
    {
        kicker.text = string.IsNullOrEmpty(kickerText) ? "" : "// " + kickerText;
        title.text = titleText;
        title.color = accent;
        detail.text = detailText ?? "";
        glow.color = WithAlpha(accent, 0.3f);
        outline.color = WithAlpha(accent, 0.8f);
        icon.sprite = iconSprite;
        icon.enabled = iconSprite != null;
        icon.color = accent;
        seconds = Mathf.Max(0.5f, showSeconds);
        shownAt = Time.unscaledTime;
    }

    private void Update()
    {
        if (shownAt < 0f) return;
        float age = Time.unscaledTime - shownAt;
        bool hidden = SaveGameService.IsPaused || GuardianIntroCutscene.IsPlaying || ShallowsCrashIntro.IsPlaying;
        // Pops in, holds, then fades over its last half second.
        float alpha = Mathf.Clamp01(age / 0.2f) * Mathf.Clamp01((seconds - age) / 0.5f);
        group.alpha = hidden ? 0f : alpha;
        group.transform.localScale = Vector3.one * Mathf.Lerp(1.08f, 1f, SmoothStep01(Mathf.Clamp01(age / 0.25f)));
        if (age >= seconds) shownAt = -1f;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }
}
