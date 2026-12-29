using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How a landing on the hill is judged (<see cref="LandingJudge"/>) and the `-landing` knobs over it: how far across the board
    /// may be, how big a drop his legs take, and what the squat held in the air adds. Realistic only: Arcade, and a landing in a
    /// pipe, keep the game's first rules. Unity-only (no TS twin).
    /// </summary>
    public sealed class LandTune
    {
        /// <summary>the game's first rules, which none of these numbers touch</summary>
        public static readonly LandTune Off = new LandTune(false, 20, 60, 2.8, 13, 0.3);
        public static readonly LandTune Real = new LandTune(true, 20, 60, 2.8, 13, 0.3);

        static readonly string[] Names = { "clean", "catch", "stiff", "soak", "window" };

        /// <summary>these numbers judge</summary>
        public readonly bool On;
        /// <summary>after a spin, the board this far off his travel (degrees) is clean, and from this far its leading edge catches</summary>
        public readonly double Clean, Catch;
        /// <summary>
        /// the landing that is a fall, as hard as a drop of this many metres onto the flat: with straight legs, and with a full
        /// soak. A rider's legs take 1.5 m, 3 to 10 m hurts (docs/research/takeoff-physics.md); 13 m is 16 m/s into the snow. A
        /// little under 3 m, so a 3 m drop is a fall wherever the steps happen to meet the snow
        /// </summary>
        public readonly double Stiff, Soak;
        /// <summary>how long before the snow the squat is held for a full soak (s)</summary>
        public readonly double Window;

        LandTune(bool on, double clean, double @catch, double stiff, double soak, double window)
        {
            On = on; Clean = clean; Catch = Math.Max(clean + 1, @catch);
            Stiff = Math.Max(0.1, stiff); Soak = Math.Max(Stiff, soak); Window = Math.Max(Tuning.Step, window);
        }

        public static LandTune For(JumpMode mode) => mode == JumpMode.Arcade ? Off : Real;

        /// <summary>the drop onto the flat (m) that hits the snow at `impact` m/s</summary>
        public static double Drop(double impact) => impact * impact / (2 * Tuning.G);

        /// <summary>the drop that is a fall, with this much of a soak (0..1) and on this much of a bump field, where his legs work anyway</summary>
        public double Limit(double absorb, double bumps) => Stiff + (Soak - Stiff) * Math.Max(absorb, bumps);

        /// <summary>
        /// Reads `-landing`: `off`, or knobs `clean`, `catch`, `stiff`, `soak`, `window` over Realistic's numbers
        /// (<see cref="Knobs.Read"/>). Null or empty is <see cref="For"/>; Arcade is always off.
        /// </summary>
        public static LandTune Parse(string text, JumpMode mode)
        {
            text = (text ?? "").Trim();
            if (text.Equals("off", StringComparison.OrdinalIgnoreCase)) return Off;
            if (text.Length == 0) return For(mode);
            var v = new[] { Real.Clean, Real.Catch, Real.Stiff, Real.Soak, Real.Window };
            Knobs.Read("landing", text, Names, v);
            return mode == JumpMode.Arcade ? Off : new LandTune(true, v[0], v[1], v[2], v[3], v[4]);
        }

        public override string ToString() => !On ? "off" : string.Format(CultureInfo.InvariantCulture,
            "clean={0},catch={1},stiff={2},soak={3},window={4}", Clean, Catch, Stiff, Soak, Window);
    }
}
