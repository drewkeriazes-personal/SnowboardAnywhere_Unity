using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The odd creak of boughs rubbing in a closed stand on a windy day. Creaks fall due as a Poisson process by the stand
    /// and the wind, and each waits for the swell to rise so it lands with the gust. <see cref="Update"/> runs on the main
    /// thread once a frame, <see cref="Render"/> on the audio thread.
    /// </summary>
    public sealed class BoughCreaks
    {
        /// <summary>creaks a second in a closed stand in a full wind: one every 30 to 60 s in the trees on a storm day</summary>
        public const double PeakRate = 0.03;
        /// <summary>m/s over the canopy: no creak below CalmWind, the full rate from FullWind</summary>
        public const double CalmWind = 3, FullWind = 7;
        /// <summary>s from one creak's start to the next: longer than the longest creak, so two never overlap</summary>
        public const double MinGap = 1.5;
        /// <summary>creaks held for a rising swell at most; more in one lull would come out as a burst</summary>
        public const int MaxOwed = 3;

        readonly Rng _random;
        readonly double _sampleRate;
        readonly ConcurrentQueue<BoughCreak> _incoming = new ConcurrentQueue<BoughCreak>();
        readonly List<BoughCreak> _playing = new List<BoughCreak>();
        double _hazard, _nextArrival, _lastGust = double.NaN, _sinceLast = double.PositiveInfinity;
        int _owed;

        public BoughCreaks(double sampleRate, uint seed)
        {
            _sampleRate = sampleRate;
            _random = new Rng(seed);
            _nextArrival = Arrival();
        }

        /// <summary>creaks started so far</summary>
        public int Fired { get; private set; }

        /// <summary>the creak started last, null before the first</summary>
        public BoughCreak Last { get; private set; }

        /// <summary>creaks a second for a stand score (0 open .. 1 closed) and the wind over the canopy (m/s); 0 for a NaN or infinite input</summary>
        public static double Rate(double stand, double windSpeed)
        {
            if (!double.IsFinite(stand) || !double.IsFinite(windSpeed)) return 0;
            return PeakRate * Math.Min(1, Math.Max(0, stand)) * Geom2D.SmoothStep(windSpeed, CalmWind, FullWind);
        }

        /// <summary>one frame: true when a creak starts. <paramref name="gust"/> is the swell 0..1 (WindClock.Gust)</summary>
        public bool Update(double dt, double stand, double windSpeed, double gust)
        {
            if (!(dt > 0)) return false;
            bool rising = gust > _lastGust; // never on the first frame, nor across a NaN
            _lastGust = gust;
            _sinceLast += dt;
            double rate = Rate(stand, windSpeed);
            if (rate <= 0)
            {
                _owed = 0; // out of the stand or in still air: none held over to sound in the open
                return false;
            }
            for (_hazard += rate * dt; _hazard >= _nextArrival; _nextArrival = Arrival())
            {
                _hazard -= _nextArrival;
                _owed = Math.Min(MaxOwed, _owed + 1);
            }
            if (_owed == 0 || !rising || _sinceLast < MinGap) return false;
            _owed--;
            _sinceLast = 0;
            Fired++;
            Last = new BoughCreak(_random, _sampleRate);
            _incoming.Enqueue(Last);
            return true;
        }

        /// <summary>add the sounding creaks into `count` samples of each channel (the audio thread)</summary>
        public void Render(float[] left, float[] right, int count)
        {
            while (_incoming.TryDequeue(out var c)) _playing.Add(c);
            for (int i = _playing.Count - 1; i >= 0; i--)
                if (!_playing[i].Mix(left, right, count)) _playing.RemoveAt(i);
        }

        /// <summary>the next gap in unit hazard: exponential, mean 1</summary>
        double Arrival() => -Math.Log(1 - _random.next());
    }

    /// <summary>
    /// One creak, stick-slip as Farnell builds it: a sawtooth whose pulse rate wanders 25 to 70 Hz, ringing two resonances
    /// of the bough (a band in 350..900 Hz and 1.6 times it, Q 6), swelling in, held, let go, panned a few trees off.
    /// </summary>
    public sealed class BoughCreak
    {
        public const double Attack = 0.08, Release = 0.2;
        const double Q = 6, Overtone = 1.6, PulseJitter = 0.12;
        /// <summary>each slip's jump rings the two bands to about 0.45 of the saw's peak; this brings the creak's peak to about 1</summary>
        const double Makeup = 2.2;

        readonly double _sampleRate;
        readonly Biquad _body = new Biquad(FilterType.bandpass), _overtone = new Biquad(FilterType.bandpass);
        readonly Rng _pulses;
        readonly float _left, _right;
        readonly int _samples;
        double _phase, _jitter = 1;
        int _t;

        /// <summary>draws its shape from <paramref name="random"/> (the main thread); the pulse jitter has its own source for the audio thread</summary>
        internal BoughCreak(Rng random, double sampleRate)
        {
            _sampleRate = sampleRate;
            RateFrom = 25 + 45 * random.next();
            RateTo = 25 + 45 * random.next();
            Band = 350 + 550 * random.next();
            Hold = 0.3 + 0.7 * random.next();
            Gain = 0.02 + 0.03 * random.next();
            Pan = 0.8 * (2 * random.next() - 1);
            _pulses = new Rng(random.next() * 4294967296.0);
            _body.Set((float)Band, (float)Q, sampleRate);
            _overtone.Set((float)(Band * Overtone), (float)Q, sampleRate);
            double a = (Pan + 1) * Math.PI / 4; // WebAudio's equal-power pan of a mono source
            _left = (float)Math.Cos(a);
            _right = (float)Math.Sin(a);
            _samples = (int)Math.Round(Duration * sampleRate);
        }

        /// <summary>the stick-slip pulse rate at the start and the end (Hz)</summary>
        public double RateFrom { get; }
        public double RateTo { get; }
        /// <summary>the lower resonance (Hz); the upper is 1.6 times it</summary>
        public double Band { get; }
        public double Hold { get; }
        /// <summary>the peak level at the ear</summary>
        public double Gain { get; }
        /// <summary>-0.8 left .. 0.8 right</summary>
        public double Pan { get; }
        public double Duration => Attack + Hold + Release;

        /// <summary>0..1: a linear rise over Attack, held, a linear fall over Release</summary>
        public double Envelope(double time) =>
            time < Attack ? Math.Max(0, time / Attack) : time < Attack + Hold ? 1 : Math.Max(0, (Duration - time) / Release);

        /// <summary>add the next `n` samples into each channel; false once it has ended</summary>
        internal bool Mix(float[] left, float[] right, int n)
        {
            for (int i = 0; i < n; i++, _t++)
            {
                if (_t >= _samples) return false;
                double time = _t / _sampleRate, s = time / Duration;
                double rate = (RateFrom + (RateTo - RateFrom) * s * s * (3 - 2 * s)) * _jitter, d = rate / _sampleRate;
                float x = WebAudio.Osc(OscType.sawtooth, _phase, d);
                _phase += d;
                if (_phase >= 1)
                {
                    _phase -= 1;
                    _jitter = 1 + PulseJitter * (2 * _pulses.next() - 1); // each slip a little early or late
                }
                double y = (_body.Process(x) + _overtone.Process(x)) * Makeup * Gain * Envelope(time);
                left[i] += (float)(y * _left);
                right[i] += (float)(y * _right);
            }
            return true;
        }
    }
}
