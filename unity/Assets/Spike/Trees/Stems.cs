using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>
    /// One 1 km cell's decoded stand image (TS trees/stands.ts StandGrid): RGBA, size wide and 2 * size tall, row 0 north.
    /// Top half per 4 m cell: stem chance (R), stand height (G), species (B); bottom half: ground height (R, G) and width factor (B).
    /// </summary>
    public sealed class StandGrid
    {
        public byte[] Px;
        public int Size;
        public double Res, MinX, MinY, ZBase, ZScale, HStep;
    }

    /// <summary>
    /// Ports of TS trees/stands.ts generateStems (FEAT-074, FEAT-337 clumps) and trees/stemGrow.ts (BUG-123), without the
    /// tree-line placement (FEAT-333), which this spike does not build.
    /// </summary>
    public static class Stems
    {
        const int S_KEEP = 41, S_JX = 42, S_JY = 43, S_H = 44, S_SINGLE = 54, S_CN = 51, S_CX = 52, S_CY = 53;
        const double JITTER = 0.9, CLUMP_CELL = 20, CLUMP_PARENTS = 1, CLUMP_ALONG = 7, CLUMP_DOWN = 2, CLUMP_SINGLE = 0.2;
        const double CLUMP_REACH_E = 9, CLUMP_OPEN = 0.3, CLUMP_CLOSED = 0.85, CLUMP_PULL = 0.5, CLUMP_PULL_MAX = 1.6;
        const int WIDTH_STEP = 100;

        static double SampleZ(StandGrid g, int i, int j)
        {
            int o = (g.Size * g.Size + i * g.Size + j) * 4, q = g.Px[o] * 256 + g.Px[o + 1];
            return q == 0 ? double.NaN : q / g.ZScale + g.ZBase;
        }

        static double GroundAt(StandGrid g, double x, double y)
        {
            int n = g.Size;
            double top = g.MinY + n * g.Res, fj = (x - g.MinX) / g.Res - 0.5, fi = (top - y) / g.Res - 0.5;
            int j0 = Math.Max(0, Math.Min(n - 2, (int)Math.Floor(fj))), i0 = Math.Max(0, Math.Min(n - 2, (int)Math.Floor(fi)));
            double tx = fj - j0, ty = fi - i0;
            double a = SampleZ(g, i0, j0), b = SampleZ(g, i0, j0 + 1), c = SampleZ(g, i0 + 1, j0), d = SampleZ(g, i0 + 1, j0 + 1);
            if (!double.IsNaN(a + b + c + d)) return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
            double own = SampleZ(g, Math.Max(0, Math.Min(n - 1, (int)Math.Round(fi))), Math.Max(0, Math.Min(n - 1, (int)Math.Round(fj))));
            if (!double.IsNaN(own)) return own;
            foreach (var z in new[] { a, b, c, d }) if (!double.IsNaN(z)) return z;
            return double.NaN;
        }

        /// <summary>FEAT-337: clump centres stretched down the fall line; At() averages about 1</summary>
        sealed class ClumpField
        {
            readonly List<double> c = new List<double>();
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
            readonly double norm;

            static long Key(long b, long a) => b * 100003 + a;

            public ClumpField(StandGrid g)
            {
                double margin = 3 * CLUMP_ALONG, size = g.Size * g.Res;
                int i0 = (int)Math.Floor((g.MinX - margin) / CLUMP_CELL), i1 = (int)Math.Floor((g.MinX + size + margin) / CLUMP_CELL);
                int j0 = (int)Math.Floor((g.MinY - margin) / CLUMP_CELL), j1 = (int)Math.Floor((g.MinY + size + margin) / CLUMP_CELL);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double ox = i * CLUMP_CELL, oy = j * CLUMP_CELL;
                        int k = (int)Math.Floor(TreeKit.Hash01(ox, oy, S_CN) * (2 * CLUMP_PARENTS + 1));
                        for (int q = 0; q < k; q++)
                        {
                            double x = ox + TreeKit.Hash01(ox + q, oy, S_CX) * CLUMP_CELL, y = oy + TreeKit.Hash01(ox, oy + q, S_CY) * CLUMP_CELL;
                            double gx = GroundAt(g, x + 6, y) - GroundAt(g, x - 6, y), gy = GroundAt(g, x, y + 6) - GroundAt(g, x, y - 6);
                            double l = Math.Sqrt(gx * gx + gy * gy);
                            bool ok = !double.IsNaN(l) && !double.IsInfinity(l) && l > 1e-3;
                            int id = c.Count / 4;
                            c.Add(x); c.Add(y); c.Add(ok ? gx / l : 1); c.Add(ok ? gy / l : 0);
                            for (long b = (long)Math.Floor((y - margin) / CLUMP_CELL); b <= (long)Math.Floor((y + margin) / CLUMP_CELL); b++)
                                for (long a = (long)Math.Floor((x - margin) / CLUMP_CELL); a <= (long)Math.Floor((x + margin) / CLUMP_CELL); a++)
                                {
                                    if (!cells.TryGetValue(Key(b, a), out var list)) cells[Key(b, a)] = list = new List<int>();
                                    list.Add(id);
                                }
                        }
                    }
                norm = (CLUMP_CELL * CLUMP_CELL / CLUMP_PARENTS) / (2 * Math.PI * CLUMP_ALONG * CLUMP_DOWN);
            }

            List<int> ListAt(double x, double y) =>
                cells.TryGetValue(Key((long)Math.Floor(y / CLUMP_CELL), (long)Math.Floor(x / CLUMP_CELL)), out var l) ? l : null;

            double E(int id, double x, double y)
            {
                int o = id * 4;
                double dx = x - c[o], dy = y - c[o + 1];
                double u = dx * c[o + 2] + dy * c[o + 3], v = -dx * c[o + 3] + dy * c[o + 2];
                return u * u / (CLUMP_ALONG * CLUMP_ALONG) + v * v / (CLUMP_DOWN * CLUMP_DOWN);
            }

            public double At(double x, double y)
            {
                double d = 0;
                var list = ListAt(x, y);
                if (list != null) foreach (int id in list) { double e = E(id, x, y); if (e < CLUMP_REACH_E) d += Math.Exp(-0.5 * e); }
                return CLUMP_SINGLE + (1 - CLUMP_SINGLE) * d * norm;
            }

            public bool Nearest(double x, double y, out double cx, out double cy)
            {
                double best = CLUMP_REACH_E; cx = cy = 0;
                var list = ListAt(x, y);
                if (list != null) foreach (int id in list) { double e = E(id, x, y); if (e < best) { best = e; cx = c[id * 4]; cy = c[id * 4 + 1]; } }
                return best < CLUMP_REACH_E;
            }
        }

        /// <summary>The cell's generated stems at full density as pack records (x, y, z, height, crown radius, species)</summary>
        public static List<float> Generate(StandGrid g, CrownWidths widths)
        {
            int n = g.Size;
            double res = g.Res, top = g.MinY + n * res;
            var px = g.Px;
            var field = new ClumpField(g);
            var outp = new List<float>();
            for (int i = 0, o = 0; i < n * n; i++, o += 4)
            {
                int p = px[o];
                if (p == 0) continue;
                double cx = g.MinX + (i % n + 0.5) * res, cy = top - (i / n + 0.5) * res;
                double a = Math.Min(1, Math.Max(0, (CLUMP_CLOSED - p / 255.0) / (CLUMP_CLOSED - CLUMP_OPEN)));
                double chance = Math.Min(1, p / 255.0 * (1 + a * (field.At(cx, cy) - 1)));
                if (TreeKit.Hash01(cx, cy, S_KEEP) >= chance) continue;
                double x = cx + (TreeKit.Hash01(cx, cy, S_JX) - 0.5) * res * JITTER, y = cy + (TreeKit.Hash01(cx, cy, S_JY) - 0.5) * res * JITTER;
                double closed = 1 - a;
                if (closed > 0 && TreeKit.Hash01(cx, cy, S_SINGLE) >= CLUMP_SINGLE && field.Nearest(x, y, out double kx, out double ky))
                {
                    double dx = kx - x, dy = ky - y, l = Math.Sqrt(dx * dx + dy * dy), m = Math.Min(CLUMP_PULL_MAX, l * CLUMP_PULL) * closed;
                    if (l > 1e-3)
                    {
                        double nx = x + dx / l * m, ny = y + dy / l * m;
                        int jj = (int)Math.Floor((nx - g.MinX) / res), ii = (int)Math.Floor((top - ny) / res);
                        if (jj >= 0 && jj < n && ii >= 0 && ii < n && px[(ii * n + jj) * 4] > 0) { x = nx; y = ny; }
                    }
                }
                double z = GroundAt(g, x, y);
                double h = px[o + 1] * g.HStep * (0.75 + 0.25 * TreeKit.Hash01(cx, cy, S_H));
                int s = px[o + 2], wb = widths != null ? px[(n * n + i) * 4 + 2] : 0;
                double cr = widths != null && s < TreeKit.Count ? TreeKit.All[s].Radius * h * (wb != 0 ? wb / (double)WIDTH_STEP : 1) * widths.Draw(s, x, y) : 0;
                outp.Add((float)x); outp.Add((float)y); outp.Add((float)(double.IsNaN(z) ? g.ZBase : z));
                outp.Add((float)h); outp.Add((float)cr); outp.Add(s);
            }
            return outp;
        }

        public const double GROW_BLOCK = 100, STEM_GROW = 2.2, GROW_MAX = 3;
        const double H2 = 0.75 * 0.75 + 0.75 * 0.25 + 0.25 * 0.25 / 3;

        /// <summary>BUG-123: the stems' expected crown area (m2) per 100 m block, row 0 south</summary>
        public static float[] Area(StandGrid g, CrownWidths widths)
        {
            int n = g.Size, nb = (int)Math.Ceiling(n * g.Res / GROW_BLOCK);
            var outp = new float[nb * nb];
            var px = g.Px;
            for (int i = 0, o = 0; i < n * n; i++, o += 4)
            {
                int s = px[o + 2];
                if (px[o] == 0 || s >= TreeKit.Count) continue;
                int wb = widths != null ? px[(n * n + i) * 4 + 2] : 0;
                double r = TreeKit.All[s].Radius * px[o + 1] * g.HStep * (wb != 0 ? wb / (double)WIDTH_STEP : 1);
                int bx = (int)Math.Floor(i % n * g.Res / GROW_BLOCK), by = (int)Math.Floor((n - 1 - i / n) * g.Res / GROW_BLOCK);
                outp[by * nb + bx] += (float)(px[o] / 255.0 * Math.PI * r * r * H2 * (widths != null && widths.Widen.Contains(s) ? widths.DrawArea : 1));
            }
            return outp;
        }
    }
}
