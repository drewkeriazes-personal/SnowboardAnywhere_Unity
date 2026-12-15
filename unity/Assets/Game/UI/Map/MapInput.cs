namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// One frame of the devices as the map reads them, filled once a frame by <see cref="MapScreen"/>: the keys, the pad's
    /// buttons and its left stick (<see cref="DeviceSnapshot"/>), plus the right stick, the triggers and what marks the
    /// pad or the mouse as the input in use. <see cref="MapControls"/> turns it into the map's moves. A missing device
    /// reads as nothing.
    /// </summary>
    public struct MapInput
    {
        public DeviceSnapshot Devices;
        /// <summary>the right stick, y up</summary>
        public float RightStickX, RightStickY;
        /// <summary>L2 and R2, 0 to 1</summary>
        public float LeftTrigger, RightTrigger;
        /// <summary>the pad sent input this frame</summary>
        public bool PadUpdated;
        /// <summary>any of the pad's controls went down this frame, the stick directions and triggers included</summary>
        public bool PadAnyPressed;
        public bool MouseMoved;
        /// <summary>the map key went down this frame (the rebindable map action, or M, D-pad right or a touchpad click)</summary>
        public bool MapKeyPressed;
    }
}
