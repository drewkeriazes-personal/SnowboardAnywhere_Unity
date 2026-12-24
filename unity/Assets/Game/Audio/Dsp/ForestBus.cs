using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The self bus on the audio thread (ForestMix has the why): the rider's own sounds through a high shelf, then a send
    /// into one convolution with a generated response, its return through a lowpass. The wet gain is applied before the
    /// convolver, not after (the sum is the same, both being linear): a sound made in the open gets no tail even once you
    /// ride into the trees, and in the open the convolver hears exactly 0 and stops (Convolver.Idle). The tail runs at
    /// half the sample rate, since its lowpass never passes more than 6 kHz. The main thread writes `Params` once a frame.
    /// </summary>
    public sealed class ForestBus
    {
        /// <summary>params: on (0 or 1), shelf gain (dB), the tail's lowpass (Hz), wet gain</summary>
        public const int On = 0, ShelfDb = 1, WetHz = 2, WetGain = 3, Count = 4;
        /// <summary>the response: length, silence before it (trunks 3 to 7 m away), T60 and baked low cut (s, s, s, Hz)</summary>
        public const double Length = 0.8, PreDelay = 0.015, T60 = 0.6, LowCut = 200;
        /// <summary>a Butterworth biquad's Q as WebAudio's lowpass and highpass take it (dB)</summary>
        const float Butterworth = -3.0103f;
        /// <summary>the two Qs (dB) of a 4th-order Butterworth lowpass, the half-rate tail's anti-alias filter</summary>
        const float AntiAliasQ1 = -5.3329f, AntiAliasQ2 = 2.3229f;
        const int MaxBlock = 1024;
        /// <summary>the late part's block against the early part's (8 measured cheapest, ForestTests.Cost)</summary>
        const int LateBlocks = 8;

        public readonly float[] Params = new float[Count];
        readonly double _sampleRate;
        readonly Biquad _shelf = new Biquad(FilterType.highshelf);
        readonly Biquad _wetL = new Biquad(FilterType.lowpass), _wetR = new Biquad(FilterType.lowpass);
        readonly Biquad _aa1 = new Biquad(FilterType.lowpass), _aa2 = new Biquad(FilterType.lowpass);
        readonly Convolver _early, _late;
        readonly float[] _send, _lowL, _lowR;
        bool _wasOn;
        /// <summary>which of each pair of samples goes to the half-rate tail; the tail's last two outputs, per side</summary>
        int _phase;
        float _prevL, _prevR, _curL, _curR;

        public ForestBus(double sampleRate, int quantum, Rng rng)
        {
            _sampleRate = sampleRate;
            Params[On] = 1; Params[WetHz] = 6000;
            double half = sampleRate / 2;
            Impulse(half, rng, out var left, out var right);
            int block = Block(half), split = LateBlocks * block;
            // Two uniform partitionings (Gardner 1995's non-uniform partitioning at its simplest): the first `split`
            // samples of the response in short blocks, so the tail starts on time, the rest in blocks 8 times longer,
            // whose latency the first part covers. Each convolver runs a block behind, so its part moves forward a block.
            _early = new Convolver(Slice(left, block, split), Slice(right, block, split), block);
            _late = new Convolver(Slice(left, split, left.Length), Slice(right, split, right.Length), split);
            _aa1.Set((float)(0.4 * sampleRate), AntiAliasQ1, sampleRate); _aa2.Set((float)(0.4 * sampleRate), AntiAliasQ2, sampleRate);
            _send = new float[quantum / 2 + 1]; _lowL = new float[_send.Length]; _lowR = new float[_send.Length];
        }

        static float[] Slice(float[] h, int from, int to)
        {
            var s = new float[Math.Max(0, to - from)];
            Array.Copy(h, from, s, 0, s.Length);
            return s;
        }

        /// <summary>the tail has heard nothing for its whole length, so it costs nothing</summary>
        public bool Idle => _early.Idle && _late.Idle;

        /// <summary>
        /// the early convolver's block at `sampleRate` (the tail's): the largest power of two within the pre-delay (256 at
        /// 22.05 and 24 kHz), so the block it runs behind is part of the pre-delay and the tail still starts at 15 ms
        /// </summary>
        public static int Block(double sampleRate)
        {
            int delay = (int)Math.Round(PreDelay * sampleRate), b = 2;
            while (b * 2 <= delay && b < MaxBlock) b *= 2;
            return b;
        }

        /// <summary>
        /// The response, made once: two channels of decorrelated noise (a mono input comes back wide), PreDelay of silence,
        /// an exponential decay to -60 dB at T60, a LowCut highpass run over it (measured stands ring little below
        /// 200 Hz, Li, Meng and Kang 2022). Not normalized: each channel is scaled to unit energy, so a steady sound's tail
        /// comes back near its own level and the wet gain reads as the tail's level against the dry.
        /// </summary>
        public static void Impulse(double sampleRate, Rng rng, out float[] left, out float[] right)
        {
            int n = (int)Math.Round(Length * sampleRate), delay = (int)Math.Round(PreDelay * sampleRate);
            left = Channel(n, delay, sampleRate, rng);
            right = Channel(n, delay, sampleRate, rng);
        }

        static float[] Channel(int n, int delay, double sampleRate, Rng rng)
        {
            var hp = new Biquad(FilterType.highpass);
            hp.Set((float)LowCut, Butterworth, sampleRate);
            var full = new double[n];
            double decay = Math.Log(1000) / (T60 * sampleRate), energy = 0;
            for (int i = delay; i < n; i++)
            {
                full[i] = hp.Process((float)((rng.next() * 2 - 1) * Math.Exp(-decay * (i - delay))));
                energy += full[i] * full[i];
            }
            double scale = energy > 0 ? 1 / Math.Sqrt(energy) : 0;
            var h = new float[n];
            for (int i = 0; i < n; i++) h[i] = (float)(full[i] * scale);
            return h;
        }

        /// <summary>
        /// One quantum of `n` samples: `self` is the rider's bus, `extra` what other voices send to the tail (their send
        /// already applied); the shelved self and the tail are added into `left` and `right` from 0
        /// </summary>
        public void Process(float[] self, float[] extra, float[] left, float[] right, int n)
        {
            if (Params[On] < 0.5f)
            {
                if (_wasOn) Reset();
                for (int i = 0; i < n; i++) { left[i] += self[i]; right[i] += self[i]; }
                return;
            }
            _wasOn = true;
            _shelf.Set((float)ForestMix.ShelfHz, 0, _sampleRate, Params[ShelfDb]);
            float hz = Params[WetHz], g = Params[WetGain];
            _wetL.Set(hz, Butterworth, _sampleRate); _wetR.Set(hz, Butterworth, _sampleRate);
            int m = 0, ph = _phase;
            for (int i = 0; i < n; i++, ph ^= 1)
            {
                float y = _shelf.Process(self[i]);
                left[i] += y; right[i] += y;
                float s = _aa2.Process(_aa1.Process(g * (y + extra[i])));
                if (ph == 0) _send[m++] = s;
            }
            Array.Clear(_lowL, 0, m); Array.Clear(_lowR, 0, m);
            _early.Process(_send, _lowL, _lowR, 0, m);
            _late.Process(_send, _lowL, _lowR, 0, m);
            bool quiet = Idle && _curL == 0 && _curR == 0 && _prevL == 0 && _prevR == 0;
            // back to the full rate by linear interpolation, half a tail sample late; the wet lowpass takes the images
            for (int i = 0, j = 0; i < n; i++, _phase ^= 1)
            {
                if (_phase == 0) { _prevL = _curL; _prevR = _curR; _curL = _lowL[j]; _curR = _lowR[j]; j++; }
                if (quiet) continue; // past the response's length, by when the lowpasses have rung out
                float l = _phase == 0 ? 0.5f * (_prevL + _curL) : _curL, r = _phase == 0 ? 0.5f * (_prevR + _curR) : _curR;
                left[i] += _wetL.Process(l); right[i] += _wetR.Process(r);
            }
        }

        /// <summary>back to silence: the filters and the tail forget what they heard</summary>
        public void Reset()
        {
            _early.Clear(); _late.Clear();
            _shelf.Clear(); _wetL.Clear(); _wetR.Clear(); _aa1.Clear(); _aa2.Clear();
            _prevL = _prevR = _curL = _curR = 0;
            _wasOn = false;
        }
    }
}
