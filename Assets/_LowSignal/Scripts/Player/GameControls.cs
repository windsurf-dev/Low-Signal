using UnityEngine;
using UnityEngine.InputSystem;

public static class GameControls
{
    private const string Prefix = "LowSignal.Control.";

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

            return PlayerPrefs.GetString(baseKey + ".MouseName", "Left Mouse") switch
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

            return PlayerPrefs.GetString(baseKey + ".MouseName", "Left Mouse") switch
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
            return PlayerPrefs.GetString(baseKey + ".MouseName", "Left Mouse") switch
            {
                "Left Mouse" => "LMB",
                "Right Mouse" => "RMB",
                "Middle Mouse" => "MMB",
                _ => "MOUSE"
            };
        }

        Key key = (Key)PlayerPrefs.GetInt(baseKey, (int)Defaults[i]);
        return key == Key.None ? "-" : key.ToString().ToUpperInvariant();
    }
}