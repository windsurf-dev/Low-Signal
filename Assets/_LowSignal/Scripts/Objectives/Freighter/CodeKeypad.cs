using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// The code panel's keypad, full screen in the HUD's style: type the digits (number row or keypad), BACKSPACE to erase,
/// ENTER to try the code, ESC to step away. It shows the code fragments found so far. While it's up the robot holds
/// still and the other controls wait (InteractionPrompt.Blocked). A wrong code flashes red and clears.
/// </summary>
public class CodeKeypad : MonoBehaviour
{
    private const int Digits = 4;

    private static CodeKeypad current;

    private UnderwaterSwimController robot;
    private AbilityWheel wheel;
    private PowerFailure power;
    private Func<string, bool> submit;
    private FreighterObjectives objectives;
    private string typed = "";
    private Text[] slots;
    private Text status, fragments;
    private Image outline;
    private float flashUntil = -1f;
    private float closeAt = -1f;

    public static bool IsOpen => current != null;
    /// <summary>What has been typed so far, for tests.</summary>
    public static string Typed => current != null ? current.typed : "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;

    public static void Open(UnderwaterSwimController robot, FreighterObjectives objectives, Func<string, bool> submit)
    {
        if (current != null || robot == null) return;
        current = new GameObject("Code Keypad").AddComponent<CodeKeypad>();
        current.Begin(robot, objectives, submit);
    }

    /// <summary>Closes it and gives the controls back.</summary>
    public static void Close()
    {
        if (current != null) Destroy(current.gameObject);
    }

