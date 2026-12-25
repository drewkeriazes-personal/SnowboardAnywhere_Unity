using System;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The snow's close-up relief as tiling maps, made in code when a resort loads: one square per <see cref="Layer"/>,
    /// red and green the slope across and up the tile, blue the height, alpha unused. The slopes are scaled so three in a
    /// thousand clip; the shader gives each layer its own strength and samples it at more than one size
    /// (Shaders/TerrainDetail.hlsl). A map costs a few texture reads a pixel where the same octaves of noise would cost tens
    /// of hashes, and its mips take the detail out before it can shimmer.
    /// </summary>
    public static class SnowDetail
    {
        /// <summary>
        /// Grain: settled snow, soft lumps down to crystals. Clods: chopped powder, broken lumps with sharp gaps. Ice: a
        /// smooth, faintly wavy crust with edge scratches.
        /// </summary>
        public enum Layer { Grain, Clods, Ice }
        public const int Layers = 3, Size = 512;

        /// <summary>one layer's RGBA texels, row by row, <paramref name="n"/> a power of two</summary>
        public static byte[] Make(Layer layer, int n = Size)
        {
            var h = layer == Layer.Grain ? Grain(n) : layer == Layer.Clods ? Clods(n) : Ice(n);
            float mean = 0, spread = 0, slope = 0;
            foreach (float v in h) mean += v;
            mean /= h.Length;
            var dx = new float[h.Length];
            var dy = new float[h.Length];
            for (int y = 0, i = 0; y < n; y++)
                for (int x = 0; x < n; x++, i++)
                {
                    dx[i] = h[y * n + (x + 1 & n - 1)] - h[y * n + (x - 1 & n - 1)];
                    dy[i] = h[(y + 1 & n - 1) * n + x] - h[(y - 1 & n - 1) * n + x];
                    slope += dx[i] * dx[i] + dy[i] * dy[i];
                    spread += (h[i] - mean) * (h[i] - mean);
                }
            float bySlope = 1 / (3 * (float)Math.Sqrt(slope / (2 * h.Length))), byHeight = 1 / (3 * (float)Math.Sqrt(spread / h.Length));
            var o = new byte[h.Length * 4];
            for (int i = 0; i < h.Length; i++)
            {
                o[i * 4] = Snorm(dx[i] * bySlope);
                o[i * 4 + 1] = Snorm(dy[i] * bySlope);
                o[i * 4 + 2] = Snorm((h[i] - mean) * byHeight);
                o[i * 4 + 3] = 255;
            }
            return o;
        }

        /// <summary>-1..1 as a byte, 0 exactly 128 (the shader takes 128 / 255 back off)</summary>
        static byte Snorm(float v) => (byte)Math.Round(128 + 127 * Math.Clamp(v, -1f, 1f));

        static float[] Grain(int n)
        {
            var h = new float[n * n];
            // each octave a little less steep than the one above it, so the crystals never drown the lumps
            for (int f = 4; f <= n / 4; f *= 2) AddNoise(h, n, f, (float)Math.Pow(f, -1.12), (uint)f);
            return h;
        }

        static float[] Clods(int n)
        {
            var h = new float[n * n];
            AddLumps(h, n, 6, 1, 91);
            AddLumps(h, n, 13, 0.5f, 92);
            AddLumps(h, n, 29, 0.2f, 93);
            for (int f = 32; f <= n / 4; f *= 2) AddNoise(h, n, f, 1.1f / f, (uint)(200 + f));
            return h;
        }

        static float[] Ice(int n)
        {
            var h = new float[n * n];
            AddNoise(h, n, 3, 0.5f, 31);
            AddNoise(h, n, 7, 0.12f, 32);
            AddNoise(h, n, 64, 0.004f, 33);
            var rng = new Random(7);
            for (int s = 0; s < 70; s++) // scratches: long, slightly bent, a texel or two wide
            {
                double x = rng.NextDouble() * n, y = rng.NextDouble() * n, a = 0.5 * (rng.NextDouble() - 0.5) + (s % 3 == 0 ? 1.1 : 0.2);
                double bend = (rng.NextDouble() - 0.5) * 0.004, deep = 0.012 + 0.03 * rng.NextDouble() * rng.NextDouble();
                int length = (int)(n * (0.15 + 0.6 * rng.NextDouble()));
                for (int k = 0; k < length; k++, x += Math.Cos(a), y += Math.Sin(a), a += bend)
                {
                    int i = ((int)y & n - 1) * n + ((int)x & n - 1);
                    h[i] = Math.Min(h[i], h[i] - (float)(deep * Math.Sin(Math.PI * k / length)));
                }
            }
            return h;
        }

        /// <summary>gradient noise of <paramref name="cells"/> cells across the tile</summary>
        static void AddNoise(float[] h, int n, int cells, float amp, uint seed)
        {
            float step = (float)cells / n;
            for (int y = 0; y < n; y++)
            {
                float v = y * step, fy = v - (int)v, wy = Ease(fy);
                int y0 = (int)v, y1 = (y0 + 1) % cells;
                for (int x = 0; x < n; x++)
                {
                    float u = x * step, fx = u - (int)u, wx = Ease(fx);
                    int x0 = (int)u, x1 = (x0 + 1) % cells;
                    float a = Dot(x0, y0, seed, fx, fy), b = Dot(x1, y0, seed, fx - 1, fy);
                    float c = Dot(x0, y1, seed, fx, fy - 1), d = Dot(x1, y1, seed, fx - 1, fy - 1);
                    float top = a + (b - a) * wx, low = c + (d - c) * wx;
                    h[y * n + x] += amp * (top + (low - top) * wy);
                }
            }
        }

        static float Ease(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        static float Dot(int x, int y, uint seed, float dx, float dy)
        {
            uint k = Hash(x, y, seed);
            return ((k & 0xffff) / 32768f - 1) * dx + ((k >> 16) / 32768f - 1) * dy;
        }

        /// <summary>domes of random size and height on a jittered grid, the highest winning: broken lumps that meet in sharp gaps</summary>
        static void AddLumps(float[] h, int n, int cells, float amp, uint seed)
        {
            float step = (float)cells / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x * step, v = y * step, top = 0;
                    int cx = (int)u, cy = (int)v;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                        {
                            uint k = Hash((cx + i + cells) % cells, (cy + j + cells) % cells, seed);
                            float dx = cx + i + 0.15f + 0.7f * (k & 0xff) / 255 - u, dy = cy + j + 0.15f + 0.7f * (k >> 8 & 0xff) / 255 - v;
                            float tall = 0.35f + 0.65f * (k >> 16 & 0xff) / 255;
                            top = Math.Max(top, tall - 0.9f * (dx * dx + dy * dy));
                        }
                    h[y * n + x] += amp / cells * top;
                }
        }

        static uint Hash(int x, int y, uint seed)
        {
            uint k = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u ^ seed * 0xC2B2AE3Du;
            k ^= k >> 15; k *= 0x2C1B3C6Du; k ^= k >> 12; k *= 0x297A2D39u;
            return k ^ k >> 15;
        }
    }
}
