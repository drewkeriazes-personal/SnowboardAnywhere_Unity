using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The cumulus noise textures (TS world/Clouds.ts makeNoise): <see cref="Base"/> 64^3 RG (a Perlin-Worley shape and a
    /// low Worley fbm, the weather map) and <see cref="Detail"/> 32^3 R (Worley fbm erosion), x fastest, then y, then z.
    /// Byte for byte TS's: the values round through float32 where TS stores them in a Float32Array.
    /// </summary>
    public static class CloudNoise
    {
        public const int BaseN = 64, DetailN = 32;

        public static (byte[] Base, byte[] Detail) Make()
        {
            const int N = BaseN;
            var perlin = ValueFbm(N, 4, 4, 11);
            var wf = WorleyFbm(N, 4, 3);
            var pw = new float[perlin.Length];
            for (int i = 0; i < pw.Length; i++) pw[i] = (float)(wf[i] + (double)perlin[i] * (1 - (double)wf[i]));
            var low = WorleyFbm(N, 2, 5);
            return (Bytes(N, pw, low), Bytes(DetailN, WorleyFbm(DetailN, 2, 9)));
        }

        /// <summary>tileable inverted Worley F1 at <paramref name="cells"/> cells per side, sampled on an n^3 grid</summary>
        static float[] Worley(int n, int cells, int seed)
        {
            var r = new Lcg(seed);
            var pts = new float[cells * cells * cells * 3];
            for (int i = 0; i < pts.Length; i++) pts[i] = (float)r.next();
            var o = new float[n * n * n];
            double s = (double)cells / n;
            for (int z = 0; z < n; z++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                double px = (x + 0.5) * s, py = (y + 0.5) * s, pz = (z + 0.5) * s;
                int cx = (int)Math.Floor(px), cy = (int)Math.Floor(py), cz = (int)Math.Floor(pz);
                double best = 9;
                for (int dz = -1; dz <= 1; dz++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int ix = cx + dx, iy = cy + dy, iz = cz + dz;
                    int k = ((((iz + cells) % cells) * cells + (iy + cells) % cells) * cells + (ix + cells) % cells) * 3;
                    double ddx = ix + (double)pts[k] - px, ddy = iy + (double)pts[k + 1] - py, ddz = iz + (double)pts[k + 2] - pz; // in double, as JS
                    best = Math.Min(best, ddx * ddx + ddy * ddy + ddz * ddz);
                }
                o[(z * n + y) * n + x] = (float)(1 - Math.Min(1, Math.Sqrt(best)));
            }
            return o;
        }

        /// <summary>tileable smooth value-noise fbm (TS's stand-in for Perlin)</summary>
        static float[] ValueFbm(int n, int period, int octaves, int seed)
        {
            var o = new float[n * n * n];
            double amp = 0.5, norm = 0;
            int p = period;
            for (int oct = 0; oct < octaves; oct++)
            {
                var r = new Lcg(seed + oct * 101);
                var lat = new float[p * p * p];
                for (int i = 0; i < lat.Length; i++) lat[i] = (float)r.next();
                double s = (double)p / n;
                for (int z = 0; z < n; z++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    double fx = x * s, fy = y * s, fz = z * s;
                    int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy), z0 = (int)Math.Floor(fz), x1 = x0 + 1, y1 = y0 + 1, z1 = z0 + 1;
                    double tx = fx - x0, ty = fy - y0, tz = fz - z0;
                    tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty); tz = tz * tz * (3 - 2 * tz);
                    double L(int a, int b, int c) => lat[((c % p) * p + b % p) * p + a % p];
                    double v = (1 - tz) * ((1 - ty) * ((1 - tx) * L(x0, y0, z0) + tx * L(x1, y0, z0)) + ty * ((1 - tx) * L(x0, y1, z0) + tx * L(x1, y1, z0)))
                        + tz * ((1 - ty) * ((1 - tx) * L(x0, y0, z1) + tx * L(x1, y0, z1)) + ty * ((1 - tx) * L(x0, y1, z1) + tx * L(x1, y1, z1)));
                    int i = (z * n + y) * n + x;
                    o[i] = (float)(o[i] + v * amp);
                }
                norm += amp; amp *= 0.5; p *= 2;
            }
            for (int i = 0; i < o.Length; i++) o[i] = (float)(o[i] / norm);
            return o;
        }

        static float[] WorleyFbm(int n, int cells, int seed)
        {
            float[] a = Worley(n, cells, seed), b = Worley(n, cells * 2, seed + 7), c = Worley(n, cells * 4, seed + 13);
            var o = new float[a.Length];
            for (int i = 0; i < a.Length; i++) o[i] = (float)(a[i] * 0.625 + b[i] * 0.25 + c[i] * 0.125);
            return o;
        }

        /// <summary>channels 0..1 to bytes, interleaved (JS Math.round: half up)</summary>
        static byte[] Bytes(int n, params float[][] ch)
        {
            int c = ch.Length, count = n * n * n;
            var data = new byte[count * c];
            for (int i = 0; i < count; i++) for (int k = 0; k < c; k++)
                data[i * c + k] = (byte)Math.Max(0, Math.Min(255, Math.Floor(ch[k][i] * 255.0 + 0.5)));
            return data;
        }
    }
}
