using System;
using UnityEngine;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// A spoken transmission from the robot's internal system, with subtitles: what was voiced, line by line, and when.
/// The voices are made by Audio/Source~/make_voice.py, which also prints the lines' start times and the length.
/// </summary>
[Serializable]
public class Transmission
{
    public SoundId voice = SoundId.MissionBriefing;
    public string speaker = "INTERNAL SYSTEM";
    [Tooltip("The subtitles, one per spoken line, as in make_voice.py.")]
    public string[] lines = new string[0];
    [Tooltip("Seconds into the voice clip at which each line starts; make_voice.py prints them.")]
    public float[] starts = new float[0];
    [Tooltip("Length of the voice in seconds, for timing the subtitles if the clip is missing.")]
    [Min(1f)] public float length = 1f;
}

/// <summary>
/// The robot's internal system speaking up: right after the Shallows crash intro, so the player knows why it is going
/// deeper (find the artifact), and in level 2 (FreighterObjectives' wreck scan, ExitCutscene's way to the city). A
/// transmission panel in the bottom-left corner shows who is talking, a level meter that moves with the voice, and
/// subtitles in step with it. Play carries on underneath; it pauses and hides with the game. When it ends, the area's
/// current objective can be announced (ObjectiveAlert), as after the crash. ShallowsCrashIntro starts that one with
/// Begin as the intro hands over; others start with Play.
/// </summary>
public class MissionBriefing : MonoBehaviour
{
    private const float Width = 560f;
    private const float PanelHeight = 96f, SubtitleTop = 52f, SubtitleHeight = 34f;
    private const float VoiceDelay = 0.5f;
    private const int Bars = 9;
    private const float CharactersPerSecond = 40f;
    private const string FallbackObjective = "Find the artifact, far below";

    /// <summary>The transmission after the Shallows crash (Audio/Voice/mission_briefing.wav).</summary>
    public static Transmission AfterCrash => new Transmission
    {
        voice = SoundId.MissionBriefing,
        lines = new[]
        {
            "Internal system online.",
            "Scout vessel lost. Surface uplink: no carrier.",
            "Mission parameters unchanged.",
            "Your objective is to find the artifact, far below.",
            "Hydroelectric generators installed. Watch your energy. If it runs out, so do you.",
            "Humanity has faith in you.",
        },
        starts = new[] { 0.35f, 2.49f, 7.75f, 10.16f, 14.09f, 22.06f },
        length = 24.19f,
    };

    private static MissionBriefing current;

    private Transmission transmission;
    private bool announceObjective;
    private Action finished;
    private CanvasGroup group;
    private Text subtitle;
    private RectTransform panel;
    private int sizedFor = -1;
    private RectTransform[] bars;
    private Image[] barImages;
    private AudioSource voice;
    private AudioClip clip;
    private readonly float[] levels = new float[256];
    private float age, clock, closing = -1f;
    private bool voiceStarted, voiceHeard;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;

    /// <summary>True from Begin or Play until the panel has gone.</summary>
    public static bool IsPlaying => current != null;
    /// <summary>The subtitle showing now (as typed so far), or null; for checks and tests.</summary>
    public static string Subtitle => current != null && current.subtitle != null ? current.subtitle.text : null;
    /// <summary>Seconds into the transmission's voice; for checks and tests.</summary>
    public static float Clock => current != null ? current.clock : 0f;
    /// <summary>The voice of the transmission playing, or SoundId.None; for checks and tests.</summary>
    public static SoundId Playing => current != null ? current.transmission.voice : SoundId.None;

    /// <summary>Starts the transmission after the crash, unless one is already playing; it ends by announcing the objective.</summary>
    public static void Begin() => Play(AfterCrash, true);

    /// <summary>
    /// Starts a transmission, unless one is already playing (then returns false). When it ends, it announces the
    /// area's current objective if asked to, and calls finished (before that announcement).
    /// </summary>
    public static bool Play(Transmission transmission, bool announceObjective, Action finished = null)
    {
        if (current != null || transmission == null) return false;
        current = new GameObject("Mission Briefing").AddComponent<MissionBriefing>();
        current.transmission = transmission;
        current.announceObjective = announceObjective;
        current.finished = finished;
        return true;
    }

    private void Start()
    {
        Build();
        GameAudio.PlayUI(SoundId.TransmissionOpen);
    }

    private void Update()
    {
        bool paused = SaveGameService.IsPaused;
        if (!paused) age += Time.unscaledDeltaTime;
        if (!voiceStarted && age >= VoiceDelay)
        {
            voiceStarted = true;
            voice = GameAudio.PlayUI(transmission.voice);
            clip = voice != null ? voice.clip : null;
        }
        // Follow the voice itself where possible, so the subtitles stay with it through slow motion and pauses.
        bool speaking = voice != null && clip != null && voice.clip == clip && voice.isPlaying;
        if (speaking)
        {
            clock = voice.time;
            voiceHeard = true;
        }
        else if (voiceStarted && !paused)
        {
            clock = voiceHeard ? Mathf.Max(clock, transmission.length) + Time.unscaledDeltaTime : clock + Time.unscaledDeltaTime;
        }

        ShowLine();
        ShowLevels(speaking && !paused);

        float shown = Mathf.Clamp01(age / 0.3f);
        if (closing < 0f && clock >= transmission.length + 0.6f)
        {
            closing = age;
            GameAudio.PlayUI(SoundId.TransmissionClose);
            Action done = finished;
            finished = null;
            done?.Invoke();
            // Announced once the panel has gone (ObjectiveAlert waits while this is playing).
            if (announceObjective) ObjectiveAlert.Show(ObjectiveAlert.CurrentObjective ?? FallbackObjective);
        }
        if (closing >= 0f)
        {
            shown *= 1f - Mathf.Clamp01((age - closing) / 0.4f);
            if (age - closing >= 0.4f)
            {
                Destroy(gameObject);
                return;
            }
        }
        group.alpha = paused ? 0f : shown;
    }

