using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Dsp;

namespace SnowboardAnywhere.Game.Audio.Music
{
    /// <summary>
    /// A WebAudio AudioParam's automation: setValueAtTime, linearRampToValueAtTime and exponentialRampToValueAtTime
    /// (each ramp runs from the event before it), read at times that only go forward.
    /// </summary>
    public sealed class Param
    {
        const int SET = 0, LIN = 1, EXP = 2;
        readonly double v0;
        List<(int kind, double t, double v)> ev;
        int k;

        public Param(double value) { v0 = value; }
        public Param Set(double v, double t) => Add(SET, t, v);
        public Param Lin(double v, double t) => Add(LIN, t, v);
        public Param Exp(double v, double t) => Add(EXP, t, v);
        Param Add(int kind, double t, double v) { (ev ??= new List<(int, double, double)>()).Add((kind, t, v)); return this; }

        public double At(double t)
        {
            if (ev == null) return v0;
            while (k < ev.Count && ev[k].t <= t) k++;
            double pv = k == 0 ? v0 : ev[k - 1].v, pt = k == 0 ? t : ev[k - 1].t;
            if (k == ev.Count || ev[k].kind == SET) return pv;
            var e = ev[k];
            double u = (t - pt) / (e.t - pt);
            return e.kind == LIN ? pv + (e.v - pv) * u : pv * Math.Pow(e.v / pv, u);
        }
    }

    /// <summary>an oscillator or the looped noise buffer, from `start` to `stop`, with its own gain</summary>
    public sealed class Src
    {
        public OscType type;
        public bool noise, loop;
        public Param freq = new Param(440), gain = new Param(1);
        /// <summary>cents, plus a sine vibrato of `vibCents` at `vibHz` from the start (TS horn)</summary>
        public double detune, vibCents, vibHz;
        public double start, stop, offset, loopStart;
        internal double ph, pos;
        internal bool on;
    }

    /// <summary>one instrument hit: its sources summed through an optional biquad, a gain envelope, an optional tremolo, to the out or the shaper</summary>
    public sealed class Voice
    {
        public readonly List<Src> srcs = new List<Src>();
        public FilterType? filter;
        public Param ffreq = new Param(350);
        public double q = 1;
        public Param gain = new Param(1);
        /// <summary>TS epiano: the gain times 1 + tremDepth sin(2 pi tremHz (t - start))</summary>
        public double tremDepth, tremHz;
        public bool toShaper;
        internal Biquad bq;
        internal double start, end;
        internal float[] buf = new float[JukeSynth.BLOCK];
    }

    /// <summary>
    /// U-77: the jukebox's WebAudio graph in plain C#: voices (Jukebox's instruments) into the out gain (0.6) or the
    /// tanh shaper, then the out through a DynamicsCompressor (threshold -14 dB, ratio 4, attack 4 ms, release 150 ms).
    /// AudioParams are read at each 16-sample block's ends and interpolated between. Not as Chromium: the shaper is
    /// not oversampled, sawtooth and square are PolyBLEP (Dsp.WebAudio.Osc) where WebAudio plays wavetables, and the
    /// compressor is a soft-knee approximation of Chromium's (no lookahead).
    /// </summary>
    public sealed class JukeSynth
    {
        public const int BLOCK = 16;
        public readonly double sampleRate;
        public const double OUT_GAIN = 0.6;
        /// <summary>the out gain (TS Jukebox.volume, OUT_GAIN until set; the chase's war drums play at 0.5)</summary>
        public double volume = OUT_GAIN;
        readonly float[] curve = new float[512];
        readonly float[] noise;
        readonly List<Voice> voices = new List<Voice>();
        readonly Compressor comp;
        readonly Func<double> random;
        readonly float[] direct = new float[BLOCK], shaped = new float[BLOCK];
        /// <summary>seconds since the synth started: the score's clock</summary>
        public double time;

