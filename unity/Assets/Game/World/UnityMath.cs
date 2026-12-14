namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// Mathf's float rules without UnityEngine (UnityCsReference Runtime/Export/Math/Mathf.cs), for math that must give
    /// Unity's bits in dotnet. Min, Max and Clamp differ from System.Math on NaN and -0: Mathf.Min(NaN, 1) is 1.
    /// Mathf's Sin, Cos, Exp and the rest are (float)System.Math calls, so callers write those directly.
    /// </summary>
    public static class UnityMath
    {
        public const float PI = (float)System.Math.PI;
        public const float Deg2Rad = PI * 2F / 360F;
        public const float Rad2Deg = 1F / Deg2Rad;

        public static float Min(float a, float b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    }
}
