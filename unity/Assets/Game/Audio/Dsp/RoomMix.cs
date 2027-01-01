using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The gear room's sounds, synthesised: a wood stove (a low roar and pops of split logs, to the right where it stands),
    /// wind at the window (to the left), a soft rush of air as the camera swings, a rustle of cloth as a piece changes, and what
    /// the local is at: two mugs touched, a tool along a board, keys pressed.
    /// <see cref="Level"/> and the sounds are called on the main thread,
    /// <see cref="Render"/> on the audio thread.
    /// </summary>
    public sealed class RoomMix
    {
        /// <summary>s: how fast the whole room follows <see cref="Level"/>, so it fades with the picture and never clicks</summary>
        public const double Ease = 0.12;
        /// <summary>pops of the stove a second, on average</summary>
        const double Pops = 7;
        const double SwingSeconds = 0.7, RustleSeconds = 0.16, ClinkSeconds = 1.1, ScrapeSeconds = 1.5, KeySeconds = 0.05;
        /// <summary>two glasses touched: each rings at its own pitches (Hz), the high ones gone first</summary>
        static readonly double[] Glass = { 1870, 2310, 4020, 5260, 7480 };
        /// <summary>each sound's own level under <see cref="Level"/> 1</summary>
        const float RoarGain = 0.5f, PopGain = 0.3f, WindGain = 0.3f, SwingGain = 0.16f, RustleGain = 0.13f,
            ClinkGain = 0.05f, ScrapeGain = 0.11f, KeyGain = 0.13f;

        readonly double _rate, _ease;
        readonly Rng _random;
        readonly Biquad _roar = new Biquad(FilterType.lowpass), _pop = new Biquad(FilterType.bandpass), _wind =
            new Biquad(FilterType.bandpass);
        readonly Biquad _air = new Biquad(FilterType.bandpass), _cloth = new Biquad(FilterType.highpass),
            _wax = new Biquad(FilterType.bandpass), _key = new Biquad(FilterType.bandpass);
        double _level, _popLeft, _popEnv, _popFade, _gustAt, _gust = 0.5, _swingT = SwingSeconds, _rustleT = 2 * RustleSeconds,
            _clinkT = ClinkSeconds,
            _scrapeT = ScrapeSeconds, _keyT = KeySeconds;
        volatile bool _swing, _rustle, _clink, _scrape, _press;
        volatile float _target;

        public RoomMix(double sampleRate, uint seed)
        {
            _rate = sampleRate;
            _ease = 1 - Math.Exp(-1 / (sampleRate * Ease));
            _random = new Rng(seed);
            _roar.Set(170, 0, sampleRate);
            _pop.Set(1800, 0.8f, sampleRate);
            _cloth.Set(2600, 0, sampleRate);
            _wax.Set(1500, 0.7f, sampleRate);
            _key.Set(2100, 1.1f, sampleRate);
        }

        /// <summary>the room's level, 0..1: the effects volume times how far in you are</summary>
        public float Level { get => _target; set => _target = float.IsNaN(value) ? 0 : Math.Max(0, Math.Min(1, value)); }

        /// <summary>the camera set off to another stop</summary>
        public void Swing() => _swing = true;

        /// <summary>a piece changed</summary>
        public void Rustle() => _rustle = true;

        /// <summary>two mugs touched</summary>
        public void Clink() => _clink = true;

        /// <summary>a tool set off along a board</summary>
        public void Scrape() => _scrape = true;

        /// <summary>a key pressed</summary>
        public void Key() => _press = true;

        float Noise() => (float)(_random.next() * 2 - 1);

        /// <summary>the next `n` samples added to left and right</summary>
        public void Render(float[] left, float[] right, int n)
        {
            if (_swing) { _swing = false; _swingT = 0; }
            if (_rustle) { _rustle = false; _rustleT = 0; }
            if (_clink) { _clink = false; _clinkT = 0; }
            if (_scrape) { _scrape = false; _scrapeT = 0; }
            if (_press) { _press = false; _keyT = 0; }
            // silent and staying so (the room is shut): nothing to work out
            if (_target <= 0 && _level < 1e-4) { _level = 0; return; }
            double dt = 1 / _rate;
            // the filters move once a block; at 1024 samples that is 20 ms, slower than any of these sweeps can be heard to step
            _gustAt += n * dt;
            double gust = 0.5 + 0.3 * Math.Sin(_gustAt * 0.61) + 0.2 * Math.Sin(_gustAt * 1.73 + 1);
            _wind.Set((float)(380 + 260 * gust), 2.2f, _rate);
            if (_swingT < SwingSeconds) _air.Set((float)(420 + 700 * Math.Sin(Math.PI * _swingT / SwingSeconds)), 0.9f, _rate);
            for (int i = 0; i < n; i++)
            {
                _level += (_target - _level) * _ease;
                _gust += (gust - _gust) * _ease;
                float roar = _roar.Process(Noise()) * RoarGain, pop = Pop(dt), wind =
                    _wind.Process(Noise()) * WindGain * (float)(0.25 + 0.75 * _gust);
                float once = OneShots(dt), k = (float)_level;
                left[i] += k * (0.45f * (roar + pop) + 0.85f * wind + once);
                right[i] += k * (0.9f * (roar + pop) + 0.4f * wind + once);
            }
        }

        /// <summary>the stove's pops: sharp little noises at random, most faint and a few loud, each dying in a few ms</summary>
        float Pop(double dt)
        {
            _popLeft -= dt;
            if (_popLeft <= 0)
            {
                _popLeft = -Math.Log(1 - _random.next()) / Pops;
                double loud = _random.next();
                _popEnv = 0.12 + 0.88 * loud * loud * loud * loud;
                _popFade = Math.Exp(-dt / (0.002 + 0.007 * _random.next()));
            }
            _popEnv *= _popFade;
            return _pop.Process((float)_popEnv * Noise()) * PopGain;
        }

        float OneShots(double dt)
        {
            float sum = 0;
            if (_swingT < SwingSeconds)
            {
                double s = Math.Sin(Math.PI * _swingT / SwingSeconds);
                sum += _air.Process(Noise()) * (float)(s * s) * SwingGain;
                _swingT += dt;
            }
            if (_rustleT < 2 * RustleSeconds)
            {
                // two strokes, the second softer: a sleeve pulled on
                double s = _rustleT % RustleSeconds / RustleSeconds;
                float stroke = (float)(Math.Min(1, s * 8) * (1 - s) * (1 - s)) * (_rustleT < RustleSeconds ? 1 : 0.6f);
                sum += _cloth.Process(Noise()) * stroke * RustleGain;
                _rustleT += dt;
            }
            if (_clinkT < ClinkSeconds)
            {
                double ring = 0;
                for (int k = 0; k < Glass.Length; k++)
                    ring += Math.Sin(2 * Math.PI * Glass[k] * _clinkT) * Math.Exp(-_clinkT * (7 + 5 * k)) / (1 + 0.5 * k);
                sum += (float)(ring * Math.Min(1, _clinkT * 1500) * Math.Min(1, (ClinkSeconds - _clinkT) * 20)) * ClinkGain;
                _clinkT += dt;
            }
            if (_scrapeT < ScrapeSeconds)
            {
                double s = Math.Sin(Math.PI * _scrapeT / ScrapeSeconds);
                sum += _wax.Process(Noise()) * (float)(s * s) * ScrapeGain;
                _scrapeT += dt;
            }
            if (_keyT < KeySeconds)
            {
                double s = _keyT / KeySeconds;
                sum += _key.Process(Noise()) * (float)(Math.Min(1, s * 20) * (1 - s) * (1 - s)) * KeyGain;
                _keyT += dt;
            }
            return sum;
        }
    }
}
