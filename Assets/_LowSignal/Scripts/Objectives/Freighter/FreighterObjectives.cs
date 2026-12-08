using UnityEngine;
using UnityEngine.UI;
using static HudStyle;

/// <summary>The Sunken Freighter's progress flags (in LevelProgress), in one place.</summary>
public static class FreighterFlags
{
    public const string CrashSite = "checkpoint:1";
    /// <summary>The internal system's scan of the wreck has been heard out (it plays on reaching the crash site).</summary>
    public const string WreckScanned = "briefing:wreck-scan";
    public const string FragmentA = "fragment-a";
    public const string FragmentB = "fragment-b";
    public const string BoxesSolved = "light-boxes";
    public const string DoorUnlocked = "captain-door";
    /// <summary>The data entry, on the captain's deck (the flag keeps its first name, so saves still find it).</summary>
    public const string QuestPiece = "quest-piece";
    public const string VentHatch = "breakpoint:vent-hatch";
    public const string CaptainsDeck = "checkpoint:3";
}

/// <summary>
/// Level 2, The Sunken Freighter: holds the captain's door code (two halves, fragment A in the right cargo container and
/// fragment B in the crew locker) and shows the objective panel in the top-right corner: the next step, worked out from
/// the level's progress, and the code fragments found so far. Out of the cave (checkpoint 1), the internal system scans
/// the wreck and says what it found (a MissionBriefing transmission); the first objective follows once it has finished.
/// </summary>
public class FreighterObjectives : MonoBehaviour
{
    [Tooltip("First half of the captain's door code: on the data tablet in the right cargo container.")]
    [SerializeField] private string fragmentA = "38";
    [Tooltip("Second half: in the crew quarters' locker.")]
    [SerializeField] private string fragmentB = "61";
    [Tooltip("The internal system's scan of the wreck, on reaching the crash site (Audio/Voice/freighter_briefing.wav).")]
    [SerializeField] private Transmission wreckScan = new Transmission
    {
        voice = SoundId.FreighterBriefing,
        lines = new[]
        {
            "Wreck detected. Scanning.",
            "A data entry is signalling from the captain's deck.",
            "The deck is sealed behind a door with a coded lock.",
            "The code is split in two, somewhere aboard. Start with the cargo hold.",
            "The hull is cracked in places. BOOST can break through.",
        },
        starts = new[] { 0.35f, 3.45f, 6.84f, 10.09f, 15.96f },
        length = 20.53f,
    };

    private static FreighterObjectives current;
    // Heard out since checkpoint 1 was last reached in play: SIGNAL LOST goes back to that checkpoint's save, made
    // before the scan ended, and shouldn't make the robot sit through it again.
    private static bool scanHeard;

    private LevelProgress progress;
    private CanvasGroup group;
    private Text objectiveText, codeText;
    private RectTransform panel, codeLabel;
    private bool scanning;

    public static FreighterObjectives Current => current;
    public string FragmentA => fragmentA;
    public string FragmentB => fragmentB;
    public string Code => fragmentA + fragmentB;
    public LevelProgress Progress => progress != null ? progress : progress = LevelProgress.For(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
        scanHeard = false;
    }

    private void Awake() => current = this;

    private void OnDestroy()
    {
        if (current == this) current = null;
        if (progress != null) progress.Changed -= Reached;
    }

    private void Start()
    {
        Progress.Changed += Reached;
        Build();
    }

    // Reaching the crash site in play (not by loading) means a run through the level, so the scan is new to it.
    private void Reached(string flag)
    {
        if (flag == FreighterFlags.CrashSite) scanHeard = false;
    }

    private const string StandBy = "Stand by: scanning the wreck";

    /// <summary>What to do next, from what has been done.</summary>
    public string Objective
    {
        get
        {
            LevelProgress p = Progress;
            bool a = p.Has(FreighterFlags.FragmentA), b = p.Has(FreighterFlags.FragmentB);
            // Arriving from the Shallows, the robot is still in the cave; checkpoint 1 is where it opens onto the wreck.
            if (!a && !b && !p.Has(FreighterFlags.CrashSite)) return "Continue through the cave to the sunken freighter";
            if (!a && !b && !p.Has(FreighterFlags.WreckScanned)) return StandBy;
            if (!a && !b) return "Find the captain's code. SCAN the cargo hold for the container that holds part of it";
            if (!a) return "SCAN the cargo hold for the container holding code fragment A";
            if (!b) return p.Has(FreighterFlags.BoxesSolved)
                ? "Take code fragment B from the open crew locker"
                : "Crew quarters: charge the three light boxes with your LIGHT, in the right order";
            if (!p.Has(FreighterFlags.DoorUnlocked)) return "Enter the code at the panel in the engine room";
            if (!p.Has(FreighterFlags.VentHatch)) return "BOOST through the cracked hatch in the engine room ceiling";
            if (!p.Has(FreighterFlags.QuestPiece))
                return p.Has(FreighterFlags.CaptainsDeck) ? "Recover the data entry from the captain's deck" : "Find your way through the vents to the captain's door";
            return "BOOST out through the cracked bridge window";
        }
    }

