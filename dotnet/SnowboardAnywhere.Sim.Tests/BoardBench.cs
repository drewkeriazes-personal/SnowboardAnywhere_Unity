using System;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>how the hands ask for a turn: the stick, the stick with a squat, or the stick with a trigger dug in</summary>
    public enum Turning { Stick, Squat, Trigger }

    /// <summary>One board put through one thing at a time by a player's hands, for the checks and the table. A null board is the plain one.</summary>
    static class BoardBench
    {
        internal struct Carved
        {
            /// <summary>how hard his path bends (g) and its radius (m), over half a second of the turn, and the speed it was at (m/s)</summary>
            public double Pull, Radius, Speed;
            /// <summary>the most the board pointed inside his path (deg)</summary>
            public double Slip;
            public bool Fell;
        }

        static SwingHands Hands(Feel board, double v, On on, double slope = SwingHands.Slope, bool backward = false)
        {
            var h = new SwingHands(v, SnowTriggers.Dig, on, slope: slope) { Raw = true };
            h.R.Board = board;
            h.R.Switch = backward;
            return h;
        }

        static double Way(Rider r) => Math.Atan2(r.Vx, r.Vy);
        static double SlipOf(Rider r) => Math.Abs(angle(r.Heading - Way(r)));

        /// <summary>a turn to the right held for a second, read from half way</summary>
        internal static Carved Carve(Feel board, double v, On on = On.Groomer, Turning how = Turning.Stick, double stick = 1, bool backward = false)
        {
            var h = Hands(board, v, on, backward: backward);
            var r = h.R; var c = new Carved();
            h.Ride(0.2);
            h.X = stick;
            h.Now.Squat = how == Turning.Squat ? 1 : 0;
            h.R2 = how == Turning.Trigger ? 1 : 0;
            h.Ride(0.5, _ => c.Slip = Math.Max(c.Slip, SlipOf(r)));
            double from = Way(r), x = r.X, y = r.Y, speed = 0;
            int n = 0;
            h.Ride(0.5, _ => { c.Slip = Math.Max(c.Slip, SlipOf(r)); speed += r.Speed; n++; });
            double turned = Math.Abs(wrap(Way(r) - from));
            c.Speed = speed / n;
            c.Radius = c.Speed * 0.5 / Math.Max(1e-6, turned);
            c.Pull = c.Speed * turned / 0.5 / Tuning.G;
            c.Fell = h.Falls.Count > 0;
            return c;
        }

        /// <summary>the least stick, in twentieths, that has the tail out past `slip` degrees on a groomer; over 1 where none does</summary>
        internal static double LetsGoAt(Feel board, double v, double slip = 8)
        {
            for (int k = 8; k <= 20; k++) if (Carve(board, v, stick: k / 20.0).Slip > slip) return k / 20.0;
            return 1.05;
        }

        /// <summary>a full stick held a second, then eased to half: how far he goes (m) and how long (s) till the board is back in line</summary>
        internal static (double Metres, double Seconds, double Slip, bool Fell) SlidesFor(Feel board, double v, On on = On.Groomer, double line = 5)
        {
            var h = Hands(board, v, on);
            double most = 0, metres = 0, t = 0;
            h.X = 1;
            h.Ride(1, _ => most = Math.Max(most, SlipOf(h.R)));
            h.X = 0.5;
            for (; t < 2 && SlipOf(h.R) > line; t += DT) { h.Step(); metres += h.R.Speed * DT; }
            return (metres, t, most, h.Falls.Count > 0);
        }

        /// <summary>straight through deep new snow: his speed after `seconds` (m/s)</summary>
        internal static double Coasts(Feel board, double v, double seconds, double slope)
        {
            var h = Hands(board, v, On.Powder, slope);
            return h.Ride(seconds).R.Speed;
        }

        /// <summary>how far he gets from 6 m/s over flat deep snow before he is down to a walk (m)</summary>
        internal static double RunsOut(Feel board)
        {
            var h = Hands(board, 6, On.Powder, 0);
            for (double t = 0; t < 40 && h.R.Speed > 1.5; t += DT) h.Step();
            return h.R.Y;
        }

        /// <summary>how high a held jump takes him over a flat groomer (m)</summary>
        internal static double Pops(Feel board)
        {
            var h = Hands(board, 8, On.Groomer, 0);
            h.Now.Jump = 1;
            h.Ride(0.6);
            h.Now.Jump = 0;
            double top = 0;
            h.Ride(1, _ => top = Math.Max(top, h.R.Z));
            return top;
        }

        /// <summary>how long a trigger pulled all the way takes to bring the board across (s)</summary>
        internal static double Swings(Feel board, double v)
        {
            var h = Hands(board, v, On.Groomer);
            h.R2 = 1;
            while (h.T < 2 && h.R.BrakeAmt < 0.9) h.Step();
            return h.T;
        }

        /// <summary>how long a squatted carve on ice stays up (s), at most 3</summary>
        internal static double StaysUp(Feel board, double v)
        {
            var h = Hands(board, v, On.Ice);
            h.X = 1; h.Now.Squat = 1;
            while (h.T < 3 && h.Falls.Count == 0) h.Step();
            return h.T;
        }

        /// <summary>a full carve to 90% of the other edge (s)</summary>
        internal static double Across(Feel board, double v, On on = On.Groomer) =>
            EdgeShiftMeasure.Over(v, SnowTriggers.Dig, on, 0.17, board: board).Edge;
    }
}
