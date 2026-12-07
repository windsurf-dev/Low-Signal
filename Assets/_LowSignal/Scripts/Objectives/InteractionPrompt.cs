using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// The interact prompt for Interactables: low in the middle of the screen, the F keycap and the action (PRESS or HOLD),
/// with a progress bar for held actions, in the same style as the blueprint download prompt. Made on first use by any
/// Interactable; it lives in that area. It only acts while the game has input: unpaused, cursor locked, robot powered,
/// no cutscene and nothing else (such as the code panel) holding the controls.
/// </summary>
public class InteractionPrompt : MonoBehaviour
{
    private const float Height = 44f;
    private const float KeySize = 26f;
    private const Key InteractKey = Key.F;

    private static InteractionPrompt current;

    /// <summary>True while a full-screen panel (the code keypad) has the controls; the prompt hides and ignores F.</summary>
    public static bool Blocked
    {
        get => blocked;
        set { if (value != blocked) blockedChangedFrame = Time.frameCount; blocked = value; }
    }
    private static bool blocked;
    private static int blockedChangedFrame = -1;
    /// <summary>True while a panel has the controls, or on the frame it let them go (so its Esc doesn't also pause).</summary>
    public static bool PanelOwnsInput => blocked || blockedChangedFrame == Time.frameCount;

    private UnderwaterSwimController player;
    private Collider playerCollider;
    private PowerFailure power;
    private CanvasGroup group;
    private Keycap key;
    private Text text;
    private RectTransform panel, bar;
    private Font heading;
    private string shownPrompt;
    private float progress;
    private bool waitForRelease;

    /// <summary>The interactable the prompt is on now, or null.</summary>
    public static Interactable Target { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { current = null; Target = null; blocked = false; blockedChangedFrame = -1; }

    public static void Ensure()
    {
        if (current != null || !Application.isPlaying) return;
        current = new GameObject("Interaction Prompt").AddComponent<InteractionPrompt>();
    }

    private void Awake() => Build();

    private void OnDestroy()
    {
        if (current == this) { current = null; Target = null; }
    }

    private void Update()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<UnderwaterSwimController>();
            if (player != null) { playerCollider = player.GetComponent<Collider>(); power = player.GetComponent<PowerFailure>(); }
        }
        bool cutscene = GuardianIntroCutscene.IsPlaying || ShallowsCrashIntro.IsPlaying;
        bool canAct = player != null && player.isActiveAndEnabled && !player.LookBlocked && !cutscene && !Blocked
            && Cursor.lockState == CursorLockMode.Locked && Application.isFocused
            && !SaveGameService.InputBlockedThisFrame && (power == null || !power.IsDead);
        Interactable target = canAct ? Nearest() : null;
        if (target != Target) { progress = 0f; waitForRelease = target != null && Held; }
        Target = target;

        if (Target != null)
        {
            if (waitForRelease && !Held) waitForRelease = false;
            if (!waitForRelease)
            {
                if (Target.HoldSeconds <= 0f)
                {
                    if (Keyboard.current != null && Keyboard.current[InteractKey].wasPressedThisFrame) Use(Target);
                }
                else
                {
                    progress = Held ? progress + Time.deltaTime / Target.HoldSeconds : Mathf.MoveTowards(progress, 0f, Time.deltaTime * 3f);
                    if (progress >= 1f) Use(Target);
                }
            }
        }
        Refresh();
    }

    private static bool Held => Keyboard.current != null && Keyboard.current[InteractKey].isPressed;

    private void Use(Interactable target)
    {
        progress = 0f;
        waitForRelease = true;
        target.Interact(player);
    }

    /// <summary>The nearest available interactable in reach, with nothing solid in between.</summary>
    public Interactable Nearest()
    {
        if (player == null) return null;
        Vector3 from = playerCollider != null ? playerCollider.bounds.center : player.transform.position;
        Interactable best = null;
        float bestDistance = float.MaxValue;
        foreach (Interactable item in Interactable.All)
        {
            if (item == null || !item.Available || item.gameObject.scene != player.gameObject.scene) continue;
            float distance = Vector3.Distance(from, item.Focus);
            if (distance > item.Reach || distance >= bestDistance || Obstructed(from, item)) continue;
            best = item;
            bestDistance = distance;
        }
        return best;
    }

    private static bool Obstructed(Vector3 from, Interactable item)
    {
        Vector3 to = item.Focus;
        foreach (RaycastHit hit in Physics.RaycastAll(from, to - from, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore))
        {
            if (item.Owns(hit.collider) || hit.collider.GetComponentInParent<UnderwaterSwimController>() != null) continue;
            return true;
        }
        return false;
    }

    // ---------- HUD ----------

    private void Build()
    {
        GameObject canvas = CreateCanvas("Interaction Prompt Canvas", new Vector2(1280f, 720f), 21);
        canvas.transform.SetParent(transform, false);
        heading = LoadFont("Michroma-Regular", this);
        panel = CreateRect("Prompt", canvas.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0f);
        panel.anchoredPosition = new Vector2(0f, 150f);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        BuildAngularPanel(panel, 12, out Image glow, out Image outline);
        glow.color = WithAlpha(Cyan, 0.3f);
        outline.color = WithAlpha(Cyan, 0.7f);
        key = new Keycap("Interact", panel, heading, InteractKey.ToString().ToUpperInvariant(), 11, new Vector2(KeySize, KeySize), () => Held);
        key.PlaceAt(14f, (Height - KeySize - KeyTravel) * 0.5f);
        text = AddText(Place(CreateRect("Text", panel), 14f + KeySize + 12f, 0f, 400f, Height), heading, 13, "", Ice, TextAnchor.MiddleLeft);
        RectTransform track = Place(CreateRect("Progress Track", panel), 12f, Height - 7f, 100f, 3f);
        AddImage(track, null).color = WithAlpha(Cyan, 0.15f);
        bar = Place(CreateRect("Progress", track), 0f, 0f, 0f, 3f);
        AddImage(bar, null).color = Cyan;
    }

    private void Refresh()
    {
        key.Animate(Time.unscaledDeltaTime, 0.08f, Cyan);
        bool show = Target != null && !SaveGameService.IsPaused;
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        string wanted = Target != null ? (Target.HoldSeconds > 0f ? "H:" : "P:") + Target.Prompt : null;
        if (Target != null && wanted != shownPrompt)
        {
            shownPrompt = wanted;
            string verb = Target.HoldSeconds > 0f ? "HOLD" : "PRESS";
            text.text = verb + "  <color=#" + ColorUtility.ToHtmlStringRGB(Cyan) + ">" + Target.Prompt + "</color>";
            float width = 14f + KeySize + 12f + Mathf.Ceil(text.preferredWidth) + 22f;
            panel.sizeDelta = new Vector2(width, Height);
            var track = (RectTransform)bar.parent;
            track.sizeDelta = new Vector2(width - 24f, 3f);
            track.gameObject.SetActive(Target.HoldSeconds > 0f);
        }
        var parent = (RectTransform)bar.parent;
        bar.sizeDelta = new Vector2(parent.sizeDelta.x * Mathf.Clamp01(progress), 3f);
    }
}
