using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A butter: a pressed board turned by a trigger, flat on the snow, about the end the weight is on. He goes on the way he was
    /// going; let go past half way it comes on round, before it comes back. Unity-only (no TS twin).
    /// </summary>
    public static class Butter
    {
        /// <summary>the most turns a second, and the speed that halves it (m/s)</summary>
        const double Turns = 1.15, Slow = 15;
        /// <summary>how fast the turn builds (s), and how it closes on the end once let go (1/s)</summary>
        const double Build = 0.2, Close = 12;
        /// <summary>how quickly his weight goes onto an end (1/s): it starts to move, then the other end lifts, half way by 0.3 s</summary>
        const double Ease = 5.6;
        /// <summary>from the middle of the board to the pressed end, less the tip off the snow (m)</summary>
        const double Reach = 0.5;
        /// <summary>the friction of a flat base slid sideways (a skid's is up to 0.3, a glide's 0.04)</summary>
        const double Mu = 0.2;
        /// <summary>a board hung across catches after `HangFor` s at `HangFull` m/s, later the slower down to `HangFrom`</summary>
        const double HangFrom = 10, HangFull = 20, HangFor = 0.6;
        /// <summary>near enough to the end to lie flat (rad)</summary>
        const double Home = 0.02;

        /// <summary>his weight goes on by <see cref="Ease"/>: on the snow, with the triggers swinging the board, and not loading a jump</summary>
        internal static bool Eases(Rider r) => Swing.On(r) && r.OnGround && !r.Grinding && !r.Loading && r.JumpCharge == 0 && !r.OneFooted;

        /// <summary>the lean a step on: it comes on as a weight shifted does, and goes as quickly as it always has</summary>
        internal static double Weigh(Rider r, double dt)
        {
            double to = r.LeanTarget - r.Lean;
            if (!Eases(r) || to * r.LeanTarget <= 0)
            {
                r.Triggers.Shift = 0;
                return r.Lean + to * Math.Min(1, dt / LeanIn);
            }
            r.Triggers.Shift += (Ease * Ease * to - 2 * Ease * r.Triggers.Shift) * dt;
            return r.Lean + r.Triggers.Shift * dt;
        }

        /// <summary>the lean `lead` s from now, as <see cref="Weigh"/> will have it</summary>
        internal static double Ahead(Rider r, double lead)
        {
            double to = r.LeanTarget - r.Lean, keep = Math.Exp(-Ease * lead);
            return to * r.LeanTarget <= 0 ? r.Lean + to * Math.Min(1, lead / LeanIn)
                : r.LeanTarget - (to + (Ease * to - r.Triggers.Shift) * lead) * keep;
        }

        static bool Pressed(Rider r, Input input) => Math.Abs(r.Lean) > 0.5 && !r.Loading && !input.JumpHeld && r.PressLock == 0;

        /// <summary>one step on the snow in the brake's place: true while the board turns on a pressed end</summary>
        internal static bool Step(Rider r, RideStep c, double dt, Input input)
        {
            var s = r.Triggers;
            if (!s.Buttering && s.Side == 0) return false;
            if (s.Flat && !r.InPipe) return SnowSpin.Step(r, c, dt, input);
            bool pressed = Pressed(r, input) && !r.InPipe;
            if (!s.Buttering)
            {
                if (!pressed) return false;
                Lift(r);
            }
            // the weight back on both feet: across, the trigger still down makes it a stop; past across, it goes on round
            bool across = Math.Abs(s.Turned) <= Math.PI / 2;
            if (r.InPipe || !pressed && s.Side != 0 && across) { Lay(r); return false; }
            if (!pressed && s.Side != 0)
            {
                if (s.Side > 0) s.Right.Live = false; else s.Left.Live = false;
                s.Side = 0;
            }
            Spin(r, c, dt);
            Slide(r, c, dt);
            double end = Math.Round(s.Turned / Math.PI) * Math.PI;
            if (s.Side == 0 && Math.Abs(end - s.Turned) < Home) Finish(r, end);
            return true;
        }

        /// <summary>the board off its edges to turn under him, from the angle it is at</summary>
        internal static void Lift(Rider r)
        {
            var s = r.Triggers;
            s.Square();
            s.Buttering = true;
            s.Turned = RiderMath.Wrap(r.BoardYaw - r.Heading);
            r.BrakeAmt = r.BrakeSide = r.BrakeMod = r.BrakeAcc = r.BrakePsi = 0;
        }

        /// <summary>how fast the board comes round, 0 to 1 at the most it ever does</summary>
        internal static double Quickness(Rider r) => r.Triggers.Buttering && !r.Triggers.Flat
            ? Math.Min(1, Math.Abs(r.Triggers.TurnRate) / (Turns * 2 * Math.PI)) : 0;

        /// <summary>the board turned as fast as the trigger asks, or on to the nearer end, about the end he presses</summary>
        static void Spin(Rider r, RideStep c, double dt)
        {
            var s = r.Triggers;
            double most = Turns * 2 * Math.PI / (1 + c.Spd / Slow), left = Math.Round(s.Turned / Math.PI) * Math.PI - s.Turned;
            double want = s.Side != 0 ? s.Side * most * s.Want : Math.Max(-most, Math.Min(most, left * Close));
            s.TurnRate += (want - s.TurnRate) * Math.Min(1, dt / Build);
            double from = r.Heading + s.Turned, to = from + s.TurnRate * dt, near = Reach * r.Lean;
            r.X += near * (Math.Sin(from) - Math.Sin(to)); r.Y += near * (Math.Cos(from) - Math.Cos(to));
            s.Turned += s.TurnRate * dt;
        }

        /// <summary>the flat base slides on the way he is going, the more across the more it drags and the longer it hangs</summary>
        static void Slide(Rider r, RideStep c, double dt)
        {
            var s = r.Triggers;
            double across = Set(r, c);
            c.Plough = Mu * G * across;
            double hang = Math.Min(1, Math.Max(0, (c.Spd - HangFrom) / (HangFull - HangFrom)))
                * Math.Min(1, Math.Max(0, (across - 0.5) / 0.3));
            s.Hang = hang > 0 ? s.Hang + hang * dt / HangFor : 0;
        }

        /// <summary>the board set down as far round as it is turned; returns how far across it is (0..1)</summary>
        internal static double Set(Rider r, RideStep c)
        {
            double turned = r.Triggers.Turned, across = Math.Abs(Math.Sin(turned));
            if (c.Spd > 0.5) r.TravelYaw = Math.Atan2(r.Vx, r.Vy);
            r.BoardYaw = r.Heading + turned;
            r.Slip = turned;
            c.Swing = across;
            return across;
        }

        /// <summary>round to `end`: he rides on, switch after an odd half turn, and the board lies flat until the press is let go</summary>
        static void Finish(Rider r, double end)
        {
            var s = r.Triggers;
            int halves = (int)Math.Round(Math.Abs(end) / Math.PI);
            string name = (r.Lean > 0 ? "Nose" : "Tail") + " butter " + 180 * halves;
            bool was = r.Switch;
            Round(r, halves);
            s.Square();
            r.BoardYaw = r.Heading; r.Slip = 0;
            if (halves == 0) return;
            if (r.Pressing) Press.EndPress(r, null); // named with the butter, so not reported on its own
            r.PressLock = r.PressButtonWas;
            r.LeanTarget = 0;
            r.RaiseTrickLanded(Tricks.SwitchName(name, was));
        }

        /// <summary>his other end is the front after an odd half turn: he goes that way already, so only his stance changes</summary>
        static void Round(Rider r, int halves)
        {
            if (halves % 2 == 0) return;
            r.Heading -= Math.PI;
            r.TurnRound();
        }

        /// <summary>out of the butter with the board where it is, as a swing across from the nearer end</summary>
        internal static void Lay(Rider r, bool sketchy = false)
        {
            var s = r.Triggers;
            if (s.Flat) SnowSpin.Name(r, sketchy);
            double end = Math.Round(s.Turned / Math.PI), off = s.Turned - end * Math.PI;
            Round(r, (int)Math.Abs(end));
            s.Square();
            s.Swung = true;
            r.BrakeSide = Geom2D.Sign(off);
            r.BrakeGamma = StopGamma;
            r.BrakeMod = 0;
            Swing.Set(r, Math.Abs(off) / StopGamma);
            Brake.PoseBoard(r);
        }

        /// <summary>
        /// onto a jib mid-butter: it ends there, and the board meets the jib as far round as it is. True when that is across enough to
        /// slide: he turned it there himself, so it stays with no trigger held. Less eases back in line.
        /// </summary>
        internal static bool Onto(Rider r)
        {
            if (!r.Triggers.Buttering) return false;
            bool slides = Math.Abs(Math.Sin(r.Triggers.Turned)) >= Math.Sin(Math.PI / 4);
            Lay(r);
            return slides;
        }

        /// <summary>off the snow mid-butter: what it has turned is the start of a spin</summary>
        internal static void Off(Rider r)
        {
            var s = r.Triggers;
            if (!s.Buttering) return;
            // a turn made flat on the snow has its own name: only what is past its last half is the air's
            if (s.Flat) { SnowSpin.Name(r, false); SnowSpin.Unbrake(r); }
            r.Heading += s.Turned; r.Spin += s.Flat ? s.Turned - Math.Round(s.Turned / Math.PI) * Math.PI : s.Turned;
            r.BoardYaw = r.Heading;
            s.Square();
        }
    }
}
