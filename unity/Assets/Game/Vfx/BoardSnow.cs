using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: what the spray reads of the rider each frame (TS Spray.update reads these off the Rider and the rig). The ride
    /// driver fills it with <see cref="FromRider"/>; a still or a test can fill it by hand. Directions and positions are
    /// Unity world; the rest are the sim's own numbers.
    /// </summary>
    public partial struct BoardSnow
    {
        /// <summary>false only advances the clock: on foot, crashed, on a chair (TS RiderView's `emitting`)</summary>
        public bool Emitting;
        /// <summary>the untouched snow surface under the board (TS RiderView.surf): the board, or the ground under it in the air</summary>
        public Float3 Surface;
        /// <summary>the rig's forward and right on the snow (unit); <see cref="Flip"/> -1 when the rig is drawn turned round (FEAT-139)</summary>
        public Float3 Forward, Right;
        public float Flip;
        /// <summary>the rider's velocity (m/s; only its horizontal part is read) and speed</summary>
        public Float3 Velocity;
        public double Speed;
        /// <summary>the edge angle to the snow (rad, + the heading's right-hand edge)</summary>
        public double Edge;
        public bool OnGround;
        /// <summary>0..1, set on touchdown and eased away (Rider.LandingShock); the burst reads it on the frame the board lands</summary>
        public double LandingShock;
        /// <summary>the skid share, the hockey stop's scrape, the hard carve and the press lean (-1 nose up .. +1 tail up)</summary>
        public double Skid, Scrape, HardCarve, Lean;
        /// <summary>the snow under the board (SnowState weights) and its loose depth (m)</summary>
        public double Powder, Slush, Chop, Ice, Depth;
        /// <summary>bare rock and scree under the board (SurfaceInfo): no snow comes off rock</summary>
        public double Rock, Scree;
    }
}
