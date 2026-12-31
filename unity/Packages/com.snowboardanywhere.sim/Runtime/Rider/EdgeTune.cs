using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The feel numbers of a change of edge (<see cref="EdgeShift"/>) and the `-edge` knobs over them. Realistic on a snowboard
    /// only. Unity-only (no TS twin).
    /// </summary>
    public sealed class EdgeTune
    {
        /// <summary>no limit on his weight, and neither the board nor the turn waits for it (<see cref="EdgeShift.NoLimit"/>)</summary>
        public static readonly EdgeTune Off = new EdgeTune(double.PositiveInfinity, double.PositiveInfinity, 1);
        /// <summary>a push of 28 is about 2.9 g for a body 1 m up; a full lay-over at 15 m/s takes 0.38 s</summary>
        public static readonly EdgeTune Real = new EdgeTune(28, 0.3, 0);

        /// <summary>how long (s) <see cref="Real"/> takes over a full swing at speed on groomed snow, to 90% of the new edge</summary>
        public const double RealTime = 0.38;

        static readonly string[] Names = { "push", "ankle", "feet" };
        /// <summary>any less and he would never get across, or have no ankles to divide by</summary>
        const double LeastPush = 1, LeastAnkle = 0.01;

        /// <summary>the most his weight is pushed toward the new edge (of the way from flat to full, 1/s^2); higher is quicker</summary>
        public readonly double Push;
        /// <summary>
        /// a move this near (of the way from flat to full) is his ankles', and they roll the board as far ahead of his weight; with twice
        /// as far to go it waits for him
        /// </summary>
        public readonly double Ankle;

        /// <summary>slow, how much of the board's turn under him is his feet's, at once with the stick (0 to 1); the rest waits for his weight</summary>
        public readonly double Feet;

        EdgeTune(double push, double ankle, double feet)
        {
            Push = Math.Max(LeastPush, push); Ankle = Math.Max(LeastAnkle, ankle); Feet = Math.Min(1, feet);
        }

        /// <summary>the turn comes from where his weight is, not from the edge alone</summary>
        internal bool Waits => !double.IsInfinity(Push);

        /// <summary>
        /// The push that makes a full swing take `seconds`. The time falls with the root of the push down to a `least` that is the
        /// board's own roll: a fit to `EdgeShiftMeasure`, within 0.03 s from 0.26 to 0.8
        /// </summary>
        public static double PushFor(double seconds)
        {
            const double least = 0.123;
            double r = (RealTime - least) / Math.Max(0.01, seconds - least);
            return Real.Push * r * r;
        }

        /// <summary>
        /// Reads `-edge`, left to right: `off`, knobs after which are over Realistic's numbers again, or knobs over Realistic's numbers (<see cref="Knobs.Read"/>). Null or empty is Realistic's; Arcade
        /// never reads it (<see cref="EdgeShift.On"/>)
        /// </summary>
        public static EdgeTune Parse(string text, JumpMode mode)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return Real;
            var words = text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            int off = Array.FindLastIndex(words, w => w.Trim().Equals("off", StringComparison.OrdinalIgnoreCase));
            if (off >= 0 && off == words.Length - 1) return Off;
            text = string.Join(",", words, off + 1, words.Length - off - 1);
            var v = new[] { Real.Push, Real.Ankle, Real.Feet };
            Knobs.Read("edge", text, Names, v);
            return new EdgeTune(v[0], v[1], v[2]);
        }

        public override string ToString() =>
            Waits ? string.Format(CultureInfo.InvariantCulture, "push={0},ankle={1},feet={2}", Push, Ankle, Feet) : "off";
    }
}
