using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// BUG-043: CPU copy of the terrain shader's near-field rock and scree coverage (TS game/src/terrain/rockCover.ts), so
    /// the rider's grip and the snow treat as rock exactly the patches the player sees as rock. The hash runs in 32-bit
    /// float steps as TS does with Math.fround (its last fract keeps only a few bits, so doubles would drift); the rest is
    /// double, as in TS, so the result matches TS bit for bit. Positions are three.js world metres (x east, y up,
    /// z = -north), as in the shader.
    /// </summary>
    public static class RockCover
    {
        /// <summary>Math.fround</summary>
        static double f32(double v) => (float)v;

        static double fract(double v) => v - Math.Floor(v);

        static readonly double K = f32(0.3183099), A = f32(0.1), B = f32(0.2), C = f32(0.3);

        static double hash3(double x, double y, double z)
        {
            double px = f32(fract(f32(f32(x * K) + A))), py = f32(fract(f32(f32(y * K) + B))), pz = f32(fract(f32(f32(z * K) + C)));
            px = f32(px * 17); py = f32(py * 17); pz = f32(pz * 17);
            return f32(fract(f32(f32(f32(px * py) * pz) * f32(f32(px + py) + pz))));
        }

        static double mix(double a, double b, double t) => a + (b - a) * t;

        public static double vnoise(double x, double y, double z)
        {
            double ix = Math.Floor(x), iy = Math.Floor(y), iz = Math.Floor(z);
            double fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            return mix(
                mix(mix(hash3(ix, iy, iz), hash3(ix + 1, iy, iz), fx), mix(hash3(ix, iy + 1, iz), hash3(ix + 1, iy + 1, iz), fx), fy),
                mix(mix(hash3(ix, iy, iz + 1), hash3(ix + 1, iy, iz + 1), fx), mix(hash3(ix, iy + 1, iz + 1), hash3(ix + 1, iy + 1, iz + 1), fx), fy),
                fz);
        }

        static double smoothstep(double a, double b, double v)
        {
            double t = Math.Max(0, Math.Min(1, (v - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        const double EDGE = 0.025; // the shader's edge width up close

        /// <summary>
        /// Rock and scree cover into o[0], o[1] from the mask weights `wRock`, `wScree` (0..1) at three.js world (x, y, z),
        /// `ny` the ground normal's up component (1 = flat).
        /// </summary>
        public static double[] rockCover(double wRock, double wScree, double x, double y, double z, double ny, double[] o)
        {
            double rock = 0;
            if (wRock > 0.15) // under this the noise (+/- 0.3) can never lift it past 0.5
            {
                double bn = vnoise(x * 0.09, y * 0.09, z * 0.09) * 0.5 + vnoise(x * 0.31 + 3.1, y * 0.31 + 3.1, z * 0.31 + 3.1) * 0.3 + vnoise(x * 1.1 + 7.7, y * 1.1 + 7.7, z * 1.1 + 7.7) * 0.2;
                rock = smoothstep(0.5 - EDGE, 0.5 + EDGE, wRock + (bn - 0.5) * 0.6);
                double ledge = smoothstep(0.8, 0.93, ny + (vnoise(x * 0.6, y * 0.6, z * 0.6) - 0.5) * 0.12);
                rock *= 1 - 0.9 * ledge;
            }
            double scree = 0;
            if (wScree > 0.05)
            {
                double bn2 = vnoise(x * 0.17 + 11, y * 0.17 + 11, z * 0.17 + 11) * 0.6 + vnoise(x * 0.8 + 5, y * 0.8 + 5, z * 0.8 + 5) * 0.4;
                scree = smoothstep(0.5 - EDGE, 0.5 + EDGE, wScree * 0.65 + (bn2 - 0.5) * 0.7) * (1 - rock);
            }
            o[0] = rock; o[1] = scree;
            return o;
        }
    }
}
