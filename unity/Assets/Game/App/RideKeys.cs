namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The riding keys one frame, read by the Unity side before <see cref="RideModes.Frame"/> decides what they do.
    /// Presses are this frame's; Held are down now. The replay viewer's own keys and the lift picker's stay with their
    /// screens.
    /// </summary>
    struct RideKeys
    {
        /// <summary>the frame number, so a key on the frame the pause menu closed is not read again</summary>
        public int FrameCount;
        /// <summary>Options or the PS button</summary>
        public bool Start;
        public bool Escape;
        /// <summary>Circle: closes the replay viewer</summary>
        public bool Back;
        public bool Map, Trial, Boost, Replay, Piste, Board, Lift;
        public bool RestartHeld, RewindHeld;
    }
}
