using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// His weight in a press, a butter or a grind, -1 to 1: the stick asks for it, his hips and chest take a moment to get there, and
    /// where they are pulls the balance. The drawn body reads the same number (<see cref="BodyWeight"/>), so what he does is what
    /// tips him. Realistic; Arcade keeps the TS game's eased push.
    /// </summary>
    static class BalanceWeight
    {
        /// <summary>how quick his body is (rad/s), and how little it swings past where he sends it (1 not at all)</summary>
        const double Quick = 19, Steady = 0.8;
        /// <summary>
        /// the pull of a small lean against <see cref="PbCorrect"/>, and what a full one adds to that: further over is more than
        /// further
        /// </summary>
        const double Near = 0.7, Far = 0.7;
        /// <summary>the balance his weight takes along as it moves and gives back as it comes home (share of the balance)</summary>
        const double Carry = 0.18;
        /// <summary>how much more of what tips him it beats, for each time as hard as an easy balance</summary>
        const double Answer = 0.15;
        /// <summary>how much livelier a lean near the middle is for the same: all of it would be too quick for any thumb</summary>
        const double Lively = 0.4;

        /// <summary>one step of his weight from `at` toward `ask`</summary>
        public static double Lean(Rider r, double at, double ask, double dt)
        {
            ask = Math.Max(-1, Math.Min(1, ask));
            if (r.JumpMode != JumpMode.Real) return at + (ask - at) * Math.Min(1, dt / PbShiftT);
            return Toward(at, ref r.LeanRate, ask, dt);
        }

        /// <summary>one step of a body on its way from `at` to `ask`, going at `rate`: along the board, or across it (<see cref="EdgeShift"/>)</summary>
        internal static double Toward(double at, ref double rate, double ask, double dt)
        {
            rate += Push(at, rate, ask) * dt;
            return at + rate * dt;
        }

        /// <summary>
        /// the same body with no more than `most` to push it (1/s^2) the way he is sent. Going outward and sent back, the edge on
        /// that side slows him as well; coming inward there is nothing under him that could
        /// </summary>
        internal static double Toward(double at, ref double rate, double ask, double most, double dt)
        {
            bool stops = rate * (ask - at) < 0 && rate * at > 0;
            if (stops) most += 2 * Steady * Quick * Math.Abs(rate);
            double push = Push(at, rate, ask);
            rate += (ask > at ? Math.Min(push, most) : Math.Max(push, -most)) * dt;
            return at + rate * dt;
        }

        static double Push(double at, double rate, double ask) => Quick * Quick * (ask - at) - 2 * Steady * Quick * rate;

        /// <summary>what his weight at `at` does to the balance, against `tips`, all that tips him by itself: on a hard
        /// balance a lean does more, for good and ill</summary>
        public static double Pull(Rider r, double at, double tips)
        {
            if (r.JumpMode != JumpMode.Real) return at * Math.Max(PbCorrect, PbCorrectOver * tips);
            double hard = Math.Max(0, r.Task.Difficulty - 1), lean = PbCorrect * (Near + Far * Math.Abs(at)) * (1 + Lively * hard);
            return at * Math.Max(lean, (PbCorrectOver + Answer * hard) * tips) + Carry * PressRange * r.LeanRate;
        }
    }
}
