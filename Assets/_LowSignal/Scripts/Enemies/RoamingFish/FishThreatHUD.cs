using UnityEngine;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// The robot's threat readout for RoamingFish, built on first use by any fish: a small tag at the top of the screen.
/// It shows SUSPICIOUS in amber, with a bar for how close the most aware fish is to giving chase, while a fish is
/// noticing the robot or looking into something; and HUNTED in pulsing red while one is chasing. A bite flashes the
/// screen red and shows a HULL IMPACT toast with the energy lost; a jelly's shock (Zap) flashes it pale blue. It hides while paused, in cutscenes, and once the
/// robot has lost power.
/// </summary>
public class FishThreatHUD : MonoBehaviour
{
    private const float TagWidth = 330f;
    private const float TagHeight = 36f;

    private static FishThreatHUD current;

    private CanvasGroup tagGroup;
    private Image tagGlow, tagOutline, tagIcon, flash;
    private Text tagText;
    private RectTransform bar;
    private float flashAt = -100f;
    private Color flashColour = Red;
    private PowerFailure power;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;

    /// <summary>Builds the readout in the active scene if it isn't there yet.</summary>
    public static void Ensure()
    {
        if (current == null) current = Build();
    }

    /// <summary>Flashes the screen for a bite that took this much energy.</summary>
    public static void Hit(float energy)
    {
        Ensure();
        current.flashAt = Time.unscaledTime;
        current.flashColour = Red;
        HudToast.Show("WARNING", "HULL IMPACT", "-" + Mathf.RoundToInt(energy) + " ENERGY", Red, 2f);
    }

    /// <summary>Flashes the screen electric blue for a jelly's shock that took this much energy.</summary>
    public static void Zap(float energy)
    {
        Ensure();
        current.flashAt = Time.unscaledTime;
        current.flashColour = Ice;
        HudToast.Show("WARNING", "ELECTRIC SHOCK", "-" + Mathf.RoundToInt(energy) + " ENERGY", Cyan, 2f, null, SoundId.None);
    }

    /// <summary>The tag's text while it shows, or null; for checks and tests.</summary>
    public static string Showing => current != null && current.tagGroup.alpha > 0.5f ? current.tagText.text : null;

    private static FishThreatHUD Build()
    {
        GameObject canvas = CreateCanvas("Fish Threat", new Vector2(1280f, 720f), 22);
        var hud = canvas.AddComponent<FishThreatHUD>();
        Font heading = LoadFont("Michroma-Regular", hud);

        hud.flash = AddImage(Stretch(CreateRect("Bite Flash", canvas.transform)), null);
        hud.flash.color = WithAlpha(Red, 0f);

        // Above the low-energy warning, which starts 40 px down.
        RectTransform tag = CreateRect("Threat Tag", canvas.transform);
        tag.anchorMin = tag.anchorMax = tag.pivot = new Vector2(0.5f, 1f);
        tag.anchoredPosition = new Vector2(0f, -4f);
        tag.sizeDelta = new Vector2(TagWidth, TagHeight);
        hud.tagGroup = tag.gameObject.AddComponent<CanvasGroup>();
        hud.tagGroup.alpha = 0f;
        hud.tagGroup.blocksRaycasts = false;
        BuildAngularPanel(tag, 10, out hud.tagGlow, out hud.tagOutline);
        hud.tagIcon = AddImage(Place(CreateRect("Icon", tag), 14f, 10f, 14f, 14f), DiamondSprite(28, 0f));
        hud.tagText = AddText(Place(CreateRect("Text", tag), 36f, 0f, TagWidth - 48f, TagHeight - 6f), heading, 12, "", Ice, TextAnchor.MiddleLeft);
        RectTransform track = Place(CreateRect("Awareness Track", tag), 36f, TagHeight - 9f, TagWidth - 52f, 3f);
        AddImage(track, null).color = WithAlpha(Amber, 0.2f);
        hud.bar = Place(CreateRect("Awareness", track), 0f, 0f, 0f, 3f);
        AddImage(hud.bar, null).color = Amber;
        return hud;
    }

    private void Update()
    {
        if (power == null) power = FindFirstObjectByType<PowerFailure>();
        bool hidden = SaveGameService.IsPaused || GuardianIntroCutscene.IsPlaying || ShallowsCrashIntro.IsPlaying
            || (power != null && power.IsDead);
        bool hunted = false, suspicious = false;
        float awareness = 0f;
        foreach (RoamingFish fish in RoamingFish.All)
        {
            hunted |= fish.IsHunting;
            suspicious |= fish.IsSuspicious;
            if (!fish.IsHunting) awareness = Mathf.Max(awareness, fish.Awareness);
        }
        suspicious |= awareness >= 0.15f;
        Color accent = hunted ? Red : Amber;
        if (hunted)
            SetText("HUNTED  —  BREAK LINE OF SIGHT");
        else if (suspicious)
            SetText("SUSPICIOUS");
        bool show = !hidden && (hunted || suspicious);
        tagGroup.alpha = Mathf.MoveTowards(tagGroup.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 5f);
        float pulse = hunted ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f) : 0f;
        tagGlow.color = WithAlpha(accent, Mathf.Lerp(0.25f, 0.6f, pulse));
        tagOutline.color = accent;
        tagIcon.color = accent;
        tagText.color = hunted ? Color.Lerp(Ice, Red, pulse) : Ice;
        float track = ((RectTransform)bar.parent).sizeDelta.x;
        bar.sizeDelta = new Vector2(hunted ? 0f : track * awareness, bar.sizeDelta.y);
        bar.parent.gameObject.SetActive(!hunted);
        float since = Time.unscaledTime - flashAt;
        flash.color = WithAlpha(flashColour, hidden ? 0f : 0.35f * Mathf.Clamp01(1f - since / 0.6f));
    }

    private void SetText(string value)
    {
        if (tagText.text != value) tagText.text = value;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }
}
