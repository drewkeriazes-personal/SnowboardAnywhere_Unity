using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The board turned on a rail or box by the triggers, in Realistic: round to a trigger's side for as long as it is held, as
    /// fast as it is deep, with no stop, and left where it is once let go. Its pose is a swing off the end nearer his travel
    /// (`BrakeAmt`, `BrakeSide`), and past 90 degrees his other end is the front, so all that reads the pose works all the way
    /// round. Off the end he keeps the angle and has to land it. Unity-only (no TS twin).
    /// </summary>
    public static class RailTurn
    {
        /// <summary>how long the board takes to its full pace, and to stop once let go (s)</summary>
        const double BuildIn = 0.05, StopIn = 0.05;
        /// <summary>the squeeze that turns it at full pace, and how much finer a light one is</summary>
        const double FullAt = 0.85, Fine = 1.5;
        /// <summary>a key has no depth: it turns as this much of a squeeze does, 0.7 of the pace</summary>
        internal const double KeyDepth = 0.67;
        /// <summary>stopped with this share of the way across, the board stands square on the jib</summary>
        const double Square = 0.9;
        /// <summary>the board turning under this share of its pace is held where it is, for the slide's name</summary>
        const double Held = 0.25;
        const double Rounding = 1e-9;

        static double Most(Rider r) => r.GrindTune.Turn * 2 * Math.PI;

        /// <summary>how fast it turns now against the most it does, 0 to 1</summary>
        internal static double Quickness(Rider r) => r.Rail.Rate == 0 ? 0 : Math.Min(1, Math.Abs(r.Rail.Rate) / Most(r));

        /// <summary>how far the board is off his travel to the end nearer it (rad, + right)</summary>
        static double Off(Rider r) => r.BrakeAmt == 0 ? 0 : r.BrakeSide * Geom2D.SmoothStep(r.BrakeAmt, 0, 1) * Brake.StopAngle(r);

        /// <summary>how far it has turned since he came on along his travel (rad, + right)</summary>
        public static double Turned(Rider r) => r.Rail.Halves * Math.PI + RiderMath.Wrap(r.BoardYaw - r.TravelYaw);

        /// <summary>he has stopped the board square across the jib: the knees give</summary>
        public static bool Squared(Rider r) => r.Rail.Asked && r.Rail.Rate == 0 && Grind.Scrape(r) >= Square;

        /// <summary>one step of how fast the triggers turn the board (rad/s)</summary>
        internal static double Rate(Rider r, double dt)
        {
            double side = RailAim.Asked(r.Rail, out double depth);
            return r.Rail.Rate = Pace(r, r.Rail.Rate, side, depth, dt);
        }

        /// <summary>`rate` (rad/s) one step on, for a trigger squeezed `depth` deep to `side`; on the snow too (<see cref="SnowSpin"/>)</summary>
        internal static double Pace(Rider r, double rate, double side, double depth, double dt,
            double build = BuildIn, double stop = StopIn)
        {
            double most = Most(r), want = side * most * Math.Pow(Math.Min(1, depth / FullAt), Fine);
            bool builds = want * rate >= 0 && Math.Abs(want) > Math.Abs(rate);
            double step = most * dt / (builds ? build : stop);
            return rate + Math.Max(-step, Math.Min(step, want - rate));
        }

        /// <summary>one step in the hop onto a jib: the triggers are already the jib's. False when they ask nothing of the board.</summary>
        internal static bool InTheHop(Rider r, double dt)
        {
            var g = r.Rail;
            if (g.Crooked) return false;
            bool asks = RailAim.Asked(g, out _) != 0;
            if (!g.Bound(r) || !g.Asked && !asks)
            {
                g.Asked &= asks;
                g.Rate = 0;
                return false;
            }
            if (!g.Asked) { g.Asked = true; g.Halves = 0; }
            Twist(r, Rate(r, dt) * dt);
            return true;
        }

        /// <summary>one step on the jib</summary>
        internal static void Step(Rider r, double dt, Input input)
        {
            var g = r.Rail;
            if (!RailAim.Helps(r)) return;
            RailAim.Squeezed(r, dt, input);
            if (RailAim.Asked(g, out _) != 0) { g.Asked = true; g.Homing = false; }
            if (g.Homing)
            {
                RailAim.Toward(r, dt, 0);
                if (r.BrakeAmt == 0) { r.BrakeSide = 0; g.Homing = false; }
            }
            else Twist(r, Rate(r, dt) * dt);
            bool slide = r.BrakeAmt >= 0.5;
            // the way round is part of the slide it ends in, or a short jib would be over before it had a name
            if (slide) g.AcrossT += g.TurningT;
            g.TurningT = !slide && g.Rate != 0 ? g.TurningT + dt : 0;
            if (slide && Quickness(r) < Held) g.HeldT += dt;
            // the press keys go back to the end in front once he has let the press go
            if (!slide && r.LeanTarget == 0 && !r.Pressing) g.KeySide = 1;
            if (slide == (g.Style == GrindStyle.Boardslide)) return;
            g.Style = slide ? GrindStyle.Boardslide : GrindStyle.FiftyFifty;
            g.CameSwitch = r.Switch; g.Front = r.BrakeSide;
        }

        /// <summary>the board turned `by` more (rad), past square onto its other end</summary>
        static void Twist(Rider r, double by)
        {
            if (by == 0) return;
            var g = r.Rail;
            double off = Off(r), to = off + by, was = g.Halves * Math.PI + off;
            if (Passes(was, was + by)) g.Quarters++;
            if (Math.Abs(to) > Math.PI / 2 + Rounding)
            {
                double way = Math.Sign(to);
                // skis are not ridden backwards: they stop across
                if (r.Discipline != Discipline.Board) { to = way * Math.PI / 2; g.Rate = 0; }
                else
                {
                    TurnEnds(r);
                    g.Halves += (int)way;
                    to -= way * Math.PI;
                }
            }
            r.BrakeGamma = StopGamma; r.BrakeMod = 1; // to a full 90 degrees
            r.BrakeSide = Math.Sign(to);
            double share = Math.Min(1, Math.Abs(to) / (Math.PI / 2));
            r.BrakeAmt = share >= 1 ? 1 : RailAim.Swing(share);
        }

        /// <summary>from `a` to `b` (rad) the board comes to a quarter turn or goes over it; one it starts on does not count</summary>
        internal static bool Passes(double a, double b)
        {
            const double Quarter = Math.PI / 2;
            return b > a ? Math.Floor(b / Quarter + Rounding) > Math.Floor(a / Quarter + Rounding)
                : Math.Ceiling(b / Quarter - Rounding) < Math.Ceiling(a / Quarter - Rounding);
        }

        /// <summary>his other end is the front: he goes the way he went, so only his stance changes</summary>
        static void TurnEnds(Rider r)
        {
            // how fast his weight moves is across the jib here, not along the board
            double rate = r.LeanRate;
            r.Heading -= Math.PI;
            r.TurnRound();
            if (r.Grinding) r.LeanRate = rate;
            r.Rail.KeySide = -r.Rail.KeySide;
        }

        /// <summary>the turn he made on it, for its name: whole half turns (degrees), or the odd quarter when he leaves it across</summary>
        internal static int Degrees(Rider r)
        {
            bool across = r.BrakeAmt >= 0.5;
            double halves = Math.Abs(r.Rail.Halves + Off(r) / Math.PI);
            return across ? 180 * (int)Math.Floor(halves) + 90 : 180 * (int)Math.Round(halves);
        }

        /// <summary>off the end or popped: the board as it stands is him, and the triggers go on turning him till he lands</summary>
        internal static void Leave(Rider r)
        {
            var g = r.Rail;
            double off = Off(r);
            g.Asked = false;
            g.Crooked = off != 0 || g.Rate != 0;
            r.Heading += off; r.TravelYaw += off; r.BoardYaw = r.Heading;
            r.BrakeAmt = r.BrakeSide = 0;
        }
    }
}
