using System;
using System.Globalization;
using System.Linq;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The feel numbers of <see cref="Grind"/>, per jump mode, and the `-grind` knobs over Realistic's. Arcade, and either
    /// mode with Press balance Off, keep the plain grind: a centred start, a quick snap, no cues, no cost to tipping off.
    /// Unity-only (no TS twin).
    /// </summary>
    public sealed class GrindTune
    {
        static readonly string[] Names =
        {
            "offset", "across", "snap", "wide", "low", "late", "ease", "cue", "slide", "heel", "back", "switch", "slow",
            "press", "end",
        };

        public static readonly GrindTune Real = new GrindTune(0.4, 35 * D2R,
            new[] { 0.6, 0.2, 8, 0.1, 0.1, 0.06, 0.3, 1, 0.4, 0.2, 0.3, 0.2, 0, 1.5, 0.15 });
        public static readonly GrindTune Arcade = Plain(0.6, 45 * D2R);
        static readonly GrindTune RealOff = Plain(Real.Radius, Real.Angle);

        /// <summary>
        /// the snap: the board catches within Radius m of the line (past half the jib's top), travelling within Angle of it.
        /// Realistic's are docs/research/trick-system-roadmap.md 4.7
        /// </summary>
        public readonly double Radius, Angle;
        readonly double[] _v;

        GrindTune(double radius, double angle, double[] knobs) { Radius = radius; Angle = angle; _v = knobs; }

        static GrindTune Plain(double radius, double angle)
        {
            var v = new double[Names.Length];
            v[2] = 15;
            return new GrindTune(radius, angle, v);
        }

        /// <summary>the balance a landing starts with: at the snap's edge, and per m/s across the line</summary>
        public double Offset => _v[0];
        public double Across => _v[1];
        /// <summary>how fast the board is pulled onto the line (1/s)</summary>
        public double Snap => _v[2];
        /// <summary>
        /// a landing just past the snap still catches: this much further out and lower (m), starting Late further off balance
        /// </summary>
        public double Wide => _v[3];
        public double Low => _v[4];
        public double Late => _v[5];
        /// <summary>the tipping eases in over this long after the lock (s)</summary>
        public double Ease => _v[6];
        /// <summary>how strongly the balance shows: the body's lean and the pad's rumble; 0 hides the meter too</summary>
        public double Cue => _v[7];
        /// <summary>what each part of a tip-off adds to its <see cref="Grind.Severity"/></summary>
        public double Slide => _v[8];
        public double Heel => _v[9];
        public double Back => _v[10];
        public double Switch => _v[11];
        /// <summary>the share of its speed the game loses for the first half second on (<see cref="Grind.TimeScale"/>); 0: none</summary>
        public double Slow => _v[12];
        /// <summary>
        /// how many times as fast the balance runs in a full nose or tail press, on the grind's one meter; 0: the press keeps
        /// its own balance, as on the snow
        /// </summary>
        public double Press => _v[13];
        /// <summary>what a press adds to its <see cref="Grind.Severity"/>: lost over the loaded end of a slide, or in line</summary>
        public double End => _v[14];

        public static GrindTune For(JumpMode mode) => mode == JumpMode.Arcade ? Arcade : Real;

        /// <summary>the jump mode's grind with Press balance Off: nothing tips, so nothing else differs from the plain grind</summary>
        public static GrindTune Off(JumpMode mode) => mode == JumpMode.Arcade ? Arcade : RealOff;

        /// <summary>
        /// Reads `-grind`: the knobs in <see cref="Names"/> over the jump mode's numbers (<see cref="Knobs.Read"/>). Null or
        /// empty is <see cref="For"/>.
        /// </summary>
        public static GrindTune Parse(string text, JumpMode mode)
        {
            var d = For(mode);
            if (string.IsNullOrWhiteSpace(text)) return d;
            var v = (double[])d._v.Clone();
            Knobs.Read("grind", text, Names, v);
            return new GrindTune(d.Radius, d.Angle, v);
        }

        public override string ToString() =>
            string.Join(",", Names.Select((n, i) => n + "=" + _v[i].ToString(CultureInfo.InvariantCulture)));
    }
}
