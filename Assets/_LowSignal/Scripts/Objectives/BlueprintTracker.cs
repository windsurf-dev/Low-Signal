using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// Put one in an area with BlueprintCaches. It tracks the area's blueprint recovery:
///  - A quest panel in the top-right corner, like the Shallows guardian's: the objective, how many caches are
///    downloaded out of the area's total, and a gem for each.
///  - Downloading: next to a cache that is not yet downloaded (in reach, nothing in between), a prompt shows HOLD F
///    DOWNLOAD BLUEPRINT with a progress bar; holding the key for the download time downloads it. Letting go drains it.
///  - Each download shows a BLUEPRINT ACQUIRED toast and, in a game started from the title screen, autosaves as a
///    checkpoint, so recovered blueprints are kept.
/// </summary>
public class BlueprintTracker : MonoBehaviour
{
    private const float PromptHeight = 44f;
    private const float PromptKeySize = 26f;

    [Header("Quest")]
    [SerializeField] private string title = "BLUEPRINT RECOVERY";
    [SerializeField] private string objective = "Scan for blueprint signals";
    [SerializeField] private string completeText = "All blueprints recovered";

    [Header("Downloading")]
    [SerializeField] private Key interactKey = Key.F;
    [Tooltip("How close the robot must be to a cache to download it, in metres.")]
    [SerializeField, Min(0.5f)] private float reach = 3.5f;
    [Tooltip("Seconds the key must be held to download a cache.")]
    [SerializeField, Min(0.1f)] private float downloadSeconds = 1.5f;
    [Tooltip("Autosave after each download, in a game started from the title screen.")]
    [SerializeField] private bool checkpointOnDownload = true;

    private UnderwaterSwimController player;
    private Collider playerCollider;
    private PowerFailure power;
    private GameObject canvasObject;
    private CanvasGroup panelGroup, promptGroup;
    private Text countText, objectiveText;
    private Image[] gems = new Image[0];
    private Sprite gemFilled, gemEmpty;
    private RectTransform panel, prompt, progressBar;
    private Keycap promptKey;
    private BlueprintCache holding;
    private SoundLoop downloadSound;

    public int Total { get; private set; }
    public int Collected { get; private set; }
    /// <summary>The cache the robot can download now, or null.</summary>
    public BlueprintCache Target { get; private set; }
    /// <summary>How far the current download has got, 0 to 1.</summary>
    public float Progress { get; private set; }

    private void OnEnable() => BlueprintCache.AnyDownloaded += Downloaded;
    private void OnDisable() => BlueprintCache.AnyDownloaded -= Downloaded;

    private void Start()
    {
        FindPlayer();
        Count();
        Build();
    }

