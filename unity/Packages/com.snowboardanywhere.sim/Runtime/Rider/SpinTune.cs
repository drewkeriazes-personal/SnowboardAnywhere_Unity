using System;
using System.Globalization;
using System.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The feel numbers of the spin on the snow (<see cref="SnowSpin"/>) and the `-spin` knobs over them; how fast it turns is the
    /// rail's (<see cref="GrindTune.Turn"/>). Realistic only. Unity-only (no TS twin).
    /// </summary>
    public sealed class SpinTune
    {
        static readonly string[] Names = { "build", "run", "flat", "lead", "guard", "plant", "dig" };
        public static readonly SpinTune Real = new SpinTune(new[] { 0.15, 0.2, 2.8, 2.5, 8, 0.15, 1 });

        readonly double[] _v;
        SpinTune(double[] knobs) => _v = knobs;

        /// <summary>how long the turn takes to its full pace, and how long it runs on once the trigger is up (s)</summary>
        public double Build => Math.Max(Tuning.Step, _v[0]);
        public double Run => Math.Max(Tuning.Step, _v[1]);
        /// <summary>of the way to a catch each second, flat across at full speed, and how many times that on the leading edge</summary>
        public double Flat => _v[2];
        public double Lead => _v[3];
        /// <summary>the edge up the hill holds him from this far over (rad; the knob is in degrees)</summary>
        public double Guard => Math.Max(0.1, _v[4]) * Tuning.D2R;
        /// <summary>set down flat across at speed, he has this long to get onto his edge (s)</summary>
        public double Plant => Math.Max(Tuning.Step, _v[5]);
        /// <summary>how hard his edge digs in for how far it is tipped</summary>
        public double Dig => _v[6];

        /// <summary>Reads `-spin`: the knobs in <see cref="Names"/> over Realistic's numbers (<see cref="Knobs.Read"/>)</summary>
        public static SpinTune Parse(string text, JumpMode mode)
        {
            if (string.IsNullOrWhiteSpace(text)) return Real;
            var v = (double[])Real._v.Clone();
            Knobs.Read("spin", text, Names, v);
            return new SpinTune(v);
        }

        public override string ToString() =>
            string.Join(",", Names.Select((n, i) => n + "=" + _v[i].ToString(CultureInfo.InvariantCulture)));
    }
}
