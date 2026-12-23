using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The settings' keys and buttons as Input System binding paths. The settings keep TS's codes (KeyboardEvent.code such
    /// as KeyA, Mouse2 for the right button; the standard-mapping button indices), so a TS keymap means the same keys here.
    /// </summary>
    public static partial class Bindings
    {
        /// <summary>the ride actions (Ride.inputactions) and their TS keymap names</summary>
        public static readonly (string action, string ts)[] RIDE =
        {
            ("Left", "left"), ("Right", "right"), ("Tuck", "tuck"), ("Brake", "brake"), ("Jump", "jump"), ("Grab", "grab"),
            ("Squat", "squat"), ("PressNose", "pressNose"), ("PressTail", "pressTail"), ("Skate", "skate"), ("AcrossLeft", "acrossLeft"),
            ("AcrossRight", "acrossRight"), ("Restart", "restart"),
            ("Trial", "trial"), ("Boost", "boost"), ("Lift", "lift"), ("Replay", "replay"), ("Rewind", "rewind"),
            ("Board", "board"), ("Piste", "piste"), ("Map", "map"),
        };

        /// <summary>
        /// The Input System 1.20.1 <c>Key</c> names by value, up to <c>IMESelected</c>, where the keys with no
        /// KeyboardEvent.code begin. An alias (AltGr, LeftWindows) is the same value as its first name, so only that is listed.
        /// </summary>
        public static readonly string[] KeyNames =
        {
            "None", "Space", "Enter", "Tab", "Backquote", "Quote", "Semicolon", "Comma", "Period", "Slash", "Backslash",
            "LeftBracket", "RightBracket", "Minus", "Equals", "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
            "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z", "Digit1", "Digit2", "Digit3", "Digit4", "Digit5",
            "Digit6", "Digit7", "Digit8", "Digit9", "Digit0", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "LeftCtrl",
            "RightCtrl", "LeftMeta", "RightMeta", "ContextMenu", "Escape", "LeftArrow", "RightArrow", "UpArrow", "DownArrow",
            "Backspace", "PageDown", "PageUp", "Home", "End", "Insert", "Delete", "CapsLock", "NumLock", "PrintScreen",
            "ScrollLock", "Pause", "NumpadEnter", "NumpadDivide", "NumpadMultiply", "NumpadPlus", "NumpadMinus", "NumpadPeriod",
            "NumpadEquals", "Numpad0", "Numpad1", "Numpad2", "Numpad3", "Numpad4", "Numpad5", "Numpad6", "Numpad7", "Numpad8",
            "Numpad9", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "OEM1", "OEM2", "OEM3", "OEM4",
            "OEM5",
        };

        static readonly Dictionary<string, string> Renamed = new Dictionary<string, string>
        {
            ["LeftArrow"] = "ArrowLeft", ["RightArrow"] = "ArrowRight", ["UpArrow"] = "ArrowUp", ["DownArrow"] = "ArrowDown",
            ["LeftShift"] = "ShiftLeft", ["RightShift"] = "ShiftRight", ["LeftAlt"] = "AltLeft", ["RightAlt"] = "AltRight",
            ["LeftCtrl"] = "ControlLeft", ["RightCtrl"] = "ControlRight", ["LeftMeta"] = "MetaLeft", ["RightMeta"] = "MetaRight",
            ["LeftBracket"] = "BracketLeft", ["RightBracket"] = "BracketRight", ["Equals"] = "Equal",
            ["NumpadPlus"] = "NumpadAdd", ["NumpadMinus"] = "NumpadSubtract", ["NumpadPeriod"] = "NumpadDecimal",
            ["NumpadEquals"] = "NumpadEqual",
        };

        /// <summary>each code's key name (Key.None left out)</summary>
        static readonly Dictionary<string, string> NameByCode =
            KeyNames.Skip(1).GroupBy(n => Code(n)).ToDictionary(g => g.Key, g => g.First());

        /// <summary>the KeyboardEvent.code of the Input System key with value <paramref name="key"/>, or null past the table</summary>
        public static string Code(int key) => key >= 0 && key < KeyNames.Length ? Code(KeyNames[key]) : null;

        static string Code(string name)
        {
            if (Renamed.TryGetValue(name, out var c)) return c;
            return name.Length == 1 ? "Key" + name : name;
        }

        /// <summary>the binding path of a TS code, or null for one this keyboard has no key for</summary>
        public static string KeyPath(string code)
        {
            if (code == "Mouse2") return "<Mouse>/rightButton";
            if (!NameByCode.TryGetValue(code ?? "", out var n)) return null;
            if (n.StartsWith("Digit")) n = n.Substring(5);
            return "<Keyboard>/" + char.ToLowerInvariant(n[0]) + n.Substring(1);
        }

        /// <summary>the binding path of a standard-mapping button (TS sim/Pad.ts PAD)</summary>
        public static string PadPath(int b)
        {
            switch (b)
            {
                case 0: return "<Gamepad>/buttonSouth"; case 1: return "<Gamepad>/buttonEast"; case 2: return "<Gamepad>/buttonWest"; case 3: return "<Gamepad>/buttonNorth";
                case 4: return "<Gamepad>/leftShoulder"; case 5: return "<Gamepad>/rightShoulder"; case 6: return "<Gamepad>/leftTrigger"; case 7: return "<Gamepad>/rightTrigger";
                case 8: return "<Gamepad>/select"; case 9: return "<Gamepad>/start"; case 10: return "<Gamepad>/leftStickPress"; case 11: return "<Gamepad>/rightStickPress";
                case 12: return "<Gamepad>/dpad/up"; case 13: return "<Gamepad>/dpad/down"; case 14: return "<Gamepad>/dpad/left"; case 15: return "<Gamepad>/dpad/right";
                case 17: return "<DualShockGamepad>/touchpadButton";
                default: return null; // 16, the PS / Guide button: the Input System has none on a plain gamepad
            }
        }

        /// <summary>
        /// the binding paths of a TS action's keys and buttons in the settings; a key this keyboard has none for, or a button
        /// the Input System can't read, is left out
        /// </summary>
        public static string[] Paths(Settings s, string ts) =>
            s.keys(ts).Select(KeyPath).Concat(s.padKeys(ts).Select(PadPath)).Where(p => p != null).ToArray();
    }
}
