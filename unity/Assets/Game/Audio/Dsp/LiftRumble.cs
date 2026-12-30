using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The low roll of the lift under the rider's own chair, slowly swelling and fading: the lifts' recorded motor at half speed,
    /// kept to its lows. On the audio thread; silent without the recording.
    /// </summary>
    public sealed class LiftRumble
    {
        /// <summary>times the motor's recorded speed</summary>
        public const double Speed = 0.5;
        /// <summary>swells a second, and how far each goes either side of the middle level</summary>
        public const double Swells = 0.8;
        const double Middle = 0.6, Swell = 0.4;
        /// <summary>the level at 1, over the recordings' own (<see cref="Take.SteadyRms"/>)</summary>
        const double Level = 0.34;
        const float Silent = 1e-4f;

        readonly GrainReader _reader;
        readonly SnowBand.Filter _band = new SnowBand.Filter(SnowBand.LiftRumble);
        readonly double _sampleRate;
        double _phase;
        float _level;

        public LiftRumble(double sampleRate, Take[] takes, Rng random)
        {
            _sampleRate = sampleRate;
            if (takes.Length > 0) _reader = new GrainReader(takes, sampleRate, random);
            _band.Set(SnowBand.LiftRumble.High, sampleRate);
        }

        /// <summary>add <paramref name="n"/> samples to both sides, going to <paramref name="level"/> (0..1) by the last</summary>
        public void Quantum(float level, float[] left, float[] right, int n)
        {
            if (_reader == null || (level < Silent && _level < Silent)) return;
            float step = (level - _level) / n;
            for (int s = 0; s < n; s++)
            {
                _level += step;
                _phase += Swells / _sampleRate;
                if (_phase >= 1) _phase -= 1;
                double swell = Middle + Swell * Math.Sin(2 * Math.PI * _phase);
                float y = _band.Next(_reader.Next(Speed)) * (float)(Level * swell) * _level;
                left[s] += y;
                right[s] += y;
            }
            _level = level;
        }

        /// <summary>back to silence after a sample that was not finite</summary>
        public void Clear()
        {
            _band.Clear();
            _level = 0;
        }
    }
}
