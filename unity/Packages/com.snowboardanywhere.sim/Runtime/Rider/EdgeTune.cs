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
        public static readonly EdgeTune Off = new EdgeTune(double.PositiveInfinity, double.PositiveInfinity);
        /// <summary>a push of 28 is about 2.9 g for a body 1 m up; a full lay-over at 15 m/s is meant to take about 0.4 s</summary>
        public static readonly EdgeTune Real = new EdgeTune(28, 0.3);

        static readonly string[] Names = { "push", "ankle" };
        /// <summary>any less and he would never get across, or have no ankles to divide by</summary>
        const double LeastPush = 1, LeastAnkle = 0.01;

        /// <summary>the most his weight is pushed toward the new edge (of the way from flat to full, 1/s^2); higher is quicker</summary>
        public readonly double Push;
        /// <summary>what his ankles do without him (of the way from flat to full): a move this near is theirs, and they roll the board this far
        /// ahead of his weight; twice as far to go and it waits for him</summary>
        public readonly double Ankle;

        EdgeTune(double push, double ankle) { Push = Math.Max(LeastPush, push); Ankle = Math.Max(LeastAnkle, ankle); }

        /// <summary>the turn comes from where his weight is, not from the edge alone</summary>
        internal bool Waits => !double.IsInfinity(Push);

        /// <summary>
        /// Reads `-edge`: `off`, or knobs over Realistic's numbers (<see cref="Knobs.Read"/>). Null or empty is Realistic's; Arcade
        /// never reads it (<see cref="EdgeShift.On"/>)
        /// </summary>
        public static EdgeTune Parse(string text, JumpMode mode)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return Real;
            if (text.Equals("off", StringComparison.OrdinalIgnoreCase)) return Off;
            var v = new[] { Real.Push, Real.Ankle };
            Knobs.Read("edge", text, Names, v);
            return new EdgeTune(v[0], v[1]);
        }

        public override string ToString() =>
            Waits ? string.Format(CultureInfo.InvariantCulture, "push={0},ankle={1}", Push, Ankle) : "off";
    }
}
