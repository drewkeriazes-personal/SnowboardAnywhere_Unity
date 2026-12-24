namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// the raw keyboard keys the menus, the replay viewer and the map read (fixed keys, never the rebindable ride map)
    /// </summary>
    public enum DeviceKey
    {
        Up, Down, Left, Right, Shift, Tab, Enter, NumpadEnter, Space, Escape,
        Q, E, R, B, V, C, H, P, Minus, Equals, Comma, Period,
        W, A, S, D, Home, Digit0, Numpad0, NumpadPlus, NumpadMinus, I, O, L, Delete,
    }

    /// <summary>
    /// One frame of the keyboard and the current pad, read once from the devices (Bindings.ReadDevices): each
    /// <see cref="DeviceKey"/> and each pad button by its standard-mapping index (Settings.PAD), held now or pressed
    /// this frame. A missing device reads as nothing held.
    /// </summary>
    public struct DeviceSnapshot
    {
        public bool HasKeyboard, HasPad;
        /// <summary>any keyboard key went down this frame</summary>
        public bool AnyKeyPressed;
        /// <summary>the D-pad's vector is off zero (Unity's Vector2 equality, so read on the Unity side)</summary>
        public bool DpadMoved;
        /// <summary>the left stick, y up</summary>
        public float StickX, StickY;
        // 64 bits: a 32-bit shift takes its count mod 32, so a 33rd key would alias the first
        ulong _keysHeld, _keysPressed, _padHeld, _padPressed;

        public readonly bool KeyHeld(DeviceKey k) => (_keysHeld & Bit((int)k)) != 0;
        public readonly bool KeyPressed(DeviceKey k) => (_keysPressed & Bit((int)k)) != 0;
        public readonly bool PadHeld(int button) => (_padHeld & Bit(button)) != 0;
        public readonly bool PadPressed(int button) => (_padPressed & Bit(button)) != 0;

        public void SetKey(DeviceKey k, bool held, bool pressed)
        {
            if (held) _keysHeld |= Bit((int)k);
            if (pressed) _keysPressed |= Bit((int)k);
        }

        public void SetPad(int button, bool held, bool pressed)
        {
            if (held) _padHeld |= Bit(button);
            if (pressed) _padPressed |= Bit(button);
        }

        static ulong Bit(int i) => 1ul << i;
    }
}