        /// <param name="compress">the jukebox's DynamicsCompressor on the out; the chase's effects have none</param>
        /// <param name="noiseSeconds">the noise buffer's length: the jukebox's is 1 s, GameAudio's (the chase's) 2 s</param>
        public JukeSynth(double sampleRate, Func<double> random, bool compress = true, double noiseSeconds = 1)
        {
            this.sampleRate = sampleRate;
            this.random = random;
            comp = compress ? new Compressor(sampleRate) : null;
            for (int i = 0; i < 512; i++) { double x = i / 255.5 - 1; curve[i] = (float)(Math.Tanh(x * 3) * 0.8); }
            noise = new float[(int)(sampleRate * noiseSeconds)];
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)(random() * 2 - 1);
        }

        public float[] shaperCurve => curve;

        /// <summary>a noise source as TS starts one: a random loop start in the first half second and a random offset</summary>
        public Src Noise(double t, double stop, bool loop = true, double maxOffset = 0.5)
        {
            var s = new Src { noise = true, loop = loop, start = t, stop = stop };
            if (loop) s.loopStart = random() * 0.5;
            s.offset = random() * maxOffset;
            return s;
        }

        public double Random() => random();

        public void Add(Voice v)
        {
            v.start = double.MaxValue; v.end = 0;
            foreach (var s in v.srcs) { v.start = Math.Min(v.start, s.start); v.end = Math.Max(v.end, s.stop); }
            if (v.filter.HasValue) v.bq = new Biquad(v.filter.Value);
            voices.Add(v);
        }

        public void Clear() => voices.Clear();
        public int voiceCount => voices.Count;

        /// <summary>render `n` mono samples into `o` from `off`</summary>
        public void Render(float[] o, int off, int n)
        {
            double dt = 1 / sampleRate;
            for (int b = 0; b < n; b += BLOCK)
            {
                int len = Math.Min(BLOCK, n - b);
                Array.Clear(direct, 0, len); Array.Clear(shaped, 0, len);
                double t0 = time, t1 = time + len * dt;
                for (int vi = voices.Count - 1; vi >= 0; vi--)
                {
                    var v = voices[vi];
                    if (t0 >= v.end) { voices.RemoveAt(vi); continue; }
                    if (t1 <= v.start) continue;
                    Voice(v, t0, len, dt, v.toShaper ? shaped : direct);
                }
                for (int i = 0; i < len; i++)
                {
                    var x = (float)(volume * (direct[i] + WebAudio.Shape(curve, shaped[i])));
                    o[off + b + i] = comp != null ? comp.Process(x) : x;
                }
                time = t1;
            }
        }

        void Voice(Voice v, double t0, int len, double dt, float[] into)
        {
            var buf = v.buf;
            Array.Clear(buf, 0, len);
            double t1 = t0 + len * dt;
            foreach (var s in v.srcs)
            {
                if (t0 >= s.stop || t1 <= s.start) continue;
                double f0 = s.noise ? 0 : s.freq.At(t0), f1 = s.noise ? 0 : s.freq.At(t1);
                double g0 = s.gain.At(t0), g1 = s.gain.At(t1);
                for (int i = 0; i < len; i++)
                {
                    double t = t0 + i * dt;
                    if (t < s.start || t >= s.stop) continue;
                    double u = (double)i / len, g = g0 + (g1 - g0) * u;
                    if (!s.on) { s.on = true; s.pos = s.offset * sampleRate; }
                    if (s.noise)
                    {
                        int p = (int)s.pos;
                        if (p >= noise.Length) { if (!s.loop) continue; s.pos = p = (int)(s.loopStart * sampleRate) + (p - noise.Length); }
                        buf[i] += (float)(noise[p] * g);
                        s.pos++;
                    }
                    else
                    {
                        double cents = s.detune + (s.vibCents != 0 ? s.vibCents * Math.Sin(2 * Math.PI * s.vibHz * (t - s.start)) : 0);
                        double dph = (f0 + (f1 - f0) * u) * Math.Pow(2, cents / 1200) * dt;
                        buf[i] += (float)(WebAudio.Osc(s.type, s.ph, dph) * g);
                        s.ph += dph; if (s.ph >= 1) s.ph -= Math.Floor(s.ph);
                    }
                }
            }
            if (v.bq != null) v.bq.Set((float)v.ffreq.At(t0 + len * dt / 2), (float)v.q, sampleRate);
            double vg0 = v.gain.At(t0), vg1 = v.gain.At(t1);
            for (int i = 0; i < len; i++)
            {
                float x = v.bq != null ? v.bq.Process(buf[i]) : buf[i];
                double g = vg0 + (vg1 - vg0) * i / len;
                if (v.tremDepth != 0) g *= 1 + v.tremDepth * Math.Sin(2 * Math.PI * v.tremHz * (t0 + i * dt - v.start));
                into[i] += (float)(x * g);
            }
        }

