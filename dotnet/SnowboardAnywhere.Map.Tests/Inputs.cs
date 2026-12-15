using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>One frame of the map's devices, built as MapScreen's reader fills it.</summary>
    static class Inputs
    {
        /// <summary>keys that went down this frame (and so are held)</summary>
        public static MapInput Keys(params DeviceKey[] pressed)
        {
            var i = new MapInput { Devices = new DeviceSnapshot { HasKeyboard = true, AnyKeyPressed = pressed.Length > 0 } };
            foreach (var k in pressed) i.Devices.SetKey(k, true, true);
            return i;
        }

        /// <summary>keys held from an earlier frame</summary>
        public static MapInput Held(params DeviceKey[] held)
        {
            var i = new MapInput { Devices = new DeviceSnapshot { HasKeyboard = true } };
            foreach (var k in held) i.Devices.SetKey(k, true, false);
            return i;
        }

        /// <summary>pad buttons (Settings.PAD) that went down this frame</summary>
        public static MapInput Pad(params int[] pressed)
        {
            var i = new MapInput
            {
                Devices = new DeviceSnapshot { HasPad = true }, PadUpdated = pressed.Length > 0, PadAnyPressed = pressed.Length > 0,
            };
            foreach (var b in pressed) i.Devices.SetPad(b, true, true);
            return i;
        }

        /// <summary>the pad's sticks and triggers, sent this frame</summary>
        public static MapInput Sticks(float lx = 0, float ly = 0, float rx = 0, float ry = 0, float l2 = 0, float r2 = 0) =>
            new MapInput
            {
                Devices = new DeviceSnapshot { HasPad = true, StickX = lx, StickY = ly },
                RightStickX = rx, RightStickY = ry, LeftTrigger = l2, RightTrigger = r2, PadUpdated = true,
            };
    }
}
