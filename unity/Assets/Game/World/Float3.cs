using System;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// A Unity-space float vector without UnityEngine, so camera and spray math compiles in dotnet. Every operation copies
    /// UnityEngine.Vector3's C# formula (UnityCsReference Runtime/Export/Math/Vector3.cs) to the bit, which
    /// System.Numerics.Vector3 does not: its Lerp is a*(1-t)+b*t, its length sums through SIMD and its Normalize has no
    /// threshold.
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

        public float SqrMagnitude => X * X + Y * Y + Z * Z;
        public float Magnitude => (float)Math.Sqrt(X * X + Y * Y + Z * Z);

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
            new Float3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        /// <summary>
        /// <paramref name="v"/> turned <paramref name="degrees"/> about +y, as Quaternion.AngleAxis(degrees, Vector3.up) * v.
        /// AngleAxis is native: the quaternion is the half angle's float sine times the axis and its cosine. The product is
        /// Quaternion * Vector3's C# formula term for term, zero terms kept so a zero keeps Unity's sign.
        /// </summary>
        public static Float3 TurnAboutUp(float degrees, Float3 v)
        {
            float half = degrees * UnityMath.Deg2Rad * 0.5F;
            float s = (float)Math.Sin(half);
            float qx = s * 0F, qy = s * 1F, qz = s * 0F, qw = (float)Math.Cos(half);
            float x = qx * 2F, y = qy * 2F, z = qz * 2F;
            float xx = qx * x, yy = qy * y, zz = qz * z;
            float xy = qx * y, xz = qx * z, yz = qy * z;
            float wx = qw * x, wy = qw * y, wz = qw * z;
            return new Float3(
                (1F - (yy + zz)) * v.X + (xy - wz) * v.Y + (xz + wy) * v.Z,
                (xy + wz) * v.X + (1F - (xx + zz)) * v.Y + (yz - wx) * v.Z,
                (xz - wy) * v.X + (yz + wx) * v.Y + (1F - (xx + yy)) * v.Z);
        }

        public bool Equals(Float3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Float3 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X:R}, {Y:R}, {Z:R})";
    }
}
