using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// One 1 km cell's decoded stand image and where it sits (TS world/trees/stands.ts StandGrid): RGBA, Size wide and
    /// 2 * Size tall, row 0 north. Top half per 4 m cell: stem chance (R), stand height (G), species (B); bottom half: ground
    /// height (R high byte, G low) and, with crown widths, the width factor (B).
    /// </summary>
    public sealed class StandGrid
    {
        public byte[] Px;
        public int Size;
        public double Res, MinX, MinY, ZBase, ZScale, HStep;

        public static StandGrid From(StandsMeta st, byte[] rgba, double minX, double minY) => new StandGrid
        {
            Px = rgba, Size = st.Size, Res = st.Res, MinX = minX, MinY = minY, ZBase = st.ZBase, ZScale = st.ZScale, HStep = st.HStep,
        };
    }

    /// <summary>FEAT-298: a pack's crown widths (TS world/trees/widths.ts), the draws the generator needs</summary>
    public sealed class CrownWidths
    {
        const int S_WIDTH = 29;

        public readonly CrownWidthsMeta Meta;
        /// <summary>B of a stand image's lower half: the width factor x this (0 = none, factor 1); the contract's widthStep</summary>
        public readonly int WidthStep;
        readonly bool[] widen = new bool[TreeSpecies.Count];

        CrownWidths(CrownWidthsMeta m, int widthStep)
        {
            Meta = m;
            WidthStep = widthStep;
            foreach (double s in m.Widen) if (s >= 0 && s < widen.Length && s == Math.Floor(s)) widen[(int)s] = true;
        }

        /// <summary>TS crownWidthsOf: the block, or null (record field 4 is then the species formula, nudged)</summary>
        public static CrownWidths Of(PackMeta meta, int widthStep)
        {
            var w = meta.Instances?.CrownWidths;
            return w != null && w.Widen != null && w.Open > 0 ? new CrownWidths(w, widthStep) : null;
        }

        public bool Widens(int species) => species >= 0 && species < widen.Length && widen[species];

        /// <summary>a widened tree's own width draw at (x, y); 1 for a species that does not widen</summary>
        public double Draw(int species, double x, double y) =>
            Widens(species) ? 1 - Meta.Jitter + 2 * Meta.Jitter * TreeSpecies.Hash01(x, y, S_WIDTH) : 1;

        /// <summary>E[draw^2], what the draw does to a widened species' mean crown area</summary>
        // MapPacker mirrors this (pipeline/tests/test_unity_twins.py): change it with a MapPacker PR.
        public double DrawArea => 1 + Meta.Jitter * Meta.Jitter / 3;

        /// <summary>the detected crowns' drawn area over their area at the species radii (1 in packs that predate it)</summary>
        public double CrownArea => Meta.CrownArea ?? 1;
    }

    /// <summary>
    /// Where a generated stem planned at (x, y) stands (TS TreeLines.placeStem, FEAT-333): writes it into out and returns
    /// true, or false to leave the stem out.
    /// </summary>
    public delegate bool StemPlacer(double x, double y, double[] out2);

    /// <summary>
    /// FEAT-074 / FEAT-337: the stems a cell's stand image asks for (TS world/trees/stands.ts generateStems), in clumps
    /// stretched down the fall line, and BUG-123's stem area per 100 m block (TS stemGrow.ts). Every draw is a hash of
    /// the 4 m cell's centre, so a cell generates the same stems every time and a lower density keeps a subset.
    /// </summary>
    public static class Stands
    {
        const int S_KEEP = 41, S_JX = 42, S_JY = 43, S_H = 44, S_SINGLE = 54, S_CN = 51, S_CX = 52, S_CY = 53;
        const double JITTER = 0.9, CLUMP_CELL = 20, CLUMP_PARENTS = 1, CLUMP_ALONG = 7, CLUMP_DOWN = 2, CLUMP_SINGLE = 0.2;
        const double CLUMP_REACH_E = 9, CLUMP_OPEN = 0.3, CLUMP_CLOSED = 0.85, CLUMP_PULL = 0.5, CLUMP_PULL_MAX = 1.6;

        static double SampleZ(StandGrid g, int i, int j)
        {
            int o = (g.Size * g.Size + i * g.Size + j) * 4, q = g.Px[o] * 256 + g.Px[o + 1];
            return q == 0 ? double.NaN : q / g.ZScale + g.ZBase;
        }

        /// <summary>the ground height (m) from the grid's 4 m samples: bilinear, else the nearest sample, else NaN</summary>
        static double GroundAt(StandGrid g, double x, double y)
        {
            int n = g.Size;
            double top = g.MinY + n * g.Res, fj = (x - g.MinX) / g.Res - 0.5, fi = (top - y) / g.Res - 0.5;
            int j0 = Math.Max(0, Math.Min(n - 2, (int)Math.Floor(fj))), i0 = Math.Max(0, Math.Min(n - 2, (int)Math.Floor(fi)));
            double tx = fj - j0, ty = fi - i0;
            double a = SampleZ(g, i0, j0), b = SampleZ(g, i0, j0 + 1), c = SampleZ(g, i0 + 1, j0), d = SampleZ(g, i0 + 1, j0 + 1);
            if (!double.IsNaN(a + b + c + d)) return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
            // DetMath: JS rounding picks TS's sample, so stems stand on TS's ground
            double own = SampleZ(g, Math.Max(0, Math.Min(n - 1, (int)DetMath.round(fi))),
                Math.Max(0, Math.Min(n - 1, (int)DetMath.round(fj))));
            if (!double.IsNaN(own)) return own;
            if (!double.IsNaN(a)) return a;
            if (!double.IsNaN(b)) return b;
            if (!double.IsNaN(c)) return c;
            return d;
        }

        /// <summary>FEAT-337: clump centres stretched down the fall line; At() averages about 1</summary>
        sealed class ClumpField
        {
            readonly List<double> c = new List<double>();
            readonly Dictionary<double, List<int>> cells = new Dictionary<double, List<int>>();
            readonly double norm;

            static double Key(double b, double a) => b * 100003 + a;

            public ClumpField(StandGrid g)
            {
                double margin = 3 * CLUMP_ALONG, size = g.Size * g.Res;
                double i0 = Math.Floor((g.MinX - margin) / CLUMP_CELL), i1 = Math.Floor((g.MinX + size + margin) / CLUMP_CELL);
                double j0 = Math.Floor((g.MinY - margin) / CLUMP_CELL), j1 = Math.Floor((g.MinY + size + margin) / CLUMP_CELL);
                for (double j = j0; j <= j1; j++)
                    for (double i = i0; i <= i1; i++)
                    {
                        double ox = i * CLUMP_CELL, oy = j * CLUMP_CELL, k = Math.Floor(TreeSpecies.Hash01(ox, oy, S_CN) * (2 * CLUMP_PARENTS + 1));
                        for (int q = 0; q < k; q++)
                        {
                            double x = ox + TreeSpecies.Hash01(ox + q, oy, S_CX) * CLUMP_CELL, y = oy + TreeSpecies.Hash01(ox, oy + q, S_CY) * CLUMP_CELL;
                            double gx = GroundAt(g, x + 6, y) - GroundAt(g, x - 6, y), gy = GroundAt(g, x, y + 6) - GroundAt(g, x, y - 6);
                            // DetMath: the seeded clump parents land where TS's do
                            double l = DetMath.hypot(gx, gy);
                            bool ok = !double.IsNaN(l) && !double.IsInfinity(l) && l > 1e-3;
                            int id = c.Count / 4;
                            c.Add(x); c.Add(y); c.Add(ok ? gx / l : 1); c.Add(ok ? gy / l : 0);
                            for (double b = Math.Floor((y - margin) / CLUMP_CELL); b <= Math.Floor((y + margin) / CLUMP_CELL); b++)
                                for (double a = Math.Floor((x - margin) / CLUMP_CELL); a <= Math.Floor((x + margin) / CLUMP_CELL); a++)
                                {
                                    if (!cells.TryGetValue(Key(b, a), out var list)) cells[Key(b, a)] = list = new List<int>();
                                    list.Add(id);
                                }
                        }
                    }
                norm = (CLUMP_CELL * CLUMP_CELL / CLUMP_PARENTS) / (2 * Math.PI * CLUMP_ALONG * CLUMP_DOWN);
            }

            List<int> ListAt(double x, double y) =>
                cells.TryGetValue(Key(Math.Floor(y / CLUMP_CELL), Math.Floor(x / CLUMP_CELL)), out var l) ? l : null;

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

        /// <summary>
        /// The generated stems of a cell at <paramref name="density"/> (0..1 of the stand's full density) as pack tree records
        /// (x, y, z, height, crown, species id), float32 as the TS Float32Array. The crown is 0 (the species' own) unless the
        /// pack has crown widths, when it is the radius to draw. <paramref name="place"/> moves a stem off a tree line.
        /// </summary>
        public static float[] Generate(StandGrid g, double density, SpeciesRule species, CrownWidths widths = null, StemPlacer place = null,
            bool clumps = true)
        {
            int n = g.Size;
            double res = g.Res, top = g.MinY + n * res;
            var px = g.Px;
            if (density <= 0) return new float[0];
            var field = clumps ? new ClumpField(g) : null;
            var keep = new List<int>();
            var at = new List<double>();
            var moved = new double[2];
            for (int i = 0, o = 0; i < n * n; i++, o += 4)
            {
                int p = px[o];
                if (p == 0) continue;
                double cx = g.MinX + (i % n + 0.5) * res, cy = top - (i / n + 0.5) * res;
                double chance = p / 255.0;
                if (field != null)
                {
                    double a = Math.Min(1, Math.Max(0, (CLUMP_CLOSED - chance) / (CLUMP_CLOSED - CLUMP_OPEN)));
                    chance = Math.Min(1, chance * (1 + a * (field.At(cx, cy) - 1)));
                }
                if (TreeSpecies.Hash01(cx, cy, S_KEEP) >= chance * density) continue;
                double x = cx + (TreeSpecies.Hash01(cx, cy, S_JX) - 0.5) * res * JITTER, y = cy + (TreeSpecies.Hash01(cx, cy, S_JY) - 0.5) * res * JITTER;
                double closed = 1 - Math.Min(1, Math.Max(0, (CLUMP_CLOSED - p / 255.0) / (CLUMP_CLOSED - CLUMP_OPEN)));
                if (field != null && closed > 0 && TreeSpecies.Hash01(cx, cy, S_SINGLE) >= CLUMP_SINGLE && field.Nearest(x, y, out double kx, out double ky))
                {
                    // DetMath: a seeded stem pulls toward its clump as TS's does
                    double dx = kx - x, dy = ky - y, l = DetMath.hypot(dx, dy), m = Math.Min(CLUMP_PULL_MAX, l * CLUMP_PULL) * closed;
                    if (l > 1e-3)
                    {
                        double nx = x + dx / l * m, ny = y + dy / l * m;
                        double jj = Math.Floor((nx - g.MinX) / res), ii = Math.Floor((top - ny) / res);
                        if (jj >= 0 && jj < n && ii >= 0 && ii < n && px[((int)ii * n + (int)jj) * 4] > 0) { x = nx; y = ny; }
                    }
                }
                if (place != null) { if (!place(x, y, moved)) continue; x = moved[0]; y = moved[1]; }
                keep.Add(i); at.Add(x); at.Add(y);
            }
            var outp = new float[keep.Count * 6];
            for (int k = 0; k < keep.Count; k++)
            {
                int i = keep[k], o = i * 4, b = k * 6;
                double x = at[k * 2], y = at[k * 2 + 1];
                double cx = g.MinX + (i % n + 0.5) * res, cy = top - (i / n + 0.5) * res;
                double z = GroundAt(g, x, y);
                // The height draw: MapPacker mirrors this (pipeline/tests/test_unity_twins.py): change it with a MapPacker PR.
                double h = px[o + 1] * g.HStep * (0.75 + 0.25 * TreeSpecies.Hash01(cx, cy, S_H));
                int s = px[o + 2];
                outp[b] = (float)x; outp[b + 1] = (float)y; outp[b + 2] = (float)(double.IsNaN(z) ? g.ZBase : z);
                outp[b + 3] = (float)h; outp[b + 5] = s;
                int wb = widths != null ? px[(n * n + i) * 4 + 2] : 0;
                outp[b + 4] = widths != null && s < TreeSpecies.Count
                    ? (float)(species.CrownRatio[s] * h * (wb != 0 ? wb / (double)widths.WidthStep : 1) * widths.Draw(s, x, y)) : 0;
            }
            return outp;
        }

        /// <summary>BUG-123: the growth block (m), the far ring's one factor, the most a crown grows (linear)</summary>
        public const double GrowBlock = 100, StemGrow = 2.2, GrowMax = 3;
        /// <summary>E[(0.75 + 0.25 u)^2]: a stem is drawn 0.75 to 1 times the stand height</summary>
        const double H2 = 0.75 * 0.75 + 0.75 * 0.25 + 0.25 * 0.25 / 3;

        /// <summary>BUG-123 (TS stemArea): the stems' crown area (m2, in expectation at full density) per 100 m block, row 0 south</summary>
        public static float[] Area(StandGrid g, SpeciesRule species, CrownWidths widths)
        {
            int n = g.Size, nb = (int)Math.Ceiling(n * g.Res / GrowBlock);
            var outp = new float[nb * nb];
            var px = g.Px;
            for (int i = 0, o = 0; i < n * n; i++, o += 4)
            {
                int s = px[o + 2];
                if (px[o] == 0 || s >= TreeSpecies.Count) continue;
                int wb = widths != null ? px[(n * n + i) * 4 + 2] : 0;
                double r = species.CrownRatio[s] * px[o + 1] * g.HStep * (wb != 0 ? wb / (double)widths.WidthStep : 1);
                int bx = (int)Math.Floor(i % n * g.Res / GrowBlock), by = (int)Math.Floor((n - 1 - i / n) * g.Res / GrowBlock);
                int at = by * nb + bx; // Float32Array +=: the sum in double, then rounded
                outp[at] = (float)(outp[at] + px[o] / 255.0 * Math.PI * r * r * H2 * (widths != null && widths.Widens(s) ? widths.DrawArea : 1));
            }
            return outp;
        }

        /// <summary>
        /// BUG-123 (TS growRatio): per record of a cell (<paramref name="d"/> records, <paramref name="cr"/> their drawn crown
        /// radii, the cell's south-west corner at minX, minY) its crown's squared growth less one at full Forest density:
        /// S / D of its block. The generated stems (records from <paramref name="from"/> on) get 0, the crowns outside
        /// <paramref name="bounds"/> (the far ring) StemGrow's. <paramref name="stems"/> is the cell's Area (empty: none; null:
        /// the pack has no stands, nothing grows).
        /// </summary>
        public static float[] GrowRatio(float[] d, float[] cr, int from, double minX, double minY, float[] stems, Box bounds, double crownArea)
        {
            int n = d.Length / 6;
            var outp = new float[n];
            if (stems == null) return outp;
            double ring = StemGrow * StemGrow / crownArea - 1;
            // DetMath: the stem grid's size, as TS rounds it
            int nb = (int)DetMath.round(Math.Sqrt(stems.Length));
            var crowns = new float[stems.Length];
            int BlockOf(int i) => Math.Min(nb - 1, Math.Max(0, (int)Math.Floor((d[i * 6 + 1] - minY) / GrowBlock))) * nb
                + Math.Min(nb - 1, Math.Max(0, (int)Math.Floor((d[i * 6] - minX) / GrowBlock)));
            bool Inside(int i) => d[i * 6] >= bounds.MinX && d[i * 6] <= bounds.MaxX && d[i * 6 + 1] >= bounds.MinY && d[i * 6 + 1] <= bounds.MaxY;
            if (nb > 0) for (int i = 0; i < from; i++) if (Inside(i)) { int b = BlockOf(i); crowns[b] = (float)(crowns[b] + Math.PI * cr[i] * cr[i]); }
            for (int i = 0; i < from; i++)
            {
                if (!Inside(i)) outp[i] = (float)ring;
                else if (nb > 0) { int b = BlockOf(i); outp[i] = (float)Math.Min(GrowMax * GrowMax - 1, stems[b] / (double)crowns[b]); }
            }
            return outp;
        }
    }
}