    private void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
    }

    private void FindPlayer()
    {
        player = FindFirstObjectByType<UnderwaterSwimController>();
        if (player == null) return;
        playerCollider = player.GetComponent<Collider>();
        power = player.GetComponent<PowerFailure>();
    }

    private void Count()
    {
        Total = Collected = 0;
        foreach (BlueprintCache cache in BlueprintCache.All)
        {
            if (cache.gameObject.scene != gameObject.scene) continue;
            Total++;
            if (cache.IsDownloaded) Collected++;
        }
    }

    private void Update()
    {
        if (player == null) FindPlayer();
        Count();
        bool cutscene = GuardianIntroCutscene.IsPlaying || ShallowsCrashIntro.IsPlaying;
        bool canAct = player != null && player.isActiveAndEnabled && !player.LookBlocked && !cutscene
            && Cursor.lockState == CursorLockMode.Locked && Application.isFocused
            && !SaveGameService.InputBlockedThisFrame && (power == null || !power.IsDead);
        Target = canAct ? Nearest() : null;
        if (Target != holding) Progress = 0f;
        holding = Target;
        bool held = Target != null && Keyboard.current != null && Keyboard.current[interactKey].isPressed;
        Progress = held ? Progress + Time.deltaTime / downloadSeconds : Mathf.MoveTowards(Progress, 0f, Time.deltaTime * 3f);
        if (held && downloadSound == null) downloadSound = GameAudio.Loop(SoundId.DownloadLoop);
        else if (!held && downloadSound != null) { downloadSound.Stop(0.15f); downloadSound = null; }
        if (held && Progress >= 1f)
        {
            Progress = 0f;
            downloadSound?.Stop(0.05f);
            downloadSound = null;
            Target.CompleteDownload();
        }
        UpdatePanel(cutscene);
        UpdatePrompt(cutscene);
    }

    /// <summary>
    /// The nearest cache in reach of the robot that is not yet downloaded and has nothing solid in between, whether or
    /// not the player can act on it right now (Target is this, but only while the game has input).
    /// </summary>
    public BlueprintCache Nearest()
    {
        if (player == null) return null;
        Vector3 from = playerCollider != null ? playerCollider.bounds.center : player.transform.position;
        BlueprintCache best = null;
        float bestDistance = reach;
        foreach (BlueprintCache cache in BlueprintCache.All)
        {
            if (cache.IsDownloaded || cache.gameObject.scene != gameObject.scene) continue;
            float distance = Vector3.Distance(from, cache.Centre);
            if (distance > bestDistance || Blocked(from, cache)) continue;
            best = cache;
            bestDistance = distance;
        }
        return best;
    }

    private bool Blocked(Vector3 from, BlueprintCache cache)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(from, cache.Centre - from, Vector3.Distance(from, cache.Centre), ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<BlueprintCache>() == cache) continue;
            if (hit.collider.GetComponentInParent<UnderwaterSwimController>() != null) continue;
            return true;
        }
        return false;
    }

    private void Downloaded(BlueprintCache cache)
    {
        if (cache.gameObject.scene != gameObject.scene) return;
        Count();
        bool done = Collected >= Total;
        HudToast.Show("DATA CACHE", "BLUEPRINT ACQUIRED",
            done ? completeText : Collected + " / " + Total + " recovered", Cyan, 3f, null, SoundId.DownloadDone);
        if (checkpointOnDownload && SaveGameService.Instance.SessionActive) SaveGameService.Instance.TrySave(out _);
    }

    // ---------- HUD ----------

    private void Build()
    {
        canvasObject = CreateCanvas("Blueprint Tracker", new Vector2(1280f, 720f), 20);
        Font heading = LoadFont("Michroma-Regular", this), body = LoadFont("TitilliumWeb-SemiBold", this);

        // The quest panel, anchored and pivoted on the top-right corner, so it stays there at any resolution.
        panel = CreateRect("Quest Panel", canvasObject.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 1f);
        panel.anchoredPosition = new Vector2(-32f, -32f);
        panel.sizeDelta = new Vector2(320f, 104f);
        panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
        panelGroup.alpha = 0f;
        BuildAngularPanel(panel, 18, out Image glow, out Image outline);
        glow.color = WithAlpha(Cyan, 0.3f);
        outline.color = Cyan;
        AddText(Place(CreateRect("Label", panel), 18f, 10f, 200f, 16f), heading, 10, "// OBJECTIVE", Dim, TextAnchor.MiddleLeft);
        AddText(Place(CreateRect("Title", panel), 18f, 28f, 290f, 20f), heading, 14, title, Cyan, TextAnchor.MiddleLeft);
        objectiveText = AddText(Place(CreateRect("Objective", panel), 18f, 54f, 284f, 22f), body, 16, objective, Ice, TextAnchor.MiddleLeft);
        countText = AddText(Place(CreateRect("Count", panel), 240f, 76f, 62f, 22f), heading, 14, "", Amber, TextAnchor.MiddleRight);
        gemFilled = DiamondSprite(14, 0f);
        gemEmpty = DiamondSprite(14, 1.5f);
        gems = new Image[Total];
        for (int i = 0; i < Total; i++)
            gems[i] = AddImage(Place(CreateRect("Blueprint " + (i + 1), panel), 18f + i * 22f, 80f, 14f, 14f), gemEmpty);

        // The download prompt, low in the middle of the screen like the pickup prompt.
        prompt = CreateRect("Download Prompt", canvasObject.transform);
        prompt.anchorMin = prompt.anchorMax = prompt.pivot = new Vector2(0.5f, 0f);
        prompt.anchoredPosition = new Vector2(0f, 150f);
        promptGroup = prompt.gameObject.AddComponent<CanvasGroup>();
        promptGroup.alpha = 0f;
        BuildAngularPanel(prompt, 12, out Image promptGlow, out Image promptOutline);
        promptGlow.color = WithAlpha(Cyan, 0.3f);
        promptOutline.color = WithAlpha(Cyan, 0.7f);
        promptKey = new Keycap("Interact", prompt, heading, interactKey.ToString().ToUpperInvariant(), 11,
            new Vector2(PromptKeySize, PromptKeySize), () => Keyboard.current != null && Keyboard.current[interactKey].isPressed);
        promptKey.PlaceAt(14f, (PromptHeight - PromptKeySize - KeyTravel) * 0.5f);
        Text text = AddText(Place(CreateRect("Text", prompt), 14f + PromptKeySize + 12f, 0f, 260f, PromptHeight), heading, 13,
            "HOLD  <color=#" + ColorUtility.ToHtmlStringRGB(Cyan) + ">DOWNLOAD BLUEPRINT</color>", Ice, TextAnchor.MiddleLeft);
        float width = 14f + PromptKeySize + 12f + Mathf.Ceil(text.preferredWidth) + 22f;
        prompt.sizeDelta = new Vector2(width, PromptHeight);
        RectTransform track = Place(CreateRect("Progress Track", prompt), 12f, PromptHeight - 7f, width - 24f, 3f);
        AddImage(track, null).color = WithAlpha(Cyan, 0.15f);
        progressBar = Place(CreateRect("Progress", track), 0f, 0f, 0f, 3f);
        AddImage(progressBar, null).color = Cyan;
    }

    private void UpdatePanel(bool cutscene)
    {
        if (panelGroup == null) return;
        bool show = Total > 0 && player != null && !SaveGameService.IsPaused && !cutscene;
        panelGroup.alpha = Mathf.MoveTowards(panelGroup.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        string count = Collected + " / " + Total;
        if (countText.text != count) countText.text = count;
        string line = Total > 0 && Collected >= Total ? completeText : objective;
        if (objectiveText.text != line) objectiveText.text = line;
        if (Total > 0) ObjectiveAlert.Report(this, line);
        for (int i = 0; i < gems.Length; i++)
        {
            bool have = i < Collected;
            gems[i].sprite = have ? gemFilled : gemEmpty;
            gems[i].color = have ? Cyan : Dim;
        }
    }

    private void UpdatePrompt(bool cutscene)
    {
        if (promptGroup == null) return;
        promptKey.Animate(Time.unscaledDeltaTime, 0.08f, Cyan);
        bool show = Target != null && !SaveGameService.IsPaused && !cutscene;
        promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        float track = ((RectTransform)progressBar.parent).sizeDelta.x;
        progressBar.sizeDelta = new Vector2(track * Mathf.Clamp01(Progress), progressBar.sizeDelta.y);
    }
}