        /// <summary>
        /// DynamicsCompressorNode at the jukebox's settings (knee 30 dB, the default): a soft knee from the threshold,
        /// the gain reduction smoothed with the attack and release, and Chromium's makeup gain (the inverse of the
        /// curve at 0 dBFS, to the power 0.6).
        /// </summary>
        sealed class Compressor
        {
            const double T = -14, K = 30, R = 4;
            readonly double att, rel, makeup;
            double env;

            public Compressor(double sr)
            {
                att = Math.Exp(-1 / (0.004 * sr)); rel = Math.Exp(-1 / (0.15 * sr));
                makeup = Math.Pow(10, -Curve(0) * 0.6 / 20);
            }

            /// <summary>output level (dB) for an input level (dB)</summary>
            static double Curve(double x) =>
                x <= T ? x : x <= T + K ? x + (1 / R - 1) * (x - T) * (x - T) / (2 * K) : T + K / 2 + K / (2 * R) + (x - T - K) / R;

            public float Process(float x)
            {
                double db = 20 * Math.Log10(Math.Abs(x) + 1e-9), red = db - Curve(db);
                env = red + (env - red) * (red > env ? att : rel);
                return (float)(x * Math.Pow(10, -env / 20) * makeup);
            }
        }
    }

    /// <summary>
    /// The music bus low-pass (TS GameAudio.musicFilter): a lowpass biquad at 20 kHz, Q 0.5 (dB, as WebAudio), whose
    /// cutoff Outrun moves (TS setMusicStage: setTargetAtTime with a 0.15 s time constant; resumeMusic opens it to
    /// 20 kHz again). Per channel, over whatever the music source plays. TS's file tracks bypass it (an <audio>
    /// element outside the WebAudio graph); here it is on the whole bus, as TS's comment means it to be.
    /// </summary>
    public sealed class MusicBus
    {
        public const double OPEN = 20000, Q = 0.5, TAU = 0.15;
        public double cutoff = OPEN, target = OPEN;
        readonly double sampleRate;
        Biquad[] ch = new Biquad[0];

        /// <summary>TS applyMusicGain's terms: the volume setting (0 when muted), the pause duck, Outrun's stage gain</summary>
        public double music = 0.5, duck = 1, tension = 1;
        /// <summary>the music bus gain (the mixer's MusicVolume)</summary>
        public double gain => music * duck * tension;

        public MusicBus(double sampleRate) { this.sampleRate = sampleRate; }

        /// <summary>TS setMusicStage (Outrun): a gain 0..1, and the cutoff heads to `lowpass` Hz</summary>
        public void Stage(double gain, double lowpass) { tension = gain; target = lowpass; }

        /// <summary>TS resumeMusic's stage: full gain, the filter open</summary>
        public void Resume() => Stage(1, OPEN);

        /// <summary>filter interleaved samples in place</summary>
        public void Process(float[] data, int channels)
        {
            if (ch.Length != channels) { ch = new Biquad[channels]; for (int c = 0; c < channels; c++) ch[c] = new Biquad(FilterType.lowpass); }
            int frames = data.Length / channels;
            double k = 1 - Math.Exp(-JukeSynth.BLOCK / sampleRate / TAU);
            for (int f0 = 0; f0 < frames; f0 += JukeSynth.BLOCK)
            {
                cutoff += (target - cutoff) * k;
                foreach (var b in ch) b.Set((float)cutoff, (float)Q, sampleRate);
                int end = Math.Min(frames, f0 + JukeSynth.BLOCK);
                for (int f = f0; f < end; f++)
                    for (int c = 0; c < channels; c++) data[f * channels + c] = ch[c].Process(data[f * channels + c]);
            }
        }
    }
}