    private void ShowLine()
    {
        string[] lines = transmission.lines;
        float[] starts = transmission.starts;
        int index = -1;
        for (int i = 0; i < starts.Length && i < lines.Length; i++)
            if (clock >= starts[i]) index = i;
        if (index < 0)
        {
            subtitle.text = "";
            return;
        }
        string line = lines[index];
        if (index != sizedFor) Fit(line, index);
        int typed = Mathf.Clamp(Mathf.CeilToInt((clock - starts[index]) * CharactersPerSecond), 0, line.Length);
        subtitle.text = line.Substring(0, typed);
    }

    /// <summary>Grows the panel (upward) to fit the whole line, before it types out, so long lines never spill out of it.</summary>
    private void Fit(string line, int index)
    {
        sizedFor = index;
        float height = Mathf.Max(SubtitleHeight, Mathf.Ceil(PreferredHeight(subtitle, line)) + 2f);
        subtitle.rectTransform.sizeDelta = new Vector2(subtitle.rectTransform.sizeDelta.x, height);
        panel.sizeDelta = new Vector2(Width, Mathf.Max(PanelHeight, SubtitleTop + height + 14f));
    }

    private void ShowLevels(bool speaking)
    {
        float level = 0f;
        if (speaking)
        {
            voice.GetOutputData(levels, 0);
            float sum = 0f;
            foreach (float s in levels) sum += s * s;
            level = Mathf.Clamp01(Mathf.Sqrt(sum / levels.Length) * 6f);
        }
        for (int i = 0; i < Bars; i++)
        {
            // Taller in the middle, each bar flickering on its own so it reads as a live signal.
            float shape = 1f - Mathf.Abs(i - (Bars - 1) * 0.5f) / Bars;
            float flicker = 0.55f + 0.45f * Mathf.PerlinNoise(Time.unscaledTime * 9f, i * 1.7f);
            float height = Mathf.Lerp(3f, 34f, level * shape * flicker);
            bars[i].sizeDelta = new Vector2(4f, Mathf.Lerp(bars[i].sizeDelta.y, height, Time.unscaledDeltaTime * 20f));
            barImages[i].color = WithAlpha(Cyan, 0.45f + 0.55f * level);
        }
    }

    private void Build()
    {
        GameObject canvas = CreateCanvas("Mission Briefing Canvas", new Vector2(1280f, 720f), 24);
        canvas.transform.SetParent(transform, false);
        Font heading = LoadFont("Michroma-Regular", this), body = LoadFont("TitilliumWeb-SemiBold", this);
        panel = CreateRect("Transmission", canvas.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 0f);
        panel.anchoredPosition = new Vector2(32f, 32f);
        panel.sizeDelta = new Vector2(Width, PanelHeight);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        BuildAngularPanel(panel, 16, out Image glow, out Image outline);
        glow.color = WithAlpha(Cyan, 0.3f);
        outline.color = WithAlpha(Cyan, 0.85f);

        // The level meter, on the left.
        bars = new RectTransform[Bars];
        barImages = new Image[Bars];
        for (int i = 0; i < Bars; i++)
        {
            RectTransform bar = CreateRect("Level " + (i + 1), panel);
            bar.anchorMin = bar.anchorMax = new Vector2(0f, 0.5f);
            bar.pivot = new Vector2(0.5f, 0.5f);
            bar.anchoredPosition = new Vector2(28f + i * 7f, 0f);
            bar.sizeDelta = new Vector2(4f, 3f);
            bars[i] = bar;
            barImages[i] = AddImage(bar, null);
        }

        const float left = 104f;
        AddText(Place(CreateRect("Kicker", panel), left, 12f, Width - left - 16f, 14f), heading, 10, "// INCOMING TRANSMISSION", Dim, TextAnchor.MiddleLeft);
        AddText(Place(CreateRect("Speaker", panel), left, 28f, Width - left - 16f, 20f), heading, 14, transmission.speaker, Cyan, TextAnchor.MiddleLeft);
        subtitle = AddText(Place(CreateRect("Subtitle", panel), left, SubtitleTop, Width - left - 16f, SubtitleHeight), body, 16, "", Ice, TextAnchor.UpperLeft);
        subtitle.horizontalOverflow = HorizontalWrapMode.Wrap;
        subtitle.verticalOverflow = VerticalWrapMode.Overflow;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }
}