    private void Begin(UnderwaterSwimController who, FreighterObjectives owner, Func<string, bool> check)
    {
        robot = who;
        objectives = owner;
        submit = check;
        wheel = robot.GetComponent<AbilityWheel>();
        power = robot.GetComponent<PowerFailure>();
        InteractionPrompt.Blocked = true;
        // The robot holds still at the panel.
        if (wheel != null) { wheel.CloseForPause(); wheel.enabled = false; }
        robot.enabled = false;
        var body = robot.GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic) body.linearVelocity = Vector3.zero;
        Build();
        Refresh();
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
        InteractionPrompt.Blocked = false;
        bool dead = power != null && power.IsDead;
        if (robot != null && !dead) robot.enabled = true;
        if (wheel != null && !dead) wheel.enabled = true;
    }

    /// <summary>Types a digit, erases, or confirms, as the keys would; for the keys and for tests.</summary>
    public static void Press(char key)
    {
        if (current == null) return;
        if (char.IsDigit(key)) current.Type(key);
        else if (key == '\b') current.Erase();
        else if (key == '\n') current.Confirm();
    }

    private void Update()
    {
        if (power != null && power.IsDead) { Destroy(gameObject); return; }
        if (closeAt > 0f)
        {
            if (Time.unscaledTime >= closeAt) Destroy(gameObject);
            return;
        }
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && !SaveGameService.IsPaused)
        {
            if (keyboard.escapeKey.wasPressedThisFrame) { Destroy(gameObject); return; }
            for (int d = 0; d <= 9; d++)
            {
                if (keyboard[DigitKey(d)].wasPressedThisFrame || keyboard[Key.Numpad0 + d].wasPressedThisFrame)
                    Type((char)('0' + d));
            }
            if (keyboard.backspaceKey.wasPressedThisFrame) Erase();
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Confirm();
        }
        if (flashUntil > 0f && Time.unscaledTime >= flashUntil)
        {
            flashUntil = -1f;
            typed = "";
            outline.color = Cyan;
            status.text = "ENTER THE ACCESS CODE";
            status.color = Ice;
            Refresh();
        }
    }

    /// <summary>
    /// The number-row key for a digit. The Input System lists the number row 1 to 9 and then 0 (Digit0 comes after
    /// Digit9), so Digit0 + d would land on Shift, Alt and so on; the numpad, by contrast, runs 0 to 9.
    /// </summary>
    public static Key DigitKey(int digit) => digit == 0 ? Key.Digit0 : Key.Digit1 + (digit - 1);

    private void Type(char digit)
    {
        if (flashUntil > 0f || typed.Length >= Digits) return;
        typed += digit;
        GameAudio.PlayUI(SoundId.KeypadBeep, 1f, 1f + 0.04f * (digit - '0'));
        Refresh();
    }

    private void Erase()
    {
        if (flashUntil > 0f || typed.Length == 0) return;
        typed = typed.Substring(0, typed.Length - 1);
        GameAudio.PlayUI(SoundId.KeypadBeep, 0.7f, 0.8f);
        Refresh();
    }

    private void Confirm()
    {
        if (flashUntil > 0f || typed.Length < Digits) return;
        if (submit != null && submit(typed))
        {
            status.text = "ACCESS GRANTED";
            status.color = Cyan;
            closeAt = Time.unscaledTime + 1f;
            return;
        }
        GameAudio.PlayUI(SoundId.AccessDenied);
        status.text = "ACCESS DENIED";
        status.color = Red;
        outline.color = Red;
        flashUntil = Time.unscaledTime + 0.9f;
    }

    private void Refresh()
    {
        for (int i = 0; i < slots.Length; i++) slots[i].text = i < typed.Length ? typed[i].ToString() : "_";
        if (objectives != null) fragments.text = "FRAGMENTS FOUND   " + objectives.KnownCode;
    }

    private void Build()
    {
        GameObject canvas = CreateCanvas("Code Keypad Canvas", new Vector2(1280f, 720f), 40);
        canvas.transform.SetParent(transform, false);
        Font heading = LoadFont("Michroma-Regular", this), body = LoadFont("TitilliumWeb-SemiBold", this);
        RectTransform shade = Stretch(CreateRect("Shade", canvas.transform));
        AddImage(shade, null).color = new Color(0f, 0.02f, 0.04f, 0.65f);

        RectTransform panel = CreateRect("Keypad", canvas.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(460f, 300f);
        BuildAngularPanel(panel, 20, out Image glow, out outline);
        glow.color = WithAlpha(Cyan, 0.3f);
        outline.color = Cyan;
        AddText(Place(CreateRect("Label", panel), 24f, 16f, 400f, 16f), heading, 10, "// ACCESS PANEL", Dim, TextAnchor.MiddleLeft);
        AddText(Place(CreateRect("Title", panel), 24f, 36f, 412f, 24f), heading, 16, "CAPTAIN'S DECK", Cyan, TextAnchor.MiddleLeft);
        status = AddText(Place(CreateRect("Status", panel), 24f, 70f, 412f, 22f), heading, 12, "ENTER THE ACCESS CODE", Ice, TextAnchor.MiddleLeft);

        slots = new Text[Digits];
        float slotWidth = 64f, gap = 16f, left = (460f - (Digits * slotWidth + (Digits - 1) * gap)) * 0.5f;
        for (int i = 0; i < Digits; i++)
        {
            RectTransform slot = Place(CreateRect("Digit " + (i + 1), panel), left + i * (slotWidth + gap), 106f, slotWidth, 76f);
            BuildAngularPanel(slot, 10, out Image slotGlow, out Image slotOutline);
            slotGlow.color = WithAlpha(Cyan, 0.15f);
            slotOutline.color = WithAlpha(Cyan, 0.6f);
            slots[i] = AddText(Stretch(CreateRect("Value", slot)), heading, 34, "_", Ice, TextAnchor.MiddleCenter);
        }
        fragments = AddText(Place(CreateRect("Fragments", panel), 24f, 200f, 412f, 22f), heading, 12, "", Amber, TextAnchor.MiddleCenter);
        AddText(Place(CreateRect("Help", panel), 24f, 240f, 412f, 40f), body, 15,
            "0-9  type     BACKSPACE  erase     ENTER  confirm     ESC  step away", Dim, TextAnchor.MiddleCenter);
    }
}
