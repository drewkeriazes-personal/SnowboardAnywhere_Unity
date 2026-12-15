using System;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// Mathf's float rules without UnityEngine (UnityCsReference Runtime/Export/Math/Mathf.cs), for math that must give
    /// Unity's bits in dotnet. Min, Max and Clamp differ from System.Math on NaN and -0: Mathf.Min(NaN, 1) is 1. Sin and
    /// the rest take and return float like Mathf's, because the rounding of the argument is part of the result: Unity's
    /// Mono evaluates a float expression such as t * 1.7f in double and rounds it only where it is stored or passed, so
    /// (float)Math.Sin(t * 1.7f) differs between Mono and .NET where Sin(t * 1.7f) does not. For the same reason a float
    /// formula of more than one operation is written in double and rounded once (see <see cref="Float3"/>).
    /// </summary>
    public static class UnityMath
    {
        public const float PI = (float)Math.PI;
        public const float Deg2Rad = PI * 2F / 360F;
        public const float Rad2Deg = 1F / Deg2Rad;

        public static float Min(float a, float b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;

        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Asin(float f) => (float)Math.Asin(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Exp(float power) => (float)Math.Exp(power);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);

        /// <summary>
        /// Mathf.FloatToHalf: the nearest half, a tie going away from zero (Unity's documented rule; System.Half, which
        /// netstandard2.1 lacks anyway, ties to even). Past the largest half, 65504, it is infinity. A NaN keeps its sign
        /// and the low 8 of its top 10 payload bits under 0x7F00, as Mathf does on 6000.3 (measured: FloatToHalfTests).
        /// </summary>
        public static ushort FloatToHalf(float val)
        {
            uint f = (uint)BitConverter.SingleToInt32Bits(val);
            uint sign = (f >> 16) & 0x8000u, abs = f & 0x7FFFFFFFu;
            if (abs > 0x7F800000u) return (ushort)(sign | 0x7F00u | (abs >> 13) & 0xFFu);
            // 65520, the midpoint past 65504, and up: infinity
            if (abs >= 0x477FF000u) return (ushort)(sign | 0x7C00u);
            // 2^-14 and up: rebias the exponent (127 to 15) and round off the low 13 bits; a carry lands in the exponent
            if (abs >= 0x38800000u) return (ushort)(sign | (abs - 0x38000000u + 0x1000u) >> 13);
            // under 2^-14: a subnormal half counts 2^-24 steps, which a float m * 2^(e - 150) holds m >> (126 - e) of
            int shift = 126 - (int)(abs >> 23);
            if (shift > 24) return (ushort)sign;
            uint mantissa = abs & 0x7FFFFFu | 0x800000u;
            return (ushort)(sign | (mantissa + (1u << (shift - 1))) >> shift);
        }
    }
}
