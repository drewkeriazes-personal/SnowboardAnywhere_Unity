using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// Where snow catches on a needle card, laid into the detail map's alpha (<see cref="CardMaps"/>): highest along the main
    /// stem, falling out along the side twigs, lowest at the needle ends. The near shader (TreeKit.hlsl TreeNearSnow) puts it
    /// in place of most of its round noise, so snow lies in pads along the branch.
    /// Snow is a cut-off on that noise, so the map keeps the amount of snow only if its values are spread as the noise's
    /// are: each cell's solid texels are ranked and take the noise's value of the same rank, again at every mip. Empty texels
    /// copy the nearest solid one, so no edge blends toward a false value; outside the needle cells the map is neutral.
    /// </summary>
    public static class SnowCatch
    {
        /// <summary>the map's weight in the noise (TreeKit.hlsl TREE_PAD_K); the round noise left breaks up the pads' edges</summary>
        public const double MapShare = 0.85;
        /// <summary>the map off the needle cards, which nothing reads: BC7 keeps 255 exactly, and 128 a step off</summary>
        public const byte Neutral = 255;
        /// <summary>how much of the catch a texel loses per texel of distance from its stem</summary>
        const double Fall = 0.06;
        /// <summary>the lift in contrast past level 0: the sampler blends two mips, which flattens the map</summary>
        const double MipContrast = 1.1;
        const byte Cut = 128;

        /// <summary>the noise the shader cuts snow with: n the round noise, a the map, k its weight (0: the round noise alone)</summary>
        public static double Blend(double n, double a, double k) =>
            KitParts.Clamp01(0.5 + k * (a - 0.5) + Math.Sqrt(1 - k * k) * (n - 0.5));

        /// <summary>lay the map into the alpha of every level of the detail map's chain</summary>
        public static void Lay(List<byte[]> detail, TreeAtlas atlas)
        {
            foreach (var level in detail) for (int i = 3; i < level.Length; i += 4) level[i] = Neutral;
            foreach (var r in TreeAtlas.Layout())
                if (!r.Bark && r.Cell < CardMaps.NeedleCells) LayCell(detail, atlas, r);
        }

        static void LayCell(List<byte[]> detail, TreeAtlas atlas, TreeAtlas.Region r)
        {
            int w = r.W;
            var score = Scores(atlas.Stems[r.Cell], w);
            for (int m = 0; w >= 1; m++, w >>= 1)
            {
                int size = TreeAtlas.Size >> m, x0 = r.X0 >> m, y0 = r.Y0 >> m;
                int Alpha(int i) => ((y0 + i / w) * size + x0 + i % w) * 4 + 3;
                var solid = new List<int>();
                for (int i = 0; i < w * w; i++) if (atlas.Mips[m][Alpha(i)] >= Cut) solid.Add(i);
                if (solid.Count == 0) return; // a card this small has nothing over the cut: neutral from here down
                var value = Ranked(score, solid);
                FillEmpty(value, solid, w);
                double contrast = m == 0 ? 1 : MipContrast;
                for (int i = 0; i < w * w; i++)
                    detail[m][Alpha(i)] = (byte)Math.Floor(KitParts.Clamp01(0.5 + (value[i] - 0.5) * contrast) * 255 + 0.5);
                score = Half(value, w);
            }
        }

        /// <summary>level 0's catch per texel, row 0 at the bottom: the best stem's own catch less the distance to it</summary>
        static double[] Scores(List<SnowStem> stems, int w)
        {
            var score = new double[w * w];
            for (int y = 0; y < w; y++)
                for (int x = 0; x < w; x++)
                {
                    double best = double.MinValue;
                    // the stems are drawn on the canvas, y down
                    foreach (var s in stems) best = Math.Max(best, s.CatchAt(x + 0.5, w - y - 0.5, Fall));
                    score[y * w + x] = best;
                }
            return score;
        }

        /// <summary>each solid texel's score turned into the noise's value of the same rank; the empty ones NaN</summary>
        static double[] Ranked(double[] score, List<int> solid)
        {
            var order = solid.ToArray();
            Array.Sort(order, (a, b) => score[a] != score[b] ? score[a].CompareTo(score[b]) : a.CompareTo(b));
            var value = new double[score.Length];
            for (int i = 0; i < value.Length; i++) value[i] = double.NaN;
            var spread = Spread.Value;
            for (int k = 0; k < order.Length; k++) value[order[k]] = spread[(int)((k + 0.5) / order.Length * spread.Length)];
            return value;
        }

        /// <summary>every NaN takes the value of the solid texel nearest it, spreading out a ring at a time</summary>
        static void FillEmpty(double[] value, List<int> solid, int w)
        {
            var queue = new Queue<int>(solid);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= w || !double.IsNaN(value[ny * w + nx])) continue;
                    value[ny * w + nx] = value[i];
                    queue.Enqueue(ny * w + nx);
                }
            }
        }

        static double[] Half(double[] v, int w)
        {
            int n = w >> 1;
            var o = new double[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = 2 * y * w + 2 * x;
                    o[y * n + x] = (v[i] + v[i + 1] + v[i + w] + v[i + w + 1]) / 4;
                }
            return o;
        }

        /// <summary>the noise's values in order: its spread, which the map copies</summary>
        static readonly Lazy<double[]> Spread = new Lazy<double[]>(() =>
        {
            var v = new double[1 << 16];
            var r = TreeSpecies.Rng(1);
            for (int i = 0; i < v.Length; i++) v[i] = Noise(r() * 97, r() * 97, r() * 97);
            Array.Sort(v);
            return v;
        });

        static double Frac(double v) => v - Math.Floor(v);

        static double Hash(double x, double y, double z)
        {
            x = Frac(x * 0.3183099 + 0.1) * 17; y = Frac(y * 0.3183099 + 0.1) * 17; z = Frac(z * 0.3183099 + 0.1) * 17;
            return Frac(x * y * z * (x + y + z));
        }

        /// <summary>the snow's round noise (TreeKit.hlsl TreeSnowNoise), 0..1</summary>
        public static double Noise(double x, double y, double z)
        {
            double ix = Math.Floor(x), iy = Math.Floor(y), iz = Math.Floor(z);
            double Ease(double f) => f * f * (3 - 2 * f);
            double fx = Ease(x - ix), fy = Ease(y - iy), fz = Ease(z - iz);
            double Row(double dy, double dz) => KitParts.Lerp(Hash(ix, iy + dy, iz + dz), Hash(ix + 1, iy + dy, iz + dz), fx);
            return KitParts.Lerp(KitParts.Lerp(Row(0, 0), Row(1, 0), fy), KitParts.Lerp(Row(0, 1), Row(1, 1), fy), fz);
        }
    }

    /// <summary>
    /// A drawn stem or twig of a needle cell as snow finds it: its curve in pixels from the cell's top left (y down), and how
    /// well it catches at its root and its tip (1: the main stem's root)
    /// </summary>
    public sealed class SnowStem
    {
        /// <summary>how well the main stem catches at its root and tip, and a side twig</summary>
        public const double Main = 1, MainTip = 0.8, Twig = 0.6, TwigTip = 0.25;
        const int Steps = 12;
        readonly double[] x = new double[Steps + 1], y = new double[Steps + 1];
        readonly double root, tip;

        public SnowStem(Func<double, (double x, double y)> curve, double root, double tip)
        {
            this.root = root; this.tip = tip;
            for (int i = 0; i <= Steps; i++) (x[i], y[i]) = curve((double)i / Steps);
        }

        /// <summary>the distance from (px, py) to the stem (px), and how far along it that is (0..1)</summary>
        public (double distance, double along) Nearest(double px, double py)
        {
            double best = double.MaxValue, at = 0;
            for (int i = 0; i < Steps; i++)
            {
                double dx = x[i + 1] - x[i], dy = y[i + 1] - y[i], l2 = dx * dx + dy * dy;
                double t = l2 > 0 ? KitParts.Clamp01(((px - x[i]) * dx + (py - y[i]) * dy) / l2) : 0;
                double ex = px - x[i] - dx * t, ey = py - y[i] - dy * t, d2 = ex * ex + ey * ey;
                if (d2 < best) { best = d2; at = (i + t) / Steps; }
            }
            return (Math.Sqrt(best), at);
        }

        /// <summary>how well snow catches at (px, py) by this stem, losing <paramref name="fall"/> a pixel away from it</summary>
        public double CatchAt(double px, double py, double fall)
        {
            var (d, along) = Nearest(px, py);
            return KitParts.Lerp(root, tip, along) - fall * d;
        }
    }
}
