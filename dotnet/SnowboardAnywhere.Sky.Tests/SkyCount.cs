using System;
using System.Collections.Generic;
using System.Numerics;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// The sky counted: rays spread as an even sky lights flat snow, and the share of them something stands in. The truth the
    /// shade's formulas are held to; y is up.
    /// </summary>
    static class SkyCount
    {
        const int Rays = 6000;
        static readonly Vector3[] Ways = Spread();

        static Vector3[] Spread()
        {
            var w = new Vector3[Rays];
            for (int i = 0; i < Rays; i++)
            {
                double u = (i + 0.5) / Rays, s = Math.Sqrt(u), turn = i * Math.PI * (1 + Math.Sqrt(5));
                w[i] = new Vector3((float)(s * Math.Cos(turn)), (float)Math.Sqrt(1 - u), (float)(s * Math.Sin(turn)));
            }
            return w;
        }

        public static double Hidden(Vector3 from, IReadOnlyCollection<Func<Vector3, Vector3, bool>> things)
        {
            int hit = 0;
            foreach (var way in Ways)
                foreach (var t in things)
                    if (t(from, way)) { hit++; break; }
            return hit / (double)Rays;
        }

        /// <summary>a round limb with round ends</summary>
        public static Func<Vector3, Vector3, bool> Limb(Vector3 a, Vector3 b, float radius) => (o, d) =>
        {
            Vector3 p = a - o, ab = b - a;
            float dab = Vector3.Dot(d, ab), k = Vector3.Dot(ab, ab) - dab * dab;
            float s = Math.Clamp((Vector3.Dot(d, p) * dab - Vector3.Dot(p, ab)) / Math.Max(k, 1e-9f), 0, 1);
            Vector3 q = p + ab * s;
            return (q - d * Math.Max(0, Vector3.Dot(q, d))).LengthSquared() < radius * radius;
        };

        public static Func<Vector3, Vector3, bool> Plate(Vector3 middle, Vector3 along, Vector3 across) => (o, d) =>
        {
            var face = Vector3.Cross(along, across);
            float into = Vector3.Dot(d, face), t = Vector3.Dot(middle - o, face) / (into == 0 ? 1e-9f : into);
            Vector3 hit = o + d * t - middle;
            return t > 0 && Math.Abs(Vector3.Dot(hit, along)) <= along.LengthSquared()
                && Math.Abs(Vector3.Dot(hit, across)) <= across.LengthSquared();
        };

        /// <summary>an upright cone from its round base to its tip, or a post when <paramref name="tapers"/> is false</summary>
        public static Func<Vector3, Vector3, bool> Cone(Vector3 foot, float radius, float bottom, float top, bool tapers = true) => (o, d) =>
        {
            // steps up through it: at each height the ray is inside its circle there or not
            for (int i = 0; i < 160; i++)
            {
                float u = (i + 0.5f) / 160, y = bottom + (top - bottom) * u;
                float t = (y - o.Y) / d.Y;
                if (t <= 0) continue;
                float x = o.X + d.X * t - foot.X, z = o.Z + d.Z * t - foot.Z, r = tapers ? radius * (1 - u) : radius;
                if (x * x + z * z < r * r) return true;
            }
            return false;
        };
    }
}
