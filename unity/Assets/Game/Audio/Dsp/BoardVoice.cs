using System;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The board's steady sounds on the audio thread: each slot its recordings read in stretches (<see cref="GrainReader"/>),
    /// kept to its band, at the level the main thread wrote (<see cref="BoardMix"/>). Ice also catches and lets go, unevenly.
    /// A slot at rest costs nothing.
    /// </summary>
    public sealed class BoardVoice
    {
        /// <summary>param block: each steady slot's level, then each one's lowpass corner (Hz), then the ice's catches a second</summary>
        public const int Gain = 0, High = SoundTakes.Steady, Chatter = 2 * SoundTakes.Steady, Count = Chatter + 1;
        /// <summary>s: a level's ease from one frame's value to the next, so a frame never steps it</summary>
        const double Ease = 0.008;
        const float Silent = 1e-5f;
        /// <summary>how much of the ice's level is left between two catches</summary>
        const double Floor = 0.1;

        /// <summary>written by the main thread, read once a render quantum</summary>
        public readonly float[] Params = new float[Count];
        readonly float[] _q = new float[Count];
        readonly float[] _level = new float[SoundTakes.Steady];
        readonly GrainReader[] _readers;
        readonly SnowBand.Filter[] _bands;
        readonly double _sampleRate;
        readonly Rng _random;
        double _phase, _cycle = 1, _catch = 1;

        public BoardVoice(double sampleRate, SoundTakes takes, uint seed)
        {
            _sampleRate = sampleRate;
            _random = new Rng(seed);
            var slots = Enumerable.Range(0, SoundTakes.Steady).Select(i => (BoardSlot)i).ToArray();
            _readers = slots.Select(s => new GrainReader(Playable(takes.Of(s), SnowBand.Of(s)), sampleRate, _random)).ToArray();
            _bands = slots.Select(s => new SnowBand.Filter(SnowBand.Of(s))).ToArray();
            for (int i = 0; i < SoundTakes.Steady; i++) Params[High + i] = _q[High + i] = SnowBand.Of((BoardSlot)i).High;
        }

        /// <summary>a slot with no recording plays noise in its band, so a missing file is never a silent snow</summary>
        Take[] Playable(Take[] takes, SnowBand band)
        {
            if (takes.Length > 0) return takes;
            var noise = new float[(int)(6 * _sampleRate)];
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)(_random.next() * 2 - 1);
            return new[] { Take.Steady(new WindClip(noise, 1, (int)_sampleRate), band) };
        }

        /// <summary>
        /// add <paramref name="n"/> samples: the board into <paramref name="self"/>, the wind into both sides past it.
        /// Returns how many params were not finite.
        /// </summary>
        public int Quantum(float[] self, float[] left, float[] right, int n)
        {
            int bad = WebAudio.TakeParams(Params, _q);
            float ease = (float)(1 - Math.Exp(-1 / (Ease * _sampleRate)));
            for (int i = 0; i < SoundTakes.Steady; i++)
            {
                float to = Math.Max(0, _q[Gain + i]), level = _level[i];
                if (to < Silent && level < Silent) continue;
                bool ice = i == (int)BoardSlot.Ice, wind = i == (int)BoardSlot.Wind;
                var band = _bands[i];
                var reader = _readers[i];
                band.Set(_q[High + i], _sampleRate);
                for (int s = 0; s < n; s++)
                {
                    level += (to - level) * ease;
                    float y = band.Next(reader.Next()) * level;
                    if (ice) y *= Catching();
                    if (wind) { left[s] += y; right[s] += y; }
                    else self[s] += y;
                }
                _level[i] = level;
            }
            return bad;
        }

        /// <summary>
        /// the ice's level as the edge catches and lets go: each catch its own length and strength, a sharp start and a
        /// quick fade, about as loud over time as a steady one
        /// </summary>
        float Catching()
        {
            _phase += _q[Chatter] * _cycle / _sampleRate;
            if (_phase >= 1)
            {
                _phase -= Math.Floor(_phase);
                _cycle = 0.55 + 0.9 * _random.next();
                _catch = 0.35 + 0.65 * _random.next();
            }
            double let = 1 - _phase;
            return (float)(2.1 * (Floor + (1 - Floor) * _catch * let * let * let) * Math.Min(1, _phase * 25));
        }

        /// <summary>back to silence after a sample that was not finite</summary>
        public void Clear()
        {
            foreach (var band in _bands) band.Clear();
            Array.Clear(_level, 0, _level.Length);
        }
    }
}
