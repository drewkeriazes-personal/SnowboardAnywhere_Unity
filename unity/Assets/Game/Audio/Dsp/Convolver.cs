using System;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// A mono input convolved with a stereo impulse response, as uniformly partitioned overlap-save convolution (a
    /// frequency-domain delay line; Wefers, Partitioned convolution algorithms for real-time auralization, 2015). The two
    /// channels go in as one complex response hL + i hR, so one forward and one inverse FFT a block give both sides (the
    /// real and imaginary parts). The output runs one block behind the input; a caller that wants none drops a block's
    /// worth of leading zeros from its response. Once the input has been silent for the response's length the output is
    /// exactly 0 and the transforms stop until a sound comes. Nothing is allocated after construction (the audio thread).
    /// </summary>
    public sealed class Convolver
    {
        readonly int _block, _size, _parts;
        readonly Fft _fft;
        readonly float[][] _irRe, _irIm, _histRe, _histIm;
        readonly float[] _accRe, _accIm, _prev, _outL, _outR, _inBlock;
        int _head, _fill;
        long _quiet;
        readonly long _drain;

        /// <param name="left">the left channel of the response</param>
        /// <param name="right">the right channel, the same length</param>
        /// <param name="block">samples a block, a power of two</param>
        public Convolver(float[] left, float[] right, int block)
        {
            if (left.Length != right.Length) throw new ArgumentException("the channels differ in length");
            if (block < 2 || (block & (block - 1)) != 0) throw new ArgumentException("block must be a power of two");
            _block = block;
            _size = 2 * _block;
            _parts = Math.Max(1, (left.Length + _block - 1) / _block);
            _fft = new Fft(_size);
            _irRe = new float[_parts][]; _irIm = new float[_parts][]; _histRe = new float[_parts][]; _histIm = new float[_parts][];
            for (int p = 0; p < _parts; p++)
            {
                _irRe[p] = new float[_size]; _irIm[p] = new float[_size]; _histRe[p] = new float[_size]; _histIm[p] = new float[_size];
                for (int k = 0; k < _block && p * _block + k < left.Length; k++)
                {
                    _irRe[p][k] = left[p * _block + k];
                    _irIm[p][k] = right[p * _block + k];
                }
                _fft.Forward(_irRe[p], _irIm[p]);
            }
            _accRe = new float[_size]; _accIm = new float[_size];
            _prev = new float[_block]; _inBlock = new float[_block]; _outL = new float[_block]; _outR = new float[_block];
            _drain = (long)(_parts + 1) * _block;
            _quiet = _drain;
        }

        /// <summary>samples the output runs behind the input</summary>
        public int Latency => _block;

        /// <summary>true while the input has been silent long enough that the transforms are skipped</summary>
        public bool Idle => _quiet >= _drain;

        /// <summary>drop everything heard so far</summary>
        public void Clear()
        {
            for (int p = 0; p < _parts; p++) { Array.Clear(_histRe[p], 0, _size); Array.Clear(_histIm[p], 0, _size); }
            Array.Clear(_prev, 0, _block); Array.Clear(_inBlock, 0, _block); Array.Clear(_outL, 0, _block); Array.Clear(_outR, 0, _block);
            _fill = 0;
            _quiet = _drain;
        }

        /// <summary>convolve `n` samples of `input` from 0, adding the result into `left` and `right` from `at`</summary>
        public void Process(float[] input, float[] left, float[] right, int at, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float x = input[i];
                _inBlock[_fill] = x;
                left[at + i] += _outL[_fill];
                right[at + i] += _outR[_fill];
                if (x != 0) _quiet = 0; else _quiet++;
                if (++_fill == _block) { Block(); _fill = 0; }
            }
        }

        void Block()
        {
            if (Idle)
            {
                // every window in the history was silent, so its spectra are exactly 0 and so is the next output block
                Array.Clear(_outL, 0, _block); Array.Clear(_outR, 0, _block);
                Array.Copy(_inBlock, _prev, _block);
                return;
            }
            _head = _head + 1 == _parts ? 0 : _head + 1;
            float[] xr = _histRe[_head], xi = _histIm[_head];
            Array.Copy(_prev, 0, xr, 0, _block);
            Array.Copy(_inBlock, 0, xr, _block, _block);
            Array.Clear(xi, 0, _size);
            Array.Copy(_inBlock, _prev, _block);
            _fft.Forward(xr, xi);
            Array.Clear(_accRe, 0, _size); Array.Clear(_accIm, 0, _size);
            for (int p = 0, h = _head; p < _parts; p++, h = h == 0 ? _parts - 1 : h - 1)
            {
                float[] ar = _histRe[h], ai = _histIm[h], br = _irRe[p], bi = _irIm[p];
                for (int k = 0; k < _size; k++)
                {
                    float r = ar[k], m = ai[k], s = br[k], t = bi[k];
                    _accRe[k] += r * s - m * t;
                    _accIm[k] += r * t + m * s;
                }
            }
            _fft.Inverse(_accRe, _accIm);
            Array.Copy(_accRe, _block, _outL, 0, _block);
            Array.Copy(_accIm, _block, _outR, 0, _block);
        }
    }

    /// <summary>An in-place iterative radix-2 complex FFT of a fixed power-of-two size, its tables made once.</summary>
    public sealed class Fft
    {
        readonly int _n;
        readonly int[] _rev;
        readonly float[] _cos, _sin;

        public Fft(int n)
        {
            _n = n;
            _rev = new int[_n];
            int bits = 0;
            while (1 << bits < _n) bits++;
            for (int i = 0; i < _n; i++)
            {
                int r = 0;
                for (int b = 0; b < bits; b++) if ((i & (1 << b)) != 0) r |= 1 << (bits - 1 - b);
                _rev[i] = r;
            }
            _cos = new float[_n / 2]; _sin = new float[_n / 2];
            for (int i = 0; i < _n / 2; i++)
            {
                _cos[i] = (float)Math.Cos(2 * Math.PI * i / _n);
                _sin[i] = (float)Math.Sin(2 * Math.PI * i / _n);
            }
        }

        /// <summary>X[k] = sum x[j] e^(-2 pi i j k / n)</summary>
        public void Forward(float[] re, float[] im) => Run(re, im, -1);

        /// <summary>the inverse, scaled by 1 / n so Inverse(Forward(x)) is x</summary>
        public void Inverse(float[] re, float[] im)
        {
            Run(re, im, 1);
            float s = 1f / _n;
            for (int i = 0; i < _n; i++) { re[i] *= s; im[i] *= s; }
        }

        void Run(float[] re, float[] im, int sign)
        {
            for (int i = 0; i < _n; i++)
            {
                int j = _rev[i];
                if (j <= i) continue;
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
            for (int len = 2; len <= _n; len <<= 1)
            {
                int half = len >> 1, step = _n / len;
                for (int start = 0; start < _n; start += len)
                    for (int k = 0, w = 0; k < half; k++, w += step)
                    {
                        float c = _cos[w], s = sign * _sin[w];
                        int a = start + k, b = a + half;
                        float tr = re[b] * c - im[b] * s, ti = re[b] * s + im[b] * c;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                    }
            }
        }
    }
}
