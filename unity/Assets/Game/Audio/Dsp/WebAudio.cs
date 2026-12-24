using System;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    public enum FilterType { lowpass, highpass, bandpass, highshelf }
    public enum OscType { sine, triangle, sawtooth, square }

    /// <summary>
    /// A WebAudio BiquadFilterNode (the Audio EQ Cookbook as the WebAudio spec words it): for lowpass and highpass Q
    /// is in dB (alpha = sin w0 / (2 * 10^(Q/20))), for bandpass it is the plain Q; highshelf ignores Q (slope 1) and
    /// takes a gain in dB. Direct form I in double.
    /// </summary>
    public sealed class Biquad
    {
        public FilterType type;
        double b0, b1, b2, a1, a2, x1, x2, y1, y2;
        float lastF = -1, lastQ = -1, lastDb = float.NaN;

        public Biquad(FilterType type) { this.type = type; }

        /// <summary>recompute the coefficients when f, Q or the shelf's gain (dB) changed since the last call</summary>
        public void Set(float f, float q, double sampleRate, float gainDb = 0)
        {
            if (f == lastF && q == lastQ && gainDb == lastDb) return;
            lastF = f; lastQ = q; lastDb = gainDb;
            Coefficients(type, f, q, sampleRate, out b0, out b1, out b2, out a1, out a2, gainDb);
        }

        /// <summary>back to silence, as a new node starts</summary>
        public void Clear() => x1 = x2 = y1 = y2 = 0;

        /// <summary>normalized coefficients (a0 = 1), as the WebAudio spec computes them</summary>
        public static void Coefficients(FilterType type, double f, double q, double sampleRate, out double b0, out double b1, out double b2,
            out double a1, out double a2, double gainDb = 0)
        {
            double nyq = sampleRate / 2, w0 = 2 * Math.PI * Math.Max(0, Math.Min(nyq, f)) / sampleRate, cw = Math.Cos(w0), sw = Math.Sin(w0);
            if (type == FilterType.highshelf)
            {
                Shelf(gainDb, cw, sw, out b0, out b1, out b2, out a1, out a2);
                return;
            }
            double alpha = type == FilterType.bandpass ? sw / (2 * q) : sw / (2 * Math.Pow(10, q / 20));
            double a0 = 1 + alpha;
            if (type == FilterType.lowpass) { b0 = (1 - cw) / 2; b1 = 1 - cw; b2 = b0; }
            else if (type == FilterType.highpass) { b0 = (1 + cw) / 2; b1 = -(1 + cw); b2 = b0; }
            else { b0 = alpha; b1 = 0; b2 = -alpha; }
            b0 /= a0; b1 /= a0; b2 /= a0; a1 = -2 * cw / a0; a2 = (1 - alpha) / a0;
        }

        /// <summary>the spec's highshelf: A = 10^(dB/40), slope S = 1, so alpha = sin w0 / 2 * sqrt 2</summary>
        static void Shelf(double gainDb, double cw, double sw, out double b0, out double b1, out double b2, out double a1, out double a2)
        {
            double A = Math.Pow(10, gainDb / 40), alpha = sw / 2 * Math.Sqrt(2), k = 2 * Math.Sqrt(A) * alpha;
            double a0 = (A + 1) - (A - 1) * cw + k;
            b0 = A * ((A + 1) + (A - 1) * cw + k) / a0;
            b1 = -2 * A * ((A - 1) + (A + 1) * cw) / a0;
            b2 = A * ((A + 1) + (A - 1) * cw - k) / a0;
            a1 = 2 * ((A - 1) - (A + 1) * cw) / a0;
            a2 = ((A + 1) - (A - 1) * cw - k) / a0;
        }

        /// <summary>|H| and phase at `f` Hz, as BiquadFilterNode.getFrequencyResponse returns them</summary>
        public static void Response(FilterType type, double f0, double q, double sampleRate, double f, out double mag, out double phase,
            double gainDb = 0)
        {
            Coefficients(type, f0, q, sampleRate, out var b0, out var b1, out var b2, out var a1, out var a2, gainDb);
            double w = 2 * Math.PI * f / sampleRate, c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
            double nr = b0 + b1 * c1 + b2 * c2, ni = -(b1 * s1 + b2 * s2), dr = 1 + a1 * c1 + a2 * c2, di = -(a1 * s1 + a2 * s2);
            double d = dr * dr + di * di;
            double re = (nr * dr + ni * di) / d, im = (ni * dr - nr * di) / d;
            mag = Math.Sqrt(re * re + im * im); phase = Math.Atan2(im, re);
        }

        public float Process(float x)
        {
            double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return (float)y;
        }
    }

    public static class WebAudio
    {
        /// <summary>
        /// copy a param block for a render quantum; a value that is not finite is put back to the last good one in both,
        /// since the next frame eases on from it. Returns how many were bad.
        /// </summary>
        public static int TakeParams(float[] from, float[] good)
        {
            int bad = 0;
            for (int i = 0; i < good.Length; i++)
            {
                float x = from[i];
                if (float.IsNaN(x) || float.IsInfinity(x)) { from[i] = good[i]; bad++; }
                else good[i] = x;
            }
            return bad;
        }

        /// <summary>WaveShaperNode with no oversampling: the curve read at (N - 1) / 2 * (x + 1), linear between points, held at the ends</summary>
        public static float Shape(float[] curve, float x)
        {
            int n = curve.Length;
            double v = (n - 1) / 2.0 * (x + 1);
            if (v <= 0) return curve[0];
            if (v >= n - 1) return curve[n - 1];
            int k = (int)v; double f = v - k;
            return (float)((1 - f) * curve[k] + f * curve[k + 1]);
        }

        /// <summary>the scrape curves: tanh(drive x) / tanh(drive) over 1024 points</summary>
        public static float[] TanhCurve(double drive)
        {
            var c = new float[1024];
            for (int i = 0; i < c.Length; i++) { double x = (double)i / (c.Length - 1) * 2 - 1; c[i] = (float)(Math.Tanh(drive * x) / Math.Tanh(drive)); }
            return c;
        }

        /// <summary>
        /// exponentialRampToValueAtTime from v0 to v1 over `dur` seconds, at `t` seconds in. As the Web Audio spec has it,
        /// ends of opposite sign or a start of 0 hold v0 until the end (the power would be NaN).
        /// </summary>
        public static double ExpRamp(double v0, double v1, double t, double dur) =>
            t >= dur ? v1 : v0 * v1 > 0 ? v0 * Math.Pow(v1 / v0, t / dur) : v0;

        /// <summary>
        /// One oscillator sample at phase `ph` (cycles, 0..1) moving `dph` cycles a sample. Sine and triangle are exact;
        /// sawtooth and square take a PolyBLEP at each jump so they alias little, where WebAudio plays band-limited
        /// wavetables. All four start where WebAudio's start: sine, triangle and sawtooth at 0 going up, square at +1.
        /// Sawtooth and square are scaled by BANDLIMITED: WebAudio normalizes each wavetable to a peak of 1, and the
        /// Gibbs overshoot of its band-limited jumps (about 18 %) brings the plateaus down by that much.
        /// </summary>
        /// <summary>the level of WebAudio's normalized sawtooth and square against the naive +/-1 wave (measured in Chromium)</summary>
        public const double BANDLIMITED = 1 / 1.1777;

        public static float Osc(OscType type, double ph, double dph)
        {
            switch (type)
            {
                case OscType.sine: return (float)Math.Sin(2 * Math.PI * ph);
                case OscType.triangle: return (float)(ph < 0.25 ? 4 * ph : ph < 0.75 ? 2 - 4 * ph : 4 * ph - 4);
                case OscType.sawtooth:
                {
                    double p = ph + 0.5; if (p >= 1) p -= 1;
                    return (float)((2 * p - 1 - Blep(p, dph)) * BANDLIMITED);
                }
                default:
                {
                    double p2 = ph + 0.5; if (p2 >= 1) p2 -= 1;
                    return (float)(((ph < 0.5 ? 1 : -1) + Blep(ph, dph) - Blep(p2, dph)) * BANDLIMITED);
                }
            }
        }

        static double Blep(double t, double dt)
        {
            if (dt <= 0) return 0;
            if (t < dt) { t /= dt; return t + t - t * t - 1; }
            if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
            return 0;
        }
    }
}
