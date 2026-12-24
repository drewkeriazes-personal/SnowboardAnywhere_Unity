using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The Input System side of the settings' key and button slots: `Apply` rebuilds the ride map's keyboard and pad
    /// bindings from them (the sticks stay as they are; TS: the sticks are fixed), the slots read the key or button
    /// pressed, and `ReadDevices` reads the raw keys and pad for the menus, the replay viewer and the map.
    /// </summary>
    public static partial class Bindings
    {
        /// <summary>the KeyboardEvent.code of an Input System key</summary>
        public static string Code(Key k) => Code((int)k);

        static readonly (DeviceKey key, Key control)[] DeviceKeys =
        {
            (DeviceKey.Up, Key.UpArrow), (DeviceKey.Down, Key.DownArrow), (DeviceKey.Left, Key.LeftArrow),
            (DeviceKey.Right, Key.RightArrow), (DeviceKey.Tab, Key.Tab), (DeviceKey.Enter, Key.Enter),
            (DeviceKey.NumpadEnter, Key.NumpadEnter), (DeviceKey.Space, Key.Space), (DeviceKey.Escape, Key.Escape),
            (DeviceKey.Q, Key.Q), (DeviceKey.E, Key.E), (DeviceKey.R, Key.R), (DeviceKey.B, Key.B), (DeviceKey.V, Key.V),
            (DeviceKey.C, Key.C), (DeviceKey.H, Key.H), (DeviceKey.P, Key.P), (DeviceKey.Minus, Key.Minus),
            (DeviceKey.Equals, Key.Equals), (DeviceKey.Comma, Key.Comma), (DeviceKey.Period, Key.Period),
            (DeviceKey.W, Key.W), (DeviceKey.A, Key.A), (DeviceKey.S, Key.S), (DeviceKey.D, Key.D), (DeviceKey.Home, Key.Home),
            (DeviceKey.Digit0, Key.Digit0), (DeviceKey.Numpad0, Key.Numpad0), (DeviceKey.NumpadPlus, Key.NumpadPlus),
            (DeviceKey.NumpadMinus, Key.NumpadMinus), (DeviceKey.I, Key.I), (DeviceKey.O, Key.O), (DeviceKey.L, Key.L),
            (DeviceKey.Delete, Key.Delete),
        };

        // ReadDevices runs every frame (MenuNav.Frame, the replay viewer, the map): the last pad's buttons, rebuilt only when the pad changes
        static Gamepad _readPad;
        static ButtonControl[] _readButtons;

        /// <summary>this frame's raw keys and pad buttons (either device may be null)</summary>
        public static DeviceSnapshot ReadDevices(Keyboard kb, Gamepad pad)
        {
            var d = new DeviceSnapshot { HasKeyboard = kb != null, HasPad = pad != null };
            if (kb != null)
            {
                d.AnyKeyPressed = kb.anyKey.wasPressedThisFrame;
                foreach (var (key, control) in DeviceKeys) d.SetKey(key, kb[control].isPressed, kb[control].wasPressedThisFrame);
                // either Shift
                d.SetKey(DeviceKey.Shift, kb.shiftKey.isPressed, kb.shiftKey.wasPressedThisFrame);
            }
            if (pad != null)
            {
                if (pad != _readPad) (_readPad, _readButtons) = (pad, PadButtons(pad));
                var bs = _readButtons;
                for (int i = 0; i < bs.Length; i++)
                    if (bs[i] != null) d.SetPad(i, bs[i].isPressed, bs[i].wasPressedThisFrame);
                var st = pad.leftStick.ReadValue();
                d.StickX = st.x;
                d.StickY = st.y;
                d.DpadMoved = pad.dpad.ReadValue() != UnityEngine.Vector2.zero;
            }
            return d;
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
