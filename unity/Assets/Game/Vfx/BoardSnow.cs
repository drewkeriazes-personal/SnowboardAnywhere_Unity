using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: what the spray reads of the rider each frame (TS Spray.update reads these off the Rider and the rig). The ride
    /// driver fills it with <see cref="FromRider"/>; a still or a test can fill it by hand. Directions and positions are
    /// Unity world; the rest are the sim's own numbers.
    /// </summary>
    public struct BoardSnow
    {
        /// <summary>false only advances the clock: on foot, crashed, on a chair (TS RiderView's `emitting`)</summary>
        public bool Emitting;
        /// <summary>the untouched snow surface under the board (TS RiderView.surf): the board, or the ground under it in the air</summary>
        public Vector3 Surface;
        /// <summary>the rig's forward and right on the snow (unit); <see cref="Flip"/> -1 when the rig is drawn turned round (FEAT-139)</summary>
        public Vector3 Forward, Right;
        public float Flip;
        /// <summary>the rider's velocity (m/s; only its horizontal part is read) and speed</summary>
        public Vector3 Velocity;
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

        /// <summary>
        /// The sim's state as the spray reads it. <paramref name="surface"/> is the drawn snow surface under the board
        /// (the driver's pose position on the ground, the ground height in the air). <paramref name="seated"/> is true on
        /// a chair or gondola. The rig's forward is the board's yaw on the ground normal, as TS RiderView builds it
        /// (without its visual yaw lag).
        /// </summary>
        public static BoardSnow FromRider(Rider r, Vector3 surface, bool seated = false)
        {
            float fl = (float)r.ToeSign;
            double yaw = r.BoardYaw + (fl < 0 ? Math.PI : 0);
            var n = WorldFrame.Dir(r.Normal).normalized;
            if (!r.OnGround) n = Vector3.Lerp(n, Vector3.up, 0.7f).normalized;
            var f = new Vector3((float)Math.Sin(yaw), 0, (float)Math.Cos(yaw));
            f = (f - Vector3.Dot(f, n) * n).normalized;
            return new BoardSnow
            {
                Emitting = !seated && !r.IsOnFoot && r.Crashed <= 0,
                Surface = surface, Forward = f, Right = Vector3.Cross(n, f).normalized, Flip = fl,
                Velocity = WorldFrame.Dir(r.Vx, r.Vy, r.Vz), Speed = r.Speed, Edge = r.Edge,
                OnGround = r.OnGround, LandingShock = r.LandingShock,
                Skid = r.Skid, Scrape = r.Scrape, HardCarve = r.HardCarve, Lean = r.Lean,
                Powder = r.Snow.powder, Slush = r.Snow.slush, Chop = r.Snow.chop, Ice = r.Snow.ice, Depth = r.Snow.depth,
                Rock = r.Surface.Rock, Scree = r.Surface.Scree,
            };
        }
    }
}
