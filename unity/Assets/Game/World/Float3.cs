using System;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// A Unity-space float vector without UnityEngine, so camera and spray math compiles in dotnet. Every operation copies
    /// UnityEngine.Vector3's C# formula (UnityCsReference Runtime/Export/Math/Vector3.cs) to the bit, which
    /// System.Numerics.Vector3 does not: its Lerp is a*(1-t)+b*t, its length sums through SIMD and its Normalize has no
    /// threshold. Unity's Mono evaluates a float expression in double and rounds it once, where it is stored or passed;
    /// .NET rounds after every operation. So a formula of more than one operation is written in double here and rounded
    /// once, which gives Mono's bits on both runtimes (see <see cref="UnityMath"/>).
    /// </summary>
    public struct Float3 : IEquatable<Float3>
    {
        /// <summary>Vector3.kEpsilon: <see cref="Normalized"/> returns zero at or under this length</summary>
        const float Epsilon = 0.00001F;

        public float X, Y, Z;

        public Float3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Float3 Zero => new Float3(0, 0, 0);
        public static Float3 Up => new Float3(0, 1, 0);

        public float SqrMagnitude => (float)((double)X * X + (double)Y * Y + (double)Z * Z);
        public float Magnitude => (float)Math.Sqrt((double)X * X + (double)Y * Y + (double)Z * Z);

        public Float3 Normalized
        {
            get
            {
                float mag = Magnitude;
                return mag > Epsilon ? new Float3(X / mag, Y / mag, Z / mag) : Zero;
            }
        }

        public static Float3 operator +(Float3 a, Float3 b) => new Float3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Float3 operator -(Float3 a, Float3 b) => new Float3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Float3 operator -(Float3 a) => new Float3(-a.X, -a.Y, -a.Z);
        public static Float3 operator *(Float3 a, float d) => new Float3(a.X * d, a.Y * d, a.Z * d);
        public static Float3 operator *(float d, Float3 a) => new Float3(a.X * d, a.Y * d, a.Z * d);
        public static Float3 operator /(Float3 a, float d) => new Float3(a.X / d, a.Y / d, a.Z / d);

        public static Float3 LerpUnclamped(Float3 a, Float3 b, float t) =>
            new Float3(Lerp(a.X, b.X, t), Lerp(a.Y, b.Y, t), Lerp(a.Z, b.Z, t));

        static float Lerp(float a, float b, float t) => (float)(a + ((double)b - a) * t);

        public bool Equals(Float3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Float3 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X:R}, {Y:R}, {Z:R})";
    }
}
