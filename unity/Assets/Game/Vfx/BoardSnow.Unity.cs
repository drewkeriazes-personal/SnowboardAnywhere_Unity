using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>the Unity half of <see cref="BoardSnow"/>: filled from the rider with Unity's vector math</summary>
    public partial struct BoardSnow
    {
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
                Surface = surface.ToFloat3(), Forward = f.ToFloat3(), Right = Vector3.Cross(n, f).normalized.ToFloat3(), Flip = fl,
                Velocity = WorldFrame.Dir(r.Vx, r.Vy, r.Vz).ToFloat3(), Speed = r.Speed, Edge = r.Edge,
                OnGround = r.OnGround && !r.Grinding, // a rail or box throws no snow
                LandingShock = r.LandingShock,
                Skid = r.Skid, Scrape = r.Scrape, HardCarve = r.HardCarve, Lean = r.Lean,
                Powder = r.Snow.powder, Slush = r.Snow.slush, Chop = r.Snow.chop, Ice = r.Snow.ice, Depth = r.Snow.depth,
                Rock = r.Surface.Rock, Scree = r.Surface.Scree,
            };
        }
    }
}
