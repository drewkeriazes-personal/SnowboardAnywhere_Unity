using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// L2 and R2 in the air. Part way down they bring the board across under him as on a rail, and back once let go. Held to the
    /// end, wound up on the ramp, or with the stick pushed over, they turn him round with the stick's own spin
    /// (<see cref="Jumps.Turn"/>), and let go he comes out along his travel. Unity-only (no TS twin).
    /// </summary>
    static class AirSwing
    {
        /// <summary>a squeeze this long (s) before the jump is charged, or before the lip, was meant for the air</summary>
        const double BeforeCharge = 0.15, BeforeLip = Swing.Wait;
        /// <summary>
        /// as deep as brings the board across, held till it is there, he goes on round; wound up this far (of a full
        /// wind-up) he does from the start
        /// </summary>
        const double Round = Swing.Full, Wound = 0.15;
        /// <summary>nothing holds the board in the air, so it comes round quicker than on the snow (s, <see cref="BoardPace"/>)</summary>
        const double Thrown = 0.22;
        /// <summary>his shoulders start it: the board is up to speed this long after the finger (s)</summary>
        const double Start = 0.1;
        /// <summary>
        /// what a trigger against the stick takes off its spin, and how far over the stick is when the spin is all its; less is a
        /// drifting thumb, which does not make a part pull a spin
        /// </summary>
        const double Against = 0.4, Leans = 0.4;
        /// <summary>how fast the board's swing dies into the spin (s)</summary>
        const double Settle = 0.12;
        /// <summary>
        /// let go this far past an end (rad) he comes back to it, further he goes on to the next; how firmly (1/s), and the least
        /// top speed he does it at (rad/s)
        /// </summary>
        const double Back = 45 * D2R, Firm = 9, Close = 4.5;

        /// <summary>
        /// Whose each trigger is. As he charges a jump a squeeze winds him up and leaves the board on its line; in the air it is
        /// his. One he was already checking his speed with is neither, and off a rail's way on they are the rail's.
        /// </summary>
        internal static void Squeezed(Rider r, Input raw, bool both, double dt)
        {
            var s = r.Triggers;
            // the step the jump is let go is still the charge's: it pops in it
            bool charges = r.OnGround && (raw.JumpHeld || raw.JumpReleased && s.Charging > 0) && !r.JumpCancelled && !r.InPipe && RailAim.Winds(r);
            s.Charging = charges ? s.Charging + dt : r.OnGround ? 0 : s.Charging;
            if (!r.OnGround) s.Aloft = r.AirTime;
            double since = charges ? s.Charging + BeforeCharge : r.OnGround ? -1 : r.AirTime + BeforeLip;
            bool his = !r.Grinding && !Railed(r);
            s.SpinsLeft = Is(s.SpinsLeft, s.Left, s.FirmLeft);
            s.SpinsRight = Is(s.SpinsRight, s.Right, s.FirmRight);
            s.Spin = both || !his || !(charges || !r.OnGround) ? 0
                : (s.SpinsRight ? Swing.Across(s.Right.Depth) : 0) - (s.SpinsLeft ? Swing.Across(s.Left.Depth) : 0);
            if (r.OnGround) { s.Closing = false; s.Whirl = 0; s.Spinning &= s.SpinsLeft || s.SpinsRight; }

            // still held as he lands: one that spun him waits until it is let up, one that swung the board goes on swinging it
            bool Is(bool was, Squeeze q, double firm) =>
                q.Depth > 0 && !r.JumpCancelled && (was && (!r.OnGround || charges || s.Spinning && firm > 0)
                    || his && (firm > 0 ? firm : q.Time) <= since);
        }

        /// <summary>the triggers are a rail's: he is coming down on one, or left the last with the board turned</summary>
        internal static bool Railed(Rider r) => r.Rail.Asked || r.Rail.Bound(r) || r.Rail.Crooked;

        /// <summary>
        /// The turn he winds up for: the stick's and the triggers' together, no more than either alone. Against each other the stick
        /// wins, and the trigger takes `Against` of it: never nothing. It takes over as it is pushed past `Leans`, so a drifting
        /// thumb does not stop a spin.
        /// </summary>
        internal static double Winds(Rider r, double steer)
        {
            double spin = r.Triggers.Spin, both = Math.Max(-1, Math.Min(1, steer + spin));
            if (steer * spin >= 0) return both;
            double wins = Geom2D.SmoothStep(Math.Abs(steer), Leans / 2, Leans);
            return both + (steer * (1 - Against * Math.Abs(spin)) - both) * wins;
        }

        /// <summary>he popped it: the triggers answer from the lip, wherever he left the snow</summary>
        internal static double Late(Rider r, double late) => r.Triggers.Spin != 0 && r.Triggers.Charging > 0 ? 1 : late;

        /// <summary>
        /// One step: the board moved across or back under him (`turns`), and how hard he turns himself round (-1..1, the stick's
        /// where the triggers do nothing)
        /// </summary>
        internal static double Step(Rider r, double dt, double steer, double late, out bool turns)
        {
            var s = r.Triggers;
            turns = false;
            if (s.Spin == 0 || Railed(r))
            {
                s.Closing = (s.Closing || s.Spinning) && steer == 0 && !Railed(r) && r.Pipe.Air == null;
                s.Spinning = false;
                return steer;
            }
            if (!s.Spinning && (Math.Abs(steer) >= Leans || r.SpinCharge * s.Spin > 0 && Math.Abs(r.SpinCharge) > Wound)) Whole(r);
            if (s.Spinning) return Winds(r, steer);
            if (late <= 0 || !RailAim.Helps(r)) return 0;
            turns = true;
            double side = Math.Sign(s.Spin), was = r.BrakeAmt;
            if (r.BrakeAmt == 0) r.BrakeSide = side;
            r.BrakeGamma = StopGamma; r.BrakeMod = 0; s.Load = 0;
            double held = side > 0 ? s.Right.Time : s.Left.Time;
            RailAim.Toward(r, dt * Math.Min(1, held / Start), r.BrakeSide == side ? Math.Abs(s.Spin) : 0, Thrown);
            if (r.BrakeAmt == 1 && Math.Max(s.Left.Depth, s.Right.Depth) >= Round)
            {
                s.Whirl = side * StopGamma * (1 - Geom2D.SmoothStep(was, 0, 1)) / dt;
                Whole(r);
            }
            return 0;
        }

        /// <summary>the board as it stands is him: he goes on from there</summary>
        static void Whole(Rider r)
        {
            double off = RiderMath.Wrap(r.BoardYaw - r.Heading);
            r.Heading += off; r.Spin += off; r.TravelYaw += off;
            r.BrakeAmt = r.BrakeSide = 0;
            r.Triggers.Spinning = true; r.Triggers.Closing = false;
        }

        /// <summary>what comes on top of the spin's `rate` (rad/s): the end of the board's swing, or him coming out of it</summary>
        internal static double Extra(Rider r, double dt, double rate)
        {
            var s = r.Triggers;
            s.Whirl *= Math.Exp(-dt / Settle);
            if (!s.Closing || Geom2D.Length(r.Vx, r.Vy) < 1) return s.Spinning ? s.Whirl : 0;
            double off = RiderMath.Wrap(r.Heading - Math.Atan2(r.Vx, r.Vy)), way = r.Spin < 0 ? -1 : 1;
            double past = ((off * way) % Math.PI + Math.PI) % Math.PI, left = past <= Back ? -past : Math.PI - past;
            return way * Math.Max(-Close, Math.Min(Close, left * Firm)) - rate;
        }
    }
}
