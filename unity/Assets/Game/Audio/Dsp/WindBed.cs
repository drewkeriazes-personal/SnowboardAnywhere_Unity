using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>A recording's samples as AudioClip.GetData gives them: interleaved, at <see cref="Rate"/> Hz</summary>
    public readonly struct WindClip
    {
        public WindClip(float[] samples, int channels, int rate)
        {
            Samples = samples;
            Channels = channels;
            Rate = rate;
        }

        public float[] Samples { get; }
        public int Channels { get; }
        public int Rate { get; }

        /// <summary>its channels' mean, or null when there is nothing to play</summary>
        public float[] Mono()
        {
            if (Samples == null || Channels < 1 || Rate <= 0 || Samples.Length < Channels) return null;
            var mono = new float[Samples.Length / Channels];
            for (int f = 0, k = 0; f < mono.Length; f++)
            {
                double sum = 0;
                for (int c = 0; c < Channels; c++, k++) sum += Samples[k];
                mono[f] = (float)(sum / Channels);
            }
            return mono;
        }
    }

    /// <summary>
    /// The wind you hear, from two looped recordings shaped by <see cref="ForestMix"/>: the ear wind (one read, a lowpass,
    /// in both ears) and the bough sough (the pine clip read at two points half a loop apart so the sides are
    /// decorrelated, each through the needle band and panned to a side, a shared trunk roar under them, all darkened by
    /// the snow on the boughs). <see cref="Set"/> runs on the main thread once a frame, <see cref="Render"/> on the audio
    /// thread, which eases every level and cutoff toward the frame's over <see cref="Ease"/> so a frame hitch never steps them.
    /// </summary>
    public sealed class WindBed
    {
        /// <summary>s: the time constant every level and cutoff eases on</summary>
        public const double Ease = 0.3;
        /// <summary>Hz: the swell's gust walk (Farnell's), one per side, and the ear wind's squall</summary>
        public const double SwellRate = 0.5, SquallRate = 3;
        /// <summary>the swell's floor; it walks between this and 1</summary>
        public const double SwellFloor = 0.6;
        /// <summary>how far a full squall swings the ear wind's level either way</summary>
        public const double SquallSwing = 0.5;
        /// <summary>the needle bands' pans, -Pan left and +Pan right</summary>
        public const double Pan = 0.6;
        /// <summary>the trunk roar under the needles: a lowpass at RoarCutoff Hz, at RoarShare of the band's gain</summary>
        public const double RoarCutoff = 220, RoarShare = 0.4;
        /// <summary>the filters' Q as WebAudio reads it (dB for a lowpass, plain for a bandpass)</summary>
        public const double EarQ = 0.7, SoughQ = 0.5, LowpassQ = 1;
        /// <summary>m/s: the wind at which each clip is levelled to filtered white noise, as the research's gains were set</summary>
        public const double ReferenceWind = 5;
        /// <summary>s of each clip's tail crossfaded into its head, so the loop has no seam</summary>
        public const double Seam = 0.5;
        const int Block = 128;

        readonly double _sampleRate, _ease;
        readonly Loop _ear, _sough;
        readonly Biquad _earLp = new Biquad(FilterType.lowpass), _roar = new Biquad(FilterType.lowpass);
        readonly Biquad _bandL = new Biquad(FilterType.bandpass), _bandR = new Biquad(FilterType.bandpass);
        readonly Biquad _darkL = new Biquad(FilterType.lowpass), _darkR = new Biquad(FilterType.lowpass);
        readonly ValueNoise _swellL, _swellR, _squall;
        readonly float _near, _far; // the equal-power pan of a band to its own side and the other
        // written on the main thread, read on the audio thread: each double is atomic, and a block mixing two frames is inaudible
        ForestLevels _target;
        double _earGain, _earCutoff, _squallDepth, _soughGain, _soughCentre, _darkCutoff;

        /// <summary>a missing or empty clip leaves its voice silent</summary>
        public WindBed(double sampleRate, WindClip ear, WindClip sough, uint seed)
        {
            _sampleRate = sampleRate;
            _ease = 1 - Math.Exp(-Block / (sampleRate * Ease));
            _ear = Loop.From(ear, sampleRate, FilterType.lowpass, ForestMix.EarCutoff(ReferenceWind), EarQ);
            _sough = Loop.From(sough, sampleRate, FilterType.bandpass, ForestMix.SoughCentre(ReferenceWind), SoughQ);
            var random = new Rng(seed);
            _swellL = new ValueNoise(random);
            _swellR = new ValueNoise(random);
            _squall = new ValueNoise(random);
            double a = (1 - Pan) * Math.PI / 4; // WebAudio's equal-power pan of a mono source at -Pan
            _near = (float)Math.Cos(a);
            _far = (float)Math.Sin(a);
        }

        /// <summary>true when the voice has a clip</summary>
        public bool HasEar => _ear != null;
        public bool HasSough => _sough != null;

        /// <summary>the levels now, as the audio thread has eased them</summary>
        public ForestLevels Now => new ForestLevels(_earGain, _earCutoff, _squallDepth, _soughGain, _soughCentre, _darkCutoff);

        /// <summary>the frame's levels (the main thread)</summary>
        public void Set(in ForestLevels levels)
        {
            _target = levels;
        }

        /// <summary>add `count` samples of each side into <paramref name="left"/> and <paramref name="right"/> (the audio thread)</summary>
        public void Render(float[] left, float[] right, int count)
        {
            for (int at = 0; at < count; at += Block) Quantum(left, right, at, Math.Min(Block, count - at));
        }

        void Quantum(float[] left, float[] right, int at, int n)
        {
            Glide();
            double dt = n / _sampleRate;
            float swellL = (float)(SwellFloor + (1 - SwellFloor) * _swellL.Advance(dt * SwellRate));
            float swellR = (float)(SwellFloor + (1 - SwellFloor) * _swellR.Advance(dt * SwellRate));
            float ear = (float)(_earGain * (1 + SquallSwing * _squallDepth * (2 * _squall.Advance(dt * SquallRate) - 1)));
            float sough = (float)_soughGain, roar = (float)(RoarShare * _soughGain) * 0.5f * (swellL + swellR);
            if (_ear != null)
            {
                _earLp.Set((float)_earCutoff, (float)EarQ, _sampleRate);
                for (int i = at; i < at + n; i++)
                {
                    float y = _earLp.Process(_ear.Next(i - at)) * ear;
                    left[i] += y;
                    right[i] += y;
                }
                _ear.Step(n);
            }
            if (_sough == null) return;
            _bandL.Set((float)_soughCentre, (float)SoughQ, _sampleRate);
            _bandR.Set((float)_soughCentre, (float)SoughQ, _sampleRate);
            _roar.Set((float)RoarCutoff, (float)LowpassQ, _sampleRate);
            _darkL.Set((float)_darkCutoff, (float)LowpassQ, _sampleRate);
            _darkR.Set((float)_darkCutoff, (float)LowpassQ, _sampleRate);
            float l0 = sough * swellL, r0 = sough * swellR;
            for (int i = at, k = 0; i < at + n; i++, k++)
            {
                float a = _sough.Next(k), b = _sough.Next(k, 0.5);
                float bl = _bandL.Process(a) * l0, br = _bandR.Process(b) * r0;
                float trunk = _roar.Process(0.5f * (a + b)) * roar; // centred: in both ears whole, as a mono node into a stereo output
                left[i] += _darkL.Process(bl * _near + br * _far + trunk);
                right[i] += _darkR.Process(bl * _far + br * _near + trunk);
            }
            _sough.Step(n);
        }

        /// <summary>one block's ease toward the frame's levels; the cutoffs start where the first frame put them, the gains at 0</summary>
        void Glide()
        {
            var t = _target;
            if (_earCutoff == 0)
            {
                _earCutoff = t.EarCutoff;
                _soughCentre = t.SoughCentre;
                _darkCutoff = t.DarkCutoff;
            }
            _earGain += (t.EarGain - _earGain) * _ease;
            _earCutoff += (t.EarCutoff - _earCutoff) * _ease;
            _squallDepth += (t.Squall - _squallDepth) * _ease;
            _soughGain += (t.SoughGain - _soughGain) * _ease;
            _soughCentre += (t.SoughCentre - _soughCentre) * _ease;
            _darkCutoff += (t.DarkCutoff - _darkCutoff) * _ease;
        }

        /// <summary>
        /// a loop of <paramref name="mono"/> with no seam: its last <paramref name="seam"/> samples crossfaded (equal power,
        /// the two being uncorrelated) into its head, so the wrap runs from the tail straight into what followed it
        /// </summary>
        public static float[] Seamless(float[] mono, int seam)
        {
            int length = mono.Length - seam;
            var looped = new float[length];
            Array.Copy(mono, looped, length);
            for (int i = 0; i < seam; i++)
            {
                double t = (double)i / seam;
                looped[i] = (float)(mono[i] * Math.Sqrt(t) + mono[length + i] * Math.Sqrt(1 - t));
            }
            return looped;
        }

        /// <summary>
        /// A recording made mono, levelled and looped, read at the output rate (linear between samples). Its level is set so
        /// that through its voice's filter at the reference wind it has the RMS uniform white noise in -1..1 would: the
        /// research's gains were set against filtered noise.
        /// </summary>
        sealed class Loop
        {
            readonly float[] _samples;
            readonly double _step;
            double _position;

            Loop(float[] samples, double step)
            {
                _samples = samples;
                _step = step;
            }

            /// <summary>null for a missing, empty or silent clip (an empty one's level is NaN)</summary>
            public static Loop From(in WindClip clip, double sampleRate, FilterType type, double cutoff, double q)
            {
                var mono = clip.Mono();
                if (mono == null) return null;
                int seam = (int)Math.Min(Seam * clip.Rate, mono.Length / 4);
                var looped = Seamless(mono, seam);
                double level = Rms(looped, type, cutoff, q, clip.Rate);
                if (!(level > 0) || double.IsInfinity(level)) return null;
                float gain = (float)(WhiteRms(type, cutoff, q, clip.Rate) / level);
                for (int i = 0; i < looped.Length; i++) looped[i] *= gain;
                return new Loop(looped, clip.Rate / sampleRate);
            }

            /// <summary>the sample `k` output samples into this block, `offset` of a loop on (the audio thread)</summary>
            public float Next(int k, double offset = 0)
            {
                int n = _samples.Length;
                double p = _position + k * _step + offset * n;
                p -= Math.Floor(p / n) * n;
                int i = (int)p, j = i + 1 == n ? 0 : i + 1;
                float f = (float)(p - i);
                return _samples[i] + (_samples[j] - _samples[i]) * f;
            }

            /// <summary>move on `n` output samples</summary>
            public void Step(int n)
            {
                _position += n * _step;
                if (_position >= _samples.Length) _position -= _samples.Length;
            }

            static double Rms(float[] x, FilterType type, double cutoff, double q, double rate)
            {
                var filter = new Biquad(type);
                filter.Set((float)cutoff, (float)q, rate);
                foreach (var s in x) filter.Process(s); // a lap to settle the filter on the loop
                double sum = 0;
                foreach (var s in x)
                {
                    double y = filter.Process(s);
                    sum += y * y;
                }
                return Math.Sqrt(sum / x.Length);
            }

            /// <summary>uniform noise in -1..1 (variance 1/3) through the filter: the mean of |H|^2 up to Nyquist</summary>
            static double WhiteRms(FilterType type, double cutoff, double q, double rate)
            {
                const int Points = 2048;
                double power = 0;
                for (int i = 0; i < Points; i++)
                {
                    Biquad.Response(type, cutoff, q, rate, (i + 0.5) * rate / 2 / Points, out var mag, out _);
                    power += mag * mag;
                }
                return Math.Sqrt(power / Points / 3);
            }
        }

        /// <summary>value noise 0..1: a smoothstep from one random target to the next, one target a unit of phase</summary>
        sealed class ValueNoise
        {
            readonly Rng _random;
            double _from, _to, _phase;

            public ValueNoise(Rng random)
            {
                _random = random;
                _from = random.next();
                _to = random.next();
            }

            public double Advance(double phase)
            {
                for (_phase += phase; _phase >= 1; _phase -= 1)
                {
                    _from = _to;
                    _to = _random.next();
                }
                double s = _phase * _phase * (3 - 2 * _phase);
                return _from + (_to - _from) * s;
            }
        }
    }
}
