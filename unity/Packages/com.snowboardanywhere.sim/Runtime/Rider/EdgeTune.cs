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
        /// <summary>no limit on his weight, and neither the board nor the turn waits for it</summary>
        public static readonly EdgeTune Off = new EdgeTune(double.PositiveInfinity, double.PositiveInfinity);
        /// <summary>a push of 24 is about 2.4 g for a body 1 m up; a full lay-over at 15 m/s takes about 0.4 s</summary>
        public static readonly EdgeTune Real = new EdgeTune(24, 0.25);

        static readonly string[] Names = { "push", "ankle" };
        /// <summary>any less and he would never get across</summary>
        const double Least = 1;

        /// <summary>the most his weight is pushed toward the new edge (of the way from flat to full, 1/s^2); higher is quicker</summary>
        public readonly double Push;
        /// <summary>how far the board may roll ahead of his weight, which is what his ankles give (of the way from flat to full)</summary>
        public readonly double Ankle;

        EdgeTune(double push, double ankle) { Push = Math.Max(Least, push); Ankle = ankle; }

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
