namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// One cross-section of track as <see cref="TrackLayer"/> lays it: centre on the snow and the slope normal in pack
    /// metres (x east, y north, z up), the rest as the view stores it. The view converts through WorldFrame.
    /// </summary>
    public struct TrackSection
    {
        public double X, Y, Z;
        /// <summary>
        /// unit vector across the travel, to the right, pack axes: level on the hill, where the section drapes over the snow's
        /// heights, and along the snow in a pipe
        /// </summary>
        public float AcrossX, AcrossY, AcrossZ;
        /// <summary>on a pipe's snow: the section lies square to its normal, since a wall has no one height per spot</summary>
        public bool InPipe;
        /// <summary>m</summary>
        public float HalfWidth, Depth;
        /// <summary>-1..1, + the right-hand edge engaged</summary>
        public float Tilt;
        /// <summary>pushed snow: ridge height (m) and side -1..1 (+ the right lip)</summary>
        public float Ridge, RidgeSide;
        /// <summary>0..1: floor polish, how full the dent starts (a rock edge), how soft the snow, how far the lips spread</summary>
        public float Polish, Fill, Soft, Berm;
        /// <summary>0..1: the ground's groomed and canopy shares (<see cref="ITrackGround.Cover"/>)</summary>
        public float Groomed, Canopy;
        public double NormalX, NormalY, NormalZ;
    }

    /// <summary>a lane that takes sections: the board's, a ski's or a boot's</summary>
    public interface ITrackLane
    {
        void Add(in TrackSection section);
        /// <summary>the next section starts a new stroke</summary>
        void Gap();
    }

    /// <summary>a lane several writers share (the other riders'): each section joins the writer's own last one</summary>
    public interface ISharedTrackLane
    {
        /// <summary>
        /// lay a section after <paramref name="after"/> (what this returned for the writer's last section, or -1 to start
        /// a stroke); returns this section's count for the writer's next call
        /// </summary>
        long Add(in TrackSection section, long after);
    }
}
