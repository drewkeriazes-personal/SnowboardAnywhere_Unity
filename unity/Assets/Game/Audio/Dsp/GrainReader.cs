using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// Reads a slot's recordings as one endless sound: a stretch from a random spot of a random take, crossfaded into the
    /// next before the ear can learn it, each a little higher or lower than the last. The audio thread's.
    /// </summary>
    public sealed class GrainReader
    {
        /// <summary>s: a stretch's length, drawn between Shortest and Shortest + Spread, and the crossfade into the next</summary>
        const double Shortest = 0.5, Spread = 0.8, Fade = 0.12;
        /// <summary>how far a stretch's pitch may sit from the recording's</summary>
        const double Drift = 0.05;

        readonly Take[] _takes;
        readonly Rng _random;
        readonly double _sampleRate;
        readonly int _fadeLength;
        Stretch _now, _was;
        int _left, _fade;

        struct Stretch
        {
            public Take Take;
            public double At, Step;

            public float Next(double pitch)
            {
                float x = Take.Read(At);
                At += Step * pitch;
                while (At >= Take.Samples.Length) At -= Take.Samples.Length;
                return x;
            }
        }

        /// <param name="takes">at least one</param>
        public GrainReader(Take[] takes, double sampleRate, Rng random)
        {
            _takes = takes;
            _random = random;
            _sampleRate = sampleRate;
            _fadeLength = (int)(Fade * sampleRate);
            Begin();
        }

        void Begin()
        {
            var take = _takes[Math.Min((int)(_random.next() * _takes.Length), _takes.Length - 1)];
            int length = take.Samples.Length;
            double at = _random.next() * length;
            // the spot just heard is the one place a repeat would show: go half the take on
            if (take == _now.Take && Math.Abs(at - _now.At) < length * 0.25) at = (at + length * 0.5) % length;
            _now = new Stretch { Take = take, At = at, Step = take.Rate / _sampleRate * (1 + Drift * (2 * _random.next() - 1)) };
            _left = (int)((Shortest + Spread * _random.next()) * _sampleRate);
        }

        /// <param name="pitch">times the recording's, over the drift</param>
        public float Next(double pitch = 1)
        {
            if (--_left <= 0)
            {
                _was = _now;
                _fade = _fadeLength;
                Begin();
            }
            float x = _now.Next(pitch);
            if (_fade <= 0) return x;
            double a = (double)_fade-- / _fadeLength * Math.PI / 2; // equal power: the two are uncorrelated
            return (float)(x * Math.Cos(a) + _was.Next(pitch) * Math.Sin(a));
        }
    }
}
