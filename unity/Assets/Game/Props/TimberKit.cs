using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The mountain's own carpentry, for what stands on wooden posts: square posts and beams with grain and eased edges, black
    /// steel plates bolted over the corners, the padding riders are kept from the posts with, and the snow that lies on top.
    /// </summary>
    public static class TimberKit
    {
        public static readonly Coat Timber = Coat.Of(Surface.Timber, "#6b4a32"), Dark = Coat.Of(Surface.Timber, "#49342a");
        static readonly Coat Steel = Coat.Of(Surface.Enamel, "#17181a"), Bolt = Coat.Of(Surface.Galvanized, "#8d9196"),
            Pad = Coat.Of(Surface.Rubber, "#23272e"), Strap = Coat.Of(Surface.Rubber, "#0f1114"),
            Snow = Coat.Of(Surface.Snow, "#f3f6fa");

        /// <summary>a square post from `foot` (as deep as it goes) to `top`, with its cap of snow</summary>
        public static void Post(BuiltMesh m, Float3 foot, float high, double wide, Coat coat)
        {
            m.Keep = true;
            m.Beam(foot, foot + Float3.Up * high, wide, wide, new Float3(0, 0, 1), coat, 0.08 * wide);
            m.Keep = false;
            Cap(m, foot + Float3.Up * high, wide);
        }

        /// <summary>the snow left standing on a post's end: rounded, a little over its edges</summary>
        static void Cap(BuiltMesh m, Float3 top, double wide)
        {
            double r = 0.62 * wide;
            m.Turned(top - Float3.Up * 0.015f, Float3.Up,
                new[] { (r * 0.93, 0.0), (r, 0.03), (r * 0.94, 0.06), (r * 0.72, 0.09), (r * 0.38, 0.108), (0, 0.113) }, 10, Snow);
        }

        /// <summary>a ridge of snow along the top of a board or beam, from `from` to `to`, lower towards its ends</summary>
        public static void Ridge(BuiltMesh m, Float3 from, Float3 to, double wide, double high)
        {
            const int Pieces = 6;
            var along = (to - from).Normalized;
            var across = BuiltMesh.Cross(Float3.Up, along);
            if (!m.Shows(high)) return;
            Float3 At(int i, double a)
            {
                double t = (double)i / Pieces, lift = high * (0.55 + 0.45 * Math.Sin(2.6 * t * Math.PI + 0.7))
                    * Math.Min(1, 6 * Math.Min(t, 1 - t));
                return Float3.LerpUnclamped(from, to, (float)t) + across * (float)(-wide / 2 * Math.Cos(a))
                    + Float3.Up * (float)(Math.Max(0.006, lift) * Math.Sin(a));
            }
            const int Round = 4;
            for (int i = 0; i < Pieces; i++)
                for (int k = 0; k < Round; k++)
                {
                    double a = Math.PI * k / Round, b = Math.PI * (k + 1) / Round, mid = (a + b) / 2;
                    var front = across * (float)-Math.Cos(mid) + Float3.Up * (float)Math.Sin(mid);
                    m.Quad(At(i, a), At(i + 1, a), At(i + 1, b), At(i, b), front, along, Snow);
                }
        }

        /// <summary>the dark padding round a post's lower part, `high` m of it over the snow at `snow`: strapped in the middle and
        /// at both ends, and full between</summary>
        public static void Padding(BuiltMesh m, Float3 snow, double high, double wide)
        {
            double r = wide / 2, sunk = 0.3;
            var profile = new List<(double, double)> { (r * 0.93, 0) };
            double Belly(double t) => r * (0.93 + 0.09 * Math.Sin(Math.PI * t));
            foreach (var (from, to) in new[] { (0.0, 0.5), (0.5, 1.0) })
                for (int i = 1; i <= 4; i++) profile.Add((Belly(i / 4.0), sunk + high * (from + (to - from) * i / 4)));
            profile.Add((r * 0.8, sunk + high + 0.025));
            profile.Add((0, sunk + high + 0.03));
            m.Keep = true;
            m.Turned(snow - Float3.Up * (float)sunk, Float3.Up, profile, 14, Pad);
            m.Keep = false;
            foreach (double at in new[] { 0.06, 0.5, 0.94 })
                m.Turned(snow + Float3.Up * (float)(high * at - 0.02), Float3.Up, new[] { (r * 0.965, 0.0), (r * 0.965, 0.04) }, 14, Strap);
        }

        /// <summary>a steel plate on a frame's corner, facing `front`, with a bolt in each arm's end and one in the corner</summary>
        public static void CornerPlate(BuiltMesh m, Float3 corner, Float3 right, Float3 up, Float3 front, double arm, double wide)
        {
            const double Thick = 0.008;
            var at = corner + front * (float)(Thick / 2);
            Float3 deep = front * (float)Thick;
            m.Box(at + right * (float)((arm - wide) / 2), right * (float)arm, up * (float)wide, deep, Steel, 0.002);
            m.Box(at + up * (float)(arm / 2), right * (float)wide, up * (float)(arm - wide), deep, Steel, 0.002);
            foreach (var bolt in new[] { corner, corner + right * (float)(arm - wide), corner + up * (float)(arm - wide) })
                Head(m, bolt + front * (float)Thick, front, 0.02);
        }

        /// <summary>a flat steel plate about `at`, facing `front`, with `across` by `up` bolts</summary>
        public static void Plate(BuiltMesh m, Float3 at, Float3 front, double wide, double high, int across, int up)
        {
            const double Thick = 0.012, Edge = 0.055;
            Float3 right = BuiltMesh.Cross(Float3.Up, front);
            m.Box(at + front * (float)(Thick / 2), right * (float)wide, Float3.Up * (float)high, front * (float)Thick, Steel, 0.003);
            double Step(int i, int n, double size) => n == 1 ? 0 : (size - 2 * Edge) * ((double)i / (n - 1) - 0.5);
            for (int i = 0; i < across; i++)
                for (int k = 0; k < up; k++)
                    Head(m, at + front * (float)Thick + right * (float)Step(i, across, wide) + Float3.Up * (float)Step(k, up, high), front, 0.019);
        }

        /// <summary>a stiff dark sleeve round a big post's foot, `high` m of it over the snow at `snow`, from radius `foot` to
        /// `top`, with the snow that lies on its rim and drifts against it</summary>
        public static void Sleeve(BuiltMesh m, Float3 snow, double high, double foot, double top)
        {
            const double Sunk = 0.5, Lip = 0.03;
            double Wide(double t) => foot + (top - foot) * Math.Pow(t, 0.7);
            var profile = new List<(double, double)> { (foot, 0) };
            for (int i = 0; i <= 6; i++) profile.Add((Wide(i / 6.0), Sunk + high * i / 6));
            profile.Add((top - Lip / 2, Sunk + high + Lip / 2));
            profile.Add((0, Sunk + high + Lip / 2));
            m.Keep = true;
            m.Turned(snow - Float3.Up * (float)Sunk, Float3.Up, profile, 24, Pad);
            m.Keep = false;
            // the rolled rim
            m.Turned(snow + Float3.Up * (float)(high - 0.05), Float3.Up,
                new[] { (top, 0.0), (top + 0.012, 0.012), (top + 0.012, 0.045), (top, 0.057) }, 24, Strap);
            m.Turned(snow + Float3.Up * (float)high, Float3.Up,
                new[] { (top * 0.97, 0.0), (top * 0.9, 0.035), (top * 0.7, 0.055), (0, 0.06) }, 16, Snow);
            m.Turned(snow - Float3.Up * 0.15f, Float3.Up, new[]
            {
                (foot + 0.75, 0.0), (foot + 0.5, 0.115), (foot + 0.3, 0.18), (foot + 0.12, 0.235), (foot - 0.02, 0.265),
            }, 20, Snow);
        }

        /// <summary>a bolt's head, `r` m round</summary>
        public static void Head(BuiltMesh m, Float3 at, Float3 front, double r) =>
            m.Turned(at, front, new[] { (r, 0.0), (r, 0.5 * r), (0.7 * r, 0.75 * r), (0, 0.8 * r) }, 6, Bolt);
    }
}
