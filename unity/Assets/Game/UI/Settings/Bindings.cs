using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-455 (U-72): the settings' key and button slots on the Input System. The settings keep TS's codes
    /// (KeyboardEvent.code such as KeyA, Mouse2 for the right button; the standard-mapping button indices), so a TS
    /// keymap means the same keys here. `Apply` rebuilds the ride map's keyboard and pad bindings from them; the sticks
    /// stay as they are (TS: the sticks are fixed).
    /// </summary>
    public static class Bindings
    {
        /// <summary>the ride actions (Ride.inputactions) and their TS keymap names</summary>
        public static readonly (string action, string ts)[] RIDE =
        {
            ("Left", "left"), ("Right", "right"), ("Tuck", "tuck"), ("Brake", "brake"), ("Jump", "jump"), ("Grab", "grab"), ("Squat", "squat"),
            ("PressNose", "pressNose"), ("PressTail", "pressTail"), ("Skate", "skate"), ("Restart", "restart"),
            ("Trial", "trial"), ("Boost", "boost"), ("Lift", "lift"), ("Replay", "replay"), ("Rewind", "rewind"),
            ("Board", "board"), ("Piste", "piste"), ("Map", "map"),
        };

        static readonly Dictionary<Key, string> RENAMED = new Dictionary<Key, string>
        {
            [Key.LeftArrow] = "ArrowLeft", [Key.RightArrow] = "ArrowRight", [Key.UpArrow] = "ArrowUp", [Key.DownArrow] = "ArrowDown",
            [Key.LeftShift] = "ShiftLeft", [Key.RightShift] = "ShiftRight", [Key.LeftAlt] = "AltLeft", [Key.RightAlt] = "AltRight",
            [Key.LeftCtrl] = "ControlLeft", [Key.RightCtrl] = "ControlRight", [Key.LeftMeta] = "MetaLeft", [Key.RightMeta] = "MetaRight",
            [Key.LeftBracket] = "BracketLeft", [Key.RightBracket] = "BracketRight", [Key.Equals] = "Equal",
            [Key.NumpadPlus] = "NumpadAdd", [Key.NumpadMinus] = "NumpadSubtract", [Key.NumpadPeriod] = "NumpadDecimal", [Key.NumpadEquals] = "NumpadEqual",
        };
        static readonly Dictionary<string, Key> BY_CODE = Enum.GetValues(typeof(Key)).Cast<Key>().Where(k => k != Key.None && Code(k) != null)
            .GroupBy(Code).ToDictionary(g => g.Key, g => g.First());

        /// <summary>the KeyboardEvent.code of an Input System key</summary>
        public static string Code(Key k)
        {
            if (RENAMED.TryGetValue(k, out var c)) return c;
            string n = k.ToString();
            if (n.Length == 1) return "Key" + n;
            return k >= Key.IMESelected ? null : n;
        }

        /// <summary>the binding path of a TS code, or null for one this keyboard has no key for</summary>
        public static string KeyPath(string code)
        {
            if (code == "Mouse2") return "<Mouse>/rightButton";
            if (!BY_CODE.TryGetValue(code ?? "", out var k)) return null;
            string n = k.ToString();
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

        /// <summary>a pad's buttons in standard-mapping order (null where it has none)</summary>
        public static ButtonControl[] PadButtons(Gamepad p) => new[]
        {
            p.buttonSouth, p.buttonEast, p.buttonWest, p.buttonNorth, p.leftShoulder, p.rightShoulder, p.leftTrigger, p.rightTrigger,
            p.selectButton, p.startButton, p.leftStickButton, p.rightStickButton, p.dpad.up, p.dpad.down, p.dpad.left, p.dpad.right,
            null, (p as DualShockGamepad)?.touchpadButton,
        };

        /// <summary>the PS button (TS PAD.HOME) of a DualSense or DualShock 4, else null (the Input System gives other pads none)</summary>
        public static ButtonControl HomeButton(Gamepad p) =>
            p is DualSenseGamepadHID ds ? ds.playStationButton : p is DualShock4GamepadHID d4 ? d4.playStationButton : null;

        /// <summary>Options / Start or the PS button went down this frame: TS PAUSE_BUTTONS, which act as Esc</summary>
        public static bool PausePressed(Gamepad p) =>
            p != null && (p.startButton.wasPressedThisFrame || HomeButton(p)?.wasPressedThisFrame == true);

        /// <summary>D-pad right or a touchpad click went down this frame: the map's default buttons (TS DEFAULT_PAD.map)</summary>
        public static bool MapPadPressed(Gamepad p) =>
            p != null && (p.dpad.right.wasPressedThisFrame || (p as DualShockGamepad)?.touchpadButton.wasPressedThisFrame == true);

        /// <summary>the ride map's key and button bindings from the settings (the map is disabled while they change)</summary>
        public static void Apply(InputActionAsset asset, Settings s)
        {
            var map = asset.FindActionMap("Ride", true);
            bool was = map.enabled;
            map.Disable();
            foreach (var (name, ts) in RIDE)
            {
                var a = map.FindAction(name, true);
                for (int i = a.bindings.Count - 1; i >= 0; i--) a.ChangeBinding(i).Erase();
                foreach (var p in Paths(s, ts)) a.AddBinding(p);
            }
            if (was) map.Enable();
        }

        /// <summary>
        /// the binding paths of a TS action's keys and buttons in the settings; a key this keyboard has none for, or a button
        /// the Input System can't read, is left out
        /// </summary>
        public static string[] Paths(Settings s, string ts) =>
            s.keys(ts).Select(KeyPath).Concat(s.padKeys(ts).Select(PadPath)).Where(p => p != null).ToArray();

        /// <summary>the key pressed this frame, as a TS code (Mouse2 for the right button), else null</summary>
        public static string PressedKey()
        {
            if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) return "Mouse2";
            var kb = Keyboard.current;
            if (kb == null) return null;
            foreach (var k in kb.allKeys) if (k.wasPressedThisFrame) { var c = Code(k.keyCode); if (c != null) return c; }
            return null;
        }

        /// <summary>the standard-mapping index of a pad button down now (the triggers past half), else -1</summary>
        public static int DownButton(Gamepad p)
        {
            if (p == null) return -1;
            var bs = PadButtons(p);
            for (int i = 0; i < bs.Length; i++)
                if (bs[i] != null && (i == 6 || i == 7 ? bs[i].ReadValue() > 0.5f : bs[i].isPressed)) return i;
            return -1;
        }
    }
}
