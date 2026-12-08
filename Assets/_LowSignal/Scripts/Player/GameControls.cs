using UnityEngine;
using UnityEngine.InputSystem;

public static class GameControls
{
    private const string Prefix = "LowSignal.Control.";

    /// <summary>The mouse button a mouse-bound control uses until it is rebound: abilities fire on the right button.</summary>
    public const string DefaultMouse = "Right Mouse";

    public enum Action
    {
        Forward,
        Backward,
        Left,
        Right,
        SwimUp,
        SwimDown,
        Boost,
        Hub,
        Activate
    }

    private static readonly string[] Names =
    {
        "Forward", "Backward", "Left", "Right",
        "Swim Up", "Swim Down", "Boost",
        "Hub", "Activate"
    };

    private static readonly Key[] Defaults =
    {
        Key.W, Key.S, Key.A, Key.D,
        Key.E, Key.Q, Key.Space,
        Key.Tab, Key.None
    };

    public static bool IsHeld(Action action)
    {
        int i = (int)action;
        string baseKey = Prefix + Names[i];

        if (PlayerPrefs.GetInt(baseKey + ".Mouse", i == 8 ? 1 : 0) == 1)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;

            return PlayerPrefs.GetString(baseKey + ".MouseName", DefaultMouse) switch
            {
                "Left Mouse" => mouse.leftButton.isPressed,
                "Right Mouse" => mouse.rightButton.isPressed,
                "Middle Mouse" => mouse.middleButton.isPressed,
                _ => false
            };
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return false;

        Key key = (Key)PlayerPrefs.GetInt(baseKey, (int)Defaults[i]);
        return key != Key.None && kb[key].isPressed;
    }

    public static bool WasPressedThisFrame(Action action)
    {
        int i = (int)action;
        string baseKey = Prefix + Names[i];

        if (PlayerPrefs.GetInt(baseKey + ".Mouse", i == 8 ? 1 : 0) == 1)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;

            return PlayerPrefs.GetString(baseKey + ".MouseName", DefaultMouse) switch
            {
                "Left Mouse" => mouse.leftButton.wasPressedThisFrame,
                "Right Mouse" => mouse.rightButton.wasPressedThisFrame,
                "Middle Mouse" => mouse.middleButton.wasPressedThisFrame,
                _ => false
            };
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return false;

        Key key = (Key)PlayerPrefs.GetInt(baseKey, (int)Defaults[i]);
        return key != Key.None && kb[key].wasPressedThisFrame;
    }

    /// <summary>Short label for HUD keycaps (e.g., "SPACE", "E", "LMB").</summary>
    public static string GetBindingLabel(Action action)
    {
        int i = (int)action;
        string baseKey = Prefix + Names[i];

        if (PlayerPrefs.GetInt(baseKey + ".Mouse", i == 8 ? 1 : 0) == 1)
        {
            return PlayerPrefs.GetString(baseKey + ".MouseName", DefaultMouse) switch
            {
                "Left Mouse" => "LMB",
                "Right Mouse" => "RMB",
                "Middle Mouse" => "MMB",
                _ => "MOUSE"
            };
        }

        Key key = (Key)PlayerPrefs.GetInt(baseKey, (int)Defaults[i]);
        return key == Key.None ? "-" : ShortKeyName(key);
    }

    /// <summary>
    /// A keycap-sized name: "LeftShift" becomes "LSHIFT", "Digit1" becomes "1", "UpArrow" becomes "UP", and so on,
    /// so long key names still fit the HUD's small keys.
    /// </summary>
    public static string ShortKeyName(Key key)
    {
        switch (key)
        {
            case Key.None: return "-";
            case Key.LeftShift: return "LSHIFT";
            case Key.RightShift: return "RSHIFT";
            case Key.LeftCtrl: return "LCTRL";
            case Key.RightCtrl: return "RCTRL";
            case Key.LeftAlt: return "LALT";
            case Key.RightAlt: return "RALT";
            case Key.LeftMeta: return "LWIN";
            case Key.RightMeta: return "RWIN";
            case Key.Backspace: return "BKSP";
            case Key.CapsLock: return "CAPS";
            case Key.Escape: return "ESC";
            case Key.Enter: return "ENTER";
            case Key.NumpadEnter: return "N.ENT";
            case Key.PageUp: return "PGUP";
            case Key.PageDown: return "PGDN";
            case Key.Insert: return "INS";
            case Key.Delete: return "DEL";
            case Key.UpArrow: return "UP";
            case Key.DownArrow: return "DOWN";
            case Key.LeftArrow: return "LEFT";
            case Key.RightArrow: return "RIGHT";
            case Key.Backquote: return "`";
            case Key.Minus: return "MINUS";
            case Key.Equals: return "=";
            case Key.LeftBracket: return "[";
            case Key.RightBracket: return "]";
            case Key.Backslash: return "\\";
            case Key.Semicolon: return ";";
            case Key.Quote: return "'";
            case Key.Comma: return ",";
            case Key.Period: return ".";
            case Key.Slash: return "/";
            case Key.ContextMenu: return "MENU";
            case Key.PrintScreen: return "PRTSC";
            case Key.ScrollLock: return "SCRLK";
            case Key.NumLock: return "NUMLK";
        }
        string name = key.ToString();
        if (name.StartsWith("Digit")) return name.Substring(5);
        if (name.StartsWith("Numpad")) return "N" + name.Substring(6).ToUpperInvariant();
        return name.ToUpperInvariant();
    }
}