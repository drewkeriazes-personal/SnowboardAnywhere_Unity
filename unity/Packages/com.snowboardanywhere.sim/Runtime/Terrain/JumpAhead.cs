using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>how the speed a rider will have at a lip sits against what lands: none ahead, short of it, in it, past it</summary>
    public enum LipSpeed { None, Short, Good, Long }

    /// <summary>
    /// The park jump a rider is riding at, and the speed he will have at its lip if he glides on from here, for the HUD to show
    /// before he can do nothing about it. Read each frame; it allocates nothing.
    /// </summary>
    public sealed class JumpAhead
    {
        /// <summary>how far above the lip a jump is looked for (m): a Large's drop-in and the way up to its lip</summary>
        const double Reach = 85;
        /// <summary>how far off the line he may be (m), at the lip and more for each metre above it</summary>
        const double Aside = 6, AsidePer = 0.25;
        /// <summary>how far off the line he may head (rad): wider than a setup carve swings</summary>
        const double Turned = Math.PI / 3;
        /// <summary>a metre off the line counts as this many down it, so of two lines side by side his own is the one ahead</summary>
        const double AsideWeight = 3;
        /// <summary>a hop over a bump keeps the jump (s)</summary>
        const double Hop = 0.4;
        /// <summary>below this speed (m/s) the board says where he is going, not his travel</summary>
        const double Slow = 2;
        /// <summary>how far past an end the speed goes before the word changes (m/s), so it does not flicker on the edge</summary>
        const double Hold = 0.3;

        readonly PumpGlide _pump = new PumpGlide();

        /// <summary>the jump ahead, or null</summary>
        public JumpShape Jump { get; private set; }
        /// <summary>the speed (m/s) at its lip if he glides on; 0 when he would stop short of it</summary>
        public double AtLip { get; private set; }
        public LipSpeed Verdict { get; private set; }

        public void Clear()
        {
            Jump = null;
            AtLip = 0;
            Verdict = LipSpeed.None;
        }

        /// <summary>the jump ahead of `r` among `jumps` now, on the ground he rides</summary>
        public void Look(Rider r, IReadOnlyList<JumpShape> jumps, IGround ground)
        {
            if (r.IsOnFoot || r.Unstrapped || r.Grinding || r.Crashed > 0) { Clear(); return; }
            if (!r.OnGround)
            {
                if (Jump == null || r.AirTime > Hop || !(Off(r, Jump, out _) < double.PositiveInfinity)) Clear();
                return;
            }
            JumpShape next = null;
            double least = double.PositiveInfinity, at = 0;
            for (int i = 0; i < jumps.Count; i++)
            {
                double off = Off(r, jumps[i], out double s);
                if (!(off < least)) continue;
                least = off; next = jumps[i]; at = s;
            }
            if (next == null) { Clear(); return; }
            double v2 = r.Vx * r.Vx + r.Vy * r.Vy;
            if (at >= 0) v2 += r.Vz * r.Vz;
            _pump.Start(at, 0, r.JumpMode == JumpMode.Arcade ? PumpTune.Off : r.PumpTune, legs: r.Legs);
            Judge(next, next.GlideFrom(at, v2, ground, r.Snow.drag0 + r.Snow.drag1 * r.Speed, _pump));
        }

        /// <summary>`next` is ahead, and he will have `atLip` (m/s) at its lip</summary>
        public void Judge(JumpShape next, double atLip)
        {
            if (next != Jump) Verdict = LipSpeed.None;
            Jump = next;
            AtLip = atLip;
            double keepLow = Verdict == LipSpeed.Short ? Hold : 0, keepHigh = Verdict == LipSpeed.Long ? Hold : 0;
            Verdict = AtLip < next.LeastSpeed + keepLow ? LipSpeed.Short
                : AtLip > next.MostSpeed - keepHigh ? LipSpeed.Long : LipSpeed.Good;
        }

        /// <summary>how far off `j`'s lip he is, and infinity when he is not riding at it; `s`: where he is along its line</summary>
        static double Off(Rider r, JumpShape j, out double s)
        {
            j.Local(r.X, r.Y, out s, out double t);
            double left = j.LipS - s;
            if (!(left > 0 && left < Reach && Math.Abs(t) < Aside + AsidePer * left)) return double.PositiveInfinity;
            double going = r.Speed > Slow ? Math.Atan2(r.Vx, r.Vy) : r.Heading;
            double turned = Math.Abs(Math.IEEERemainder(going - j.Heading, 2 * Math.PI));
            return turned < Turned ? left + AsideWeight * Math.Abs(t) : double.PositiveInfinity;
        }
    }
}
