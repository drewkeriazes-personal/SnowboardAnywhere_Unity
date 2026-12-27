using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// Where snow catches on a needle card, laid into the detail map's alpha (<see cref="CardMaps"/>): highest along the main
    /// stem and at the trunk's end, falling off to the twig tips, in lumps wider than the gaps between twigs. The near shader
    /// (TreeKit.hlsl TreeNearSnow) leads its round noise with it, so snow lies in soft pads that bridge the twigs, and the
    /// noise left in makes each bough's pads its own.
    /// Snow is a cut-off on that noise, so the map keeps the amount of snow only if its values are spread as the noise's
    /// are: each cell's solid texels are ranked and take the noise's value of the same rank, again at every mip. Empty texels
    /// copy the nearest solid one, so no edge blends toward a false value; outside the needle cells the map is neutral.
    /// </summary>
    public static class SnowCatch
    {
        /// <summary>the map's weight in the noise (TreeKit.hlsl TREE_PAD_K); the round noise left breaks up the pads' edges</summary>
        public const double MapShare = 0.75;
        /// <summary>the map off the needle cards, which nothing reads: BC7 keeps 255 exactly, and 128 a step off</summary>
        public const byte Neutral = 255;
        /// <summary>the catch lost from the trunk's end to the tip, and from the stem to half a cell away from it</summary>
        const double TipLoss = 1.1, SideLoss = 1.7;
        /// <summary>
        /// the lumps' size (px) and depth, the finer noise that frays a pad's edge into the needles, and the little more a
        /// twig holds than the gap beside it, within a few px
        /// </summary>
        const double LumpSize = 34, Lump = 0.8, FraySize = 7, Fray = 0.45, TwigHold = 0.25, TwigReach = 6;
        /// <summary>the catch lost where the card is all gaps (a bare twig, a needle tip), and the reach (px) that is judged over</summary>
        const double Thin = 1.6;
        const int ThinReach = 6;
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
            var score = Scores(atlas.Stems[r.Cell], w, r.Cell);
            Thinned(score, atlas, r);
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

        /// <summary>level 0's catch per texel, row 0 at the bottom; the first stem is the branch's own, the rest its twigs</summary>
        static double[] Scores(List<SnowStem> stems, int w, int cell)
        {
            var score = new double[w * w];
            for (int y = 0; y < w; y++)
                for (int x = 0; x < w; x++)
                {
                    // the stems are drawn on the canvas, y down
                    double px = x + 0.5, py = w - y - 0.5, near = double.MaxValue;
                    var (side, along) = stems[0].Nearest(px, py);
                    foreach (var s in stems) near = Math.Min(near, s.Nearest(px, py).distance);
                    score[y * w + x] = -TipLoss * along - SideLoss * side / (w / 2.0)
                        + Lump * (Noise(px / LumpSize, py / LumpSize, cell * 7.3) - 0.5)
                        + Fray * (Noise(px / FraySize, py / FraySize, cell * 7.3 + 40) - 0.5) + TwigHold * Math.Exp(-near / TwigReach);
                }
            return score;
        }

        /// <summary>snow falls through a thin part of a card: less catch with fewer solid texels round it, under half of them</summary>
        static void Thinned(double[] score, TreeAtlas atlas, TreeAtlas.Region r)
        {
            int w = r.W;
            // sum[x, y]: the solid texels left of x and under y
            var sum = new int[w + 1, w + 1];
            for (int y = 0; y < w; y++)
                for (int x = 0; x < w; x++)
                {
                    int solid = atlas.Mips[0][((r.Y0 + y) * TreeAtlas.Size + r.X0 + x) * 4 + 3] >= Cut ? 1 : 0;
                    sum[x + 1, y + 1] = sum[x, y + 1] + sum[x + 1, y] - sum[x, y] + solid;
                }
            for (int y = 0; y < w; y++)
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Max(0, x - ThinReach), x1 = Math.Min(w, x + ThinReach + 1);
                    int y0 = Math.Max(0, y - ThinReach), y1 = Math.Min(w, y + ThinReach + 1);
                    double full = (sum[x1, y1] - sum[x0, y1] - sum[x1, y0] + sum[x0, y0]) / (double)((x1 - x0) * (y1 - y0));
                    score[y * w + x] -= Thin * KitParts.Clamp01(1 - 2 * full);
                }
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

    /// <summary>a drawn stem or twig of a needle cell as snow finds it: its curve in pixels from the cell's top left (y down)</summary>
    public sealed class SnowStem
    {
        const int Steps = 12;
        readonly double[] x = new double[Steps + 1], y = new double[Steps + 1];

        public SnowStem(Func<double, (double x, double y)> curve)
        {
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
    }
}
