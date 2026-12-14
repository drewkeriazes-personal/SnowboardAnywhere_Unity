using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The board's base and edge sliding on stone, under the gravel of the Synth's rock scrapes (not in TS): friction
    /// noise in two drifting bands whose level catches and slips (stick-slip) at `Rate` Hz, each cycle's length and
    /// strength drawn fresh so no two are alike. When the metal edge bites, the upper band comes up: harsher but never
    /// pitched, since a narrow band of noise that swells and glides reads as a bird's chirp.
    /// Its randomness is the Synth's audio-thread source, never RideAudio's, so the main-thread draws stay in TS's order.
    /// </summary>
    public sealed class StoneScrape
    {
        /// <summary>param block: rasp gain, stick-slip rate (Hz), the lower band's centre (Hz), the edge's bite (0..1)</summary>
        public const int Gain = 0, Rate = 1, Tone = 2, Bite = 3, Count = 4;
        /// <summary>the upper band sits this far above the lower (the edge's bite over the base's drag)</summary>
        const double UpperRatio = 2.4;

        /// <summary>written by the main thread, read once a render quantum</summary>
        public readonly float[] Params = new float[Count];
        readonly float[] _q = new float[Count];
        readonly double _sampleRate;
        readonly Rng _grit;
        readonly Biquad _lower = new Biquad(FilterType.bandpass), _upper = new Biquad(FilterType.bandpass);
        readonly float[] _curve = WebAudio.TanhCurve(1.5);
        double _phase, _cycle = 1, _peak = 1, _wander = 1, _wanderTarget = 1;

        public StoneScrape(double sampleRate, Rng grit)
        {
            _sampleRate = sampleRate;
            _grit = grit;
        }

        /// <summary>at a render quantum's start: take the params, drift the bands</summary>
        public void Quantum()
        {
            Array.Copy(Params, _q, Count);
            if (_q[Gain] <= 0) return;
            // the band centre wanders as the board crosses grains of different size: a new target now and then, glided to
            if (_grit.next() < 0.02) _wanderTarget = 0.85 + 0.3 * _grit.next();
            _wander += (_wanderTarget - _wander) * 0.02;
            _lower.Set((float)(_q[Tone] * _wander), 1.3f, _sampleRate);
            _upper.Set((float)(_q[Tone] * UpperRatio * _wander), 1.4f, _sampleRate); // wide: a narrower band whistles
        }

        /// <summary>one sample</summary>
        public float Next()
        {
            if (_q[Gain] <= 0) return 0;
            float w = (float)(_grit.next() * 2 - 1);
            // stick-slip: the level jumps when the base lets go, then fades as it catches again
            _phase += _q[Rate] * _cycle / _sampleRate;
            if (_phase >= 1) { _phase -= 1; _cycle = 0.6 + 0.8 * _grit.next(); _peak = 0.3 + 0.7 * _grit.next(); }
            double slip = 1 - _phase;
            float amp = (float)(0.3 + 0.7 * _peak * slip * slip * slip), upper = 0.9f + 1.4f * _q[Bite];
            return WebAudio.Shape(_curve, (_lower.Process(w) * 1.6f + _upper.Process(w) * upper) * amp) * _q[Gain];
        }
    }
}
