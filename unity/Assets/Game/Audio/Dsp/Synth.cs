using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The TS GameAudio node graph (audio/Audio.ts start()) as plain C#, rendered a 128-sample render quantum at a time
    /// as WebAudio does: one 2 s white-noise buffer that every continuous layer reads at the same position (TS starts
    /// them all at once on the same buffer), each layer a biquad and a gain; the three rock scrapes, a click train at a
    /// playback rate through resonant bands into a tanh shaper; the stone scrape under them; the powder rumble (triangle)
    /// and the lift hum (sawtooth through a low-pass). The main thread writes `p` (the AudioParam values, float as WebAudio keeps them)
    /// and queues one-shot voices; the audio thread calls Render. Output is the sfx bus before its volume, which the
    /// Audio Mixer's SFX group applies. Beyond TS, the rider's own sounds (every layer but the wind, the
    /// scrapes, the stone, the rumble, and the one-shots not routed past) go through the self bus, `forest`; the wind,
    /// the lift hum and routed one-shots go straight out. With the forest off left and right are TS's mono mix.
    /// </summary>
    public sealed class Synth
    {
        /// <summary>the continuous noise layers, in the order of the param block</summary>
        public enum L { flowGroom, flowPow, flowHard, flowCrust, carveToe, carveHeel, skidL, windLo, windHi, rockBody, breath }
        public const int LAYERS = 11, SCRAPES = 3;
        /// <summary>param block: layer gains, layer frequencies, scrape gains (rockGrind, rockDrag, rockSkid), scrape playback rates, rumble gain and frequency, lift gain</summary>
        public const int GAIN = 0, FREQ = LAYERS, SGAIN = 2 * LAYERS, SRATE = SGAIN + SCRAPES, RUMBLE = SRATE + SCRAPES, RUMBLE_F = RUMBLE + 1, LIFT = RUMBLE + 2, PARAMS = LIFT + 1;
        public const int GRIND = 0, DRAG = 1, SKID = 2;
        const int QUANTUM = 128;
        const float ROCK_QUIET = 1e-3f;
        /// <summary>the lift hum's gain while seated on a lift</summary>
        public const float LIFT_HUM = 0.08f;
        /// <summary>the layers off the self bus: the wind at the ears is not the rider's sound</summary>
        static readonly bool[] Past = { false, false, false, false, false, false, false, true, true, false, false };

        static readonly (FilterType type, float f, float q)[] LayerDefs =
        {
            (FilterType.bandpass, 2200, 0.8f), (FilterType.lowpass, 400, 0.5f), (FilterType.highpass, 3500, 0.7f), (FilterType.bandpass, 1200, 2.5f),
            (FilterType.bandpass, 3000, 1.6f), (FilterType.bandpass, 1900, 1.6f), (FilterType.bandpass, 5200, 1.2f), (FilterType.lowpass, 300, 0.5f),
            (FilterType.bandpass, 2400, 6), (FilterType.lowpass, 160, 0.7f), (FilterType.bandpass, 750, 0.8f),
        };

        public readonly double sampleRate;
        public readonly float[] p = new float[PARAMS];
        public readonly float[] noise;
        readonly Biquad[] layers = new Biquad[LAYERS];
        readonly Scrape[] scrapes = new Scrape[SCRAPES];
        /// <summary>the board sliding on stone, not in TS; its params are `stone.Params`, outside the TS param block</summary>
        public readonly StoneScrape stone;
        /// <summary>which rock the board is on, voicing the stone scrape and the gravel's ring</summary>
        public readonly RockCharacter rock;
        /// <summary>the self bus: its shelf and the forest tail; its params are `forest.Params`</summary>
        public readonly ForestBus forest;
        /// <summary>the board's recorded sounds and the wind; null plays the layers above alone, as TS does</summary>
        public readonly BoardVoice board;
        /// <summary>
        /// the audio thread's own random source for what TS doesn't have (the scrapes' jumps and drift, the stone scrape),
        /// so `random` is drawn exactly as TS draws it; seeded, so a render replays
        /// </summary>
        readonly Rng grit = new Rng(0x5c3a7e);
        readonly Biquad liftLp = new Biquad(FilterType.lowpass);
        readonly ConcurrentQueue<Voice> incoming = new ConcurrentQueue<Voice>();
        readonly List<Voice> voices = new List<Voice>();
        readonly float[] q = new float[PARAMS];
        readonly float[] self = new float[QUANTUM], send = new float[QUANTUM], left = new float[QUANTUM], right = new float[QUANTUM];
        int noisePos;
        double rumblePh, liftPh;
        volatile int _faults;
        /// <summary>quanta with a param or a sample that was not finite; anything but 0 is a bug in a sound (any thread)</summary>
        public int Faults => _faults;

        /// <summary>builds the buffers drawing `random` in TS's order: the noise, the fine and coarse click trains, then each scrape's start offset</summary>
        public Synth(double sampleRate, Func<double> random, BoardVoice board = null)
        {
            this.board = board;
            this.sampleRate = sampleRate;
            int n = (int)(sampleRate * 2);
            noise = new float[n];
            for (int i = 0; i < n; i++) noise[i] = (float)(random() * 2 - 1);
            var fine = ClickTrain(450, 4, n, random); var coarse = ClickTrain(260, 6, n, random);
            // TS builds rockDrag, then rockGrind, then rockSkid
            scrapes[DRAG] = new Scrape(coarse, new[] { (300f, 5f, 2.2f), (700f, 5f, 2.0f), (1400f, 5f, 1.3f), (2600f, 4f, 0.5f) }, 1.6,
                random() * 1.9 * sampleRate, sampleRate, grit);
            scrapes[GRIND] = new Scrape(fine, new[] { (1180f, 12f, 2.6f), (2270f, 14f, 2.0f), (3300f, 12f, 1.0f) }, 1.8,
                random() * 1.9 * sampleRate, sampleRate, grit);
            scrapes[SKID] = new Scrape(fine, new[] { (600f, 4f, 1.8f), (1300f, 5f, 1.6f), (2400f, 5f, 1.0f) }, 2.2,
                random() * 1.9 * sampleRate, sampleRate, grit);
            stone = new StoneScrape(sampleRate, grit);
            rock = new RockCharacter(grit);
            forest = new ForestBus(sampleRate, QUANTUM, new Rng(0x0f0e57));
            for (int i = 0; i < LAYERS; i++) { layers[i] = new Biquad(LayerDefs[i].type); p[FREQ + i] = LayerDefs[i].f; }
            for (int i = 0; i < SCRAPES; i++) p[SRATE + i] = 1;
            p[RUMBLE_F] = 42;
        }

        /// <summary>
        /// FEAT-328: `perSec` sparse clicks a second (exponential gaps) with heavy-tailed sizes, each a linear decay up to
        /// `maxLen` samples, summed into a float buffer as TS's Float32Array.
        /// </summary>
        public static float[] ClickTrain(double perSec, int maxLen, int n, Func<double> random)
        {
            var c = new float[n];
            double sr = n / 2.0;
            for (int t = 0; t < n;)
            {
                t += (int)Math.Max(1, Math.Round(-Math.Log(1 - random()) * sr / perSec, MidpointRounding.AwayFromZero));
                if (t >= n) break;
                double a = Math.Pow(random(), 3) * (random() < 0.5 ? -1 : 1);
                int len = 1 + (int)Math.Floor(random() * maxLen);
                for (int k = 0; k < len && t + k < n; k++) c[t + k] = (float)(c[t + k] + a * (1 - (double)k / len));
            }
            return c;
        }

        /// <summary>start a one-shot at the next sample rendered (any thread)</summary>
        public void Play(Voice v) => incoming.Enqueue(v);

        /// <summary>render `count` stereo samples into `outLeft` and `outRight` from `offset` (the audio thread)</summary>
        public void Render(float[] outLeft, float[] outRight, int offset, int count)
        {
            while (incoming.TryDequeue(out var v)) { v.Begin(this); voices.Add(v); }
            int end = offset + count;
            for (int i = offset; i < end;)
            {
                int qn = Math.Min(QUANTUM, end - i);
                Quantum(qn);
                Array.Copy(left, 0, outLeft, i, qn);
                Array.Copy(right, 0, outRight, i, qn);
                i += qn;
            }
        }

        void Quantum(int n)
        {
            int bad = WebAudio.TakeParams(p, q); // k-rate: the values as they stood at the quantum's start
            for (int i = 0; i < LAYERS; i++) layers[i].Set(q[FREQ + i], LayerDefs[i].q, sampleRate);
            // the gains ease out exponentially and never reach 0, so quiet is below a level nobody hears
            bool rocky = stone.Params[StoneScrape.Gain] > ROCK_QUIET;
            for (int i = 0; i < SCRAPES; i++) rocky |= q[SGAIN + i] > ROCK_QUIET;
            rock.Quantum(rocky, n / sampleRate);
            for (int i = 0; i < SCRAPES; i++) scrapes[i].Glide(rock.Ring);
            bad += stone.Quantum(rock);
            if (bad > 0) _faults++;
            liftLp.Set(180, 1, sampleRate);
            double dRumble = q[RUMBLE_F] / sampleRate, dLift = 55 / sampleRate;
            int len = noise.Length;
            for (int s = 0; s < n; s++)
            {
                float x = noise[noisePos], mine = 0, past = 0;
                if (++noisePos >= len) noisePos = 0;
                for (int i = 0; i < LAYERS; i++)
                {
                    float y = layers[i].Process(x) * q[GAIN + i]; // run every filter so its state follows the noise even while silent
                    if (Past[i]) past += y; else mine += y;
                }
                for (int i = 0; i < SCRAPES; i++) mine += scrapes[i].Next(q[SRATE + i]) * q[SGAIN + i];
                mine += stone.Next();
                mine += WebAudio.Osc(OscType.triangle, rumblePh, dRumble) * q[RUMBLE];
                rumblePh += dRumble; if (rumblePh >= 1) rumblePh -= 1;
                past += liftLp.Process(WebAudio.Osc(OscType.sawtooth, liftPh, dLift)) * q[LIFT];
                liftPh += dLift; if (liftPh >= 1) liftPh -= 1;
                self[s] = mine; left[s] = right[s] = past; send[s] = 0;
            }
            for (int v = voices.Count - 1; v >= 0; v--)
                if (!voices[v].Mix(self, left, right, send, n)) voices.RemoveAt(v);
            if (board != null && board.Quantum(self, left, right, n) > 0) _faults++;
            board?.Lift.Quantum(q[LIFT] / LIFT_HUM, left, right, n);
            forest.Process(self, send, left, right, n);
            if (!Finite(n)) Silence(n);
        }

        bool Finite(int n)
        {
            float sum = 0; // 0 * x is NaN when x is NaN or infinite
            for (int i = 0; i < n; i++) sum += 0 * left[i] + 0 * right[i];
            return sum == 0;
        }

        /// <summary>
        /// A NaN out of here would silence the music too (they share the mixer's Master), and one left in a filter would
        /// never ring out: drop the quantum and clear the filters.
        /// </summary>
        void Silence(int n)
        {
            Array.Clear(left, 0, n); Array.Clear(right, 0, n);
            foreach (var layer in layers) layer.Clear();
            forest.Reset();
            board?.Clear();
            _faults++;
        }

        /// <summary>
        /// A click train at a playback rate (linear between samples), through resonant bands summed into a tanh shaper.
        /// TS loops its 2 s buffer as is, which repeats audibly at a steady speed and rings at the same pitch; here the
        /// read jumps to a fresh spot every 60 to 240 ms of buffer (a 6 ms equal-power crossfade, the clicks being
        /// uncorrelated), and each jump retunes the bands by up to 12 % as the board moves onto a new patch of rock.
        /// </summary>
        sealed class Scrape
        {
            const double GRAIN_MIN = 0.06, GRAIN_SPAN = 0.18, FADE = 0.006, DRIFT = 0.12;
            readonly float[] clicks, curve;
            readonly (float f, float q, float g)[] modes;
            readonly Biquad[] bands;
            readonly double sampleRate;
            readonly Rng grit;
            readonly int fadeLen;
            double pos, fadePos, grainLeft, tune = 1, tuneTarget = 1;
            int fadeLeft;

            public Scrape(float[] clicks, (float f, float q, float g)[] modes, double drive, double offset, double sampleRate, Rng grit)
            {
                this.clicks = clicks; this.modes = modes; this.sampleRate = sampleRate; this.grit = grit;
                pos = offset;
                fadeLen = (int)(FADE * sampleRate);
                grainLeft = Grain();
                curve = WebAudio.TanhCurve(drive);
                bands = new Biquad[modes.Length];
                for (int i = 0; i < modes.Length; i++) bands[i] = new Biquad(FilterType.bandpass);
                Glide(1);
            }

            double Grain() => (GRAIN_MIN + GRAIN_SPAN * grit.next()) * sampleRate;

            /// <summary>
            /// once a render quantum: the bands a tenth of the way to this patch's tuning (about 25 ms at 48 kHz), times
            /// the rock's ring
            /// </summary>
            public void Glide(double ring)
            {
                tune += (tuneTarget - tune) * 0.1;
                for (int i = 0; i < bands.Length; i++) bands[i].Set((float)(modes[i].f * tune * ring), modes[i].q, sampleRate);
            }

            float Read(ref double at, float rate)
            {
                int n = clicks.Length, k = (int)at;
                double f = at - k;
                float x = (float)((1 - f) * clicks[k] + f * clicks[k + 1 < n ? k + 1 : 0]);
                at += rate; if (at >= n) at -= n;
                return x;
            }

            public float Next(float rate)
            {
                float x = Read(ref pos, rate);
                if (fadeLeft > 0)
                {
                    double a = (1 - (double)fadeLeft / fadeLen) * Math.PI / 2;
                    x = (float)(x * Math.Sin(a) + Read(ref fadePos, rate) * Math.Cos(a));
                    fadeLeft--;
                }
                grainLeft -= rate;
                if (grainLeft <= 0)
                {
                    fadePos = pos; fadeLeft = fadeLen;
                    pos = grit.next() * clicks.Length;
                    grainLeft = Grain();
                    tuneTarget = 1 + DRIFT * (2 * grit.next() - 1);
                }
                float sum = 0;
                for (int i = 0; i < bands.Length; i++) sum += bands[i].Process(x) * modes[i].g;
                return WebAudio.Shape(curve, sum);
            }
        }
    }

    /// <summary>
    /// A one-shot: TS GameAudio.burst (the noise buffer from a random offset, looping back to a random loop start,
    /// through a filter that glides exponentially from `freq` to `sweep`) or tone (an oscillator gliding to `glide`),
    /// with the gain held at `gain` and ramped exponentially to 0.001 over `dur`, then stopped. `freq` here is after
    /// the +/- 8 % jitter; `arg` keeps the frequency TS passed, for the parity tests. A voice is the rider's (on the self
    /// bus) unless `self` is false: then it goes out past the bus at `pan`, sending `send` of itself to the forest tail.
    /// </summary>
    public sealed class Voice
    {
        public bool tone;
        public FilterType filter;
        public OscType osc;
        /// <summary>`sweep` is the glide's end (a burst's filter, a tone's pitch), 0 for none</summary>
        public double arg, freq, dur, gain, q, sweep, offset, loopStart;
        /// <summary>the frame it was played on (RideAudio's frame count), for the parity tests</summary>
        public int frame;
        /// <summary>On the self bus; off it, the pan (-1 left .. 1 right) and the share sent to the tail</summary>
        public bool self = true;
        public double pan, send;
        /// <summary>a recording to play in place of noise, through `filter` at `freq`; null for the synthesized voices</summary>
        public Take take;
        /// <summary>the recording's speed, 1 as recorded</summary>
        public double rate = 1;
        /// <summary>s: a recording's fade out at its end, and when it is cut</summary>
        const double TakeFade = 0.02;
        volatile bool _cut;

        /// <summary>a recording as a one-shot, whole, through a lowpass at <paramref name="corner"/> Hz</summary>
        public static Voice Of(Take take, double gain, double rate, double corner) => new Voice
        {
            take = take, rate = rate, gain = gain, filter = FilterType.lowpass, arg = corner, freq = corner, dur = take.Seconds / rate,
        };

        /// <summary>fade a recording out now (any thread)</summary>
        public void Cut() => _cut = true;

        Biquad bq;
        float[] noise;
        double sr, t, pos, phase;
        int samples;
        float gainL = 1, gainR = 1;

        internal void Begin(Synth s)
        {
            sr = s.sampleRate; samples = (int)Math.Round(dur * sr);
            noise = s.noise;
            pos = offset * sr;
            if (!tone) bq = new Biquad(filter);
            if (pan != 0) Pan(pan, out gainL, out gainR);
        }

        /// <summary>
        /// equal power, as WebAudio's StereoPannerNode pans a mono input, but with the centre at 1 on each side, so a
        /// centred voice is as loud as an unpanned one and a hard pan is 3 dB up on its side
        /// </summary>
        public static void Pan(double pan, out float left, out float right)
        {
            double a = (Math.Max(-1, Math.Min(1, pan)) + 1) * Math.PI / 4;
            left = (float)(Math.Sqrt(2) * Math.Cos(a)); right = (float)(Math.Sqrt(2) * Math.Sin(a));
        }

        /// <summary>add this voice into `n` samples from 0 of the self bus, or of left, right and the tail send; false once stopped</summary>
        internal bool Mix(float[] selfBus, float[] left, float[] right, float[] tailSend, int n)
        {
            if (take != null) return MixTake(selfBus, left, right, tailSend, n);
            int len = noise.Length;
            double ls = loopStart * sr;
            for (int i = 0; i < n; i++, t++)
            {
                if (t >= samples) return false;
                double time = t / sr, g = WebAudio.ExpRamp(gain, 0.001, time, dur);
                double f = sweep > 0 ? WebAudio.ExpRamp(freq, tone ? sweep : Math.Max(30, sweep), time, dur) : freq;
                float x;
                if (tone)
                {
                    double d = f / sr;
                    x = WebAudio.Osc(osc, phase, d);
                    phase += d; phase -= Math.Floor(phase);
                }
                else
                {
                    if (((int)t & 15) == 0) bq.Set((float)f, (float)q, sr); // the glide, every 16 samples
                    int k = (int)pos; double fr = pos - k;
                    x = bq.Process((float)((1 - fr) * noise[k] + fr * noise[k + 1 < len ? k + 1 : (int)ls]));
                    pos += 1; if (pos >= len) pos = ls + (pos - len);
                }
                Add((float)(x * g), i, selfBus, left, right, tailSend);
            }
            return true;
        }

        void Add(float y, int i, float[] selfBus, float[] left, float[] right, float[] tailSend)
        {
            if (self) { selfBus[i] += y; return; }
            left[i] += y * gainL; right[i] += y * gainR;
            tailSend[i] += (float)(y * send);
        }

        bool MixTake(float[] selfBus, float[] left, float[] right, float[] tailSend, int n)
        {
            if (_cut) samples = (int)Math.Min(samples, t + TakeFade * sr);
            _cut = false;
            double step = take.Rate / sr * rate;
            bq.Set((float)freq, (float)q, sr);
            for (int i = 0; i < n; i++, t++, pos += step)
            {
                if (t >= samples || pos >= take.Samples.Length) return false;
                double end = Math.Min(1, (samples - t) / (TakeFade * sr));
                Add((float)(bq.Process(take.Read(pos)) * gain * end), i, selfBus, left, right, tailSend);
            }
            return true;
        }
    }
}
