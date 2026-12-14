using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// One kind of rock under the board: scales on the stone scrape's tone and stick-slip rate, its band spacing and
    /// level floor, and the gravel's ring
    /// </summary>
    public readonly struct RockVoicing
    {
        public readonly double Tone, Rate, UpperRatio, Floor, Ring;

        public RockVoicing(double tone, double rate, double upperRatio, double floor, double ring)
        {
            Tone = tone; Rate = rate; UpperRatio = upperRatio; Floor = floor; Ring = ring;
        }

        /// <summary>
        /// granite slab, smooth ledge (higher, finer, faster), coarse boulder (lower, slower catches), gritty rock
        /// (a denser rasp)
        /// </summary>
        public static readonly RockVoicing[] All =
        {
            new RockVoicing(1, 1, 1.8, 0.3, 1),
            new RockVoicing(1.25, 1.6, 1.6, 0.3, 1.1),
            new RockVoicing(0.75, 0.6, 2.1, 0.2, 0.88),
            new RockVoicing(1.1, 1.3, 2.0, 0.5, 0.95),
        };
    }

    /// <summary>
    /// Which rock the board is on, so crossing rock after rock never sounds the same: a new voicing (never the one
    /// before) each time the rock sounds start after a quiet spell, and again every 4 to 8 s on a long stretch, glided
    /// to over about 0.15 s so it reads as a new patch rather than a cut. Runs on the audio thread from the Synth's own
    /// random source.
    /// </summary>
    public sealed class RockCharacter
    {
        const double QuietSecs = 0.3, HoldMin = 4, HoldSpan = 4, GlidePerQuantum = 0.02;

        readonly Rng _grit;
        RockVoicing _target = RockVoicing.All[0];
        double _quiet = QuietSecs, _hold;

        public int Index { get; private set; }
        public double Tone { get; private set; } = 1;
        public double Rate { get; private set; } = 1;
        public double UpperRatio { get; private set; } = 1.8;
        public double Floor { get; private set; } = 0.3;
        public double Ring { get; private set; } = 1;

        public RockCharacter(Rng grit) { _grit = grit; }

        /// <summary>once a render quantum of `secs`: `sounding` is whether any rock layer has a gain this quantum</summary>
        public void Quantum(bool sounding, double secs)
        {
            if (!sounding) { _quiet += secs; return; }
            bool fresh = _quiet >= QuietSecs;
            _quiet = 0;
            _hold -= secs;
            if (fresh || _hold <= 0)
            {
                Index = (Index + 1 + (int)(_grit.next() * (RockVoicing.All.Length - 1))) % RockVoicing.All.Length;
                _target = RockVoicing.All[Index];
                _hold = HoldMin + HoldSpan * _grit.next();
            }
            double k = fresh ? 1 : GlidePerQuantum; // after quiet nothing is ringing, so take the new rock at once
            Tone += (_target.Tone - Tone) * k;
            Rate += (_target.Rate - Rate) * k;
            UpperRatio += (_target.UpperRatio - UpperRatio) * k;
            Floor += (_target.Floor - Floor) * k;
            Ring += (_target.Ring - Ring) * k;
        }
    }
}