    /// <summary>The code as found so far: "38 --" until fragment B is found, for instance.</summary>
    public string KnownCode
    {
        get
        {
            string a = Progress.Has(FreighterFlags.FragmentA) ? fragmentA : new string('-', fragmentA.Length);
            string b = Progress.Has(FreighterFlags.FragmentB) ? fragmentB : new string('-', fragmentB.Length);
            return "A " + a + "   B " + b;
        }
    }

    private void Update()
    {
        Scan();
        if (group == null) return;
        bool show = !SaveGameService.IsPaused && !InteractionPrompt.PanelOwnsInput;
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        string objective = Objective;
        if (objectiveText.text != objective)
        {
            objectiveText.text = objective;
            Fit(objective);
        }
        // Waiting on the scan isn't announced as an objective: the voice is playing, and its end announces the first one.
        if (objective != StandBy) ObjectiveAlert.Report(this, objective);
        string code = KnownCode;
        if (codeText.text != code) codeText.text = code;
    }

    // Out of the cave, the scan plays once; until it has been heard out (a reload partway replays it), the objective
    // waits on it, and its end brings in the first one.
    private void Scan()
    {
        LevelProgress p = Progress;
        if (scanning || p.Has(FreighterFlags.WreckScanned) || !p.Has(FreighterFlags.CrashSite)) return;
        if (p.Has(FreighterFlags.FragmentA) || p.Has(FreighterFlags.FragmentB) || SaveGameService.IsPaused) return;
        if (scanHeard)
        {
            p.Set(FreighterFlags.WreckScanned);
            return;
        }
        if (MissionBriefing.Play(wreckScan, false, Heard)) scanning = true;
    }

    private void Heard()
    {
        scanning = false;
        scanHeard = true;
        Progress.Set(FreighterFlags.WreckScanned);
        // Announced even when the scan replays after a load (where a tracker's first objective isn't).
        ObjectiveAlert.Show(Objective);
    }

    /// <summary>Grows the panel downward to fit the objective, moving the code row below it, so a long one never runs into it.</summary>
    private void Fit(string objective)
    {
        float height = Mathf.Max(44f, Mathf.Ceil(PreferredHeight(objectiveText, objective)) + 2f);
        objectiveText.rectTransform.sizeDelta = new Vector2(296f, height);
        float codeAt = 52f + height + 4f;
        codeLabel.anchoredPosition = new Vector2(18f, -(codeAt + 2f));
        codeText.rectTransform.anchoredPosition = new Vector2(70f, -codeAt);
        panel.sizeDelta = new Vector2(330f, codeAt + 28f);
    }

    private void Build()
    {
        GameObject canvas = CreateCanvas("Freighter Objective", new Vector2(1280f, 720f), 20);
        canvas.transform.SetParent(transform, false);
        Font heading = LoadFont("Michroma-Regular", this), body = LoadFont("TitilliumWeb-SemiBold", this);
        panel = CreateRect("Objective Panel", canvas.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 1f);
        panel.anchoredPosition = new Vector2(-32f, -32f);
        panel.sizeDelta = new Vector2(330f, 126f);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        BuildAngularPanel(panel, 18, out Image glow, out Image outline);
        glow.color = WithAlpha(Cyan, 0.3f);
        outline.color = Cyan;
        AddText(Place(CreateRect("Label", panel), 18f, 10f, 200f, 16f), heading, 10, "// OBJECTIVE", Dim, TextAnchor.MiddleLeft);
        AddText(Place(CreateRect("Title", panel), 18f, 28f, 300f, 20f), heading, 14, "THE SUNKEN FREIGHTER", Cyan, TextAnchor.MiddleLeft);
        objectiveText = AddText(Place(CreateRect("Objective", panel), 18f, 52f, 296f, 44f), body, 15, "", Ice, TextAnchor.UpperLeft);
        objectiveText.horizontalOverflow = HorizontalWrapMode.Wrap;
        objectiveText.verticalOverflow = VerticalWrapMode.Overflow;
        codeLabel = Place(CreateRect("Code Label", panel), 18f, 100f, 120f, 18f);
        AddText(codeLabel, heading, 10, "CODE", Dim, TextAnchor.MiddleLeft);
        codeText = AddText(Place(CreateRect("Code", panel), 70f, 98f, 244f, 22f), heading, 14, "", Amber, TextAnchor.MiddleLeft);
    }
}
