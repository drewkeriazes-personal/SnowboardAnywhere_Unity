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
    }
}
