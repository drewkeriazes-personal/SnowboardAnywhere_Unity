using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// JavaScript number semantics, kept to match the TS game bit for bit where a result must: RNG, hashes and seeded
    /// placement. Everything else uses System.Math. Where they differ: Math.sign keeps 0 and NaN (System.Math.Sign returns
    /// an int and throws on NaN), Math.hypot is V8's Kahan-summed scaled form, Math.round rounds half up, `||` treats 0
    /// and NaN as false, and imul / ToInt32 wrap like JS's 32-bit integer ops.
    /// </summary>
    public static class DetMath
    {
        public static double sign(double x) => x > 0 ? 1 : x < 0 ? -1 : x;

        /// <summary>JS `v || alt` for a number: alt when v is 0 or NaN</summary>
        public static double orElse(double v, double alt) => v == 0 || double.IsNaN(v) ? alt : v;

        /// <summary>
        /// JS Math.round: half rounds up (toward +Infinity), not to even. V8's form (ceil, then step back when that went
        /// more than half up), since floor(x + 0.5) is wrong at 0.49999999999999994 and odd integers past 2^52.
        /// </summary>
        public static double round(double x)
        {
            double r = Math.Ceiling(x);
            return r - 0.5 > x ? r - 1 : r;
        }

        public static int imul(int a, int b) => unchecked(a * b);

        /// <summary>JS ToInt32 (`x | 0`): truncate, wrap modulo 2^32; NaN and infinities are 0</summary>
        public static int toInt32(double x) => unchecked((int)toUint32(x));

        /// <summary>JS ToUint32 (`x >>> 0`)</summary>
        public static uint toUint32(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
            double t = Math.Truncate(x) % 4294967296.0;
            if (t < 0) t += 4294967296.0;
            return (uint)t;
        }

        public static double hypot(double a, double b) => hypot3(Math.Abs(a), Math.Abs(b), 0, 2);
        public static double hypot(double a, double b, double c) => hypot3(Math.Abs(a), Math.Abs(b), Math.Abs(c), 3);

        /// <summary>V8's MathHypot (builtins/math.tq): scale by the largest, Kahan-sum the squares</summary>
        static double hypot3(double a, double b, double c, int count)
        {
            if (double.IsInfinity(a) || double.IsInfinity(b) || double.IsInfinity(c)) return double.PositiveInfinity;
            if (double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(c)) return double.NaN;
            double max = Math.Max(a, Math.Max(b, c));
            if (max == 0) return 0;
            double sum = 0, comp = 0;
            for (int i = 0; i < count; i++)
            {
                double n = (i == 0 ? a : i == 1 ? b : c) / max;
                double summand = n * n - comp, pre = sum + summand;
                comp = (pre - sum) - summand;
                sum = pre;
            }
            return Math.Sqrt(sum) * max;
        }
    }
}
