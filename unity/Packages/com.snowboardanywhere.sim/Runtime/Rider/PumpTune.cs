using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How strong the pump is (<see cref="Pump"/>) and the `-pump` knobs over it. Auto and Timed are metres of leg: how far he
    /// moves his weight against the snow's push. Realistic only. Unity-only (no TS twin).
    /// </summary>
    public sealed class PumpTune
    {
        /// <summary>a rider nobody sets: only the squat in a pipe pumps</summary>
        public static readonly PumpTune Unset = new PumpTune(0, 0, 1);
        public static readonly PumpTune Off = new PumpTune(0, 0, 0);
        public static readonly PumpTune Real = new PumpTune(0.08, 0.1, 1);

        static readonly string[] Names = { "strength", "auto", "timed", "pipe" };
        /// <summary>the most a leg can move (m)</summary>
        const double Leg = 1;

        /// <summary>his own pump, from the middle of his stance to folded or long; 0 keeps his legs still</summary>
        public readonly double Auto;
        /// <summary>the player's squat on open snow, standing to down</summary>
        public readonly double Timed;
        /// <summary>the share of the squat's pump in a pipe (<see cref="PipeSpec.Pump"/>)</summary>
        public readonly double Pipe;

        PumpTune(double auto, double timed, double pipe) { Auto = Math.Min(Leg, auto); Timed = Math.Min(Leg, timed); Pipe = pipe; }

        /// <summary>
        /// Reads `-pump`: `off`, or knobs over Realistic's numbers (<see cref="Knobs.Read"/>), `strength` times all of them. Null
        /// or empty is Realistic's; Arcade is always off.
        /// </summary>
        public static PumpTune Parse(string text, JumpMode mode)
        {
            text = (text ?? "").Trim();
            if (text.Equals("off", StringComparison.OrdinalIgnoreCase)) return Off;
            var v = new[] { 1, Real.Auto, Real.Timed, Real.Pipe };
            Knobs.Read("pump", text, Names, v);
            return mode == JumpMode.Arcade ? Off : new PumpTune(v[0] * v[1], v[0] * v[2], v[0] * v[3]);
        }

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "auto={0},timed={1},pipe={2}", Auto, Timed, Pipe);
    }
}
