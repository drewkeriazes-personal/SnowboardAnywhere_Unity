using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The tree reads of TS pack/treeLines.ts TreeLines over a pack's baked lines (FEAT-334): where a generated stem stands
    /// off a line (placeStem, FEAT-333), the nearest line's rim for the crown lean (nearestLine, FEAT-373) and the glade
    /// trim level (trimAt, FEAT-303), bit for bit. The trench, berm, side hits and wear (the terrain and physics side) are
    /// U-22's; so is planning lines from the runs for a pack with no baked file. The segment grid's pad leaves out the side
    /// hits' extra reach (FEAT-381): none of these three reads look that far, so the answers are the same.
    /// </summary>
    public sealed class TreeLineIndex
    {
        const int LINE_SEG = 6;
        const double GRID = 16, EDGE = 0.9, TRENCH_WALL = 1.1, BERM_W = 1.2, STEM_GAP = 0.15, STEM_JITTER = 0.6, STEM_FAINT = 0.05;
        const double CANOPY_LO = 0.3, CANOPY_HI = 0.55;
        const double GLADE_FULL = 45, GLADE_NONE = 75, STRIP_FULL = 110, STRIP_NONE = 170, STRIP_K = 0.7;
        const double LINE_NEAR = 6, LINE_FAR = 22, LINE_TRIM = 1;
        const double TRIM_TILE = 256, TRIM_RES = 8;
        const int TRIM_N = (int)(TRIM_TILE / TRIM_RES) + 1;

        static readonly Dictionary<string, double> GladeLevel = new Dictionary<string, double>
        {
            { "expert", 1 }, { "freeride", 1 }, { "extreme", 1 }, { "advanced", 0.55 },
        };

        /// <summary>the corridors' segments, LINE_SEG floats each (ax, ay, bx, by, half-width, strength), float32 as TS</summary>
        readonly float[] seg;
        /// <summary>per segment: 1 where the forest gate does not apply (an entrance leaving a cat track)</summary>
        readonly bool[] open;
        public readonly int Count;
        readonly Dictionary<double, List<int>> grid = new Dictionary<double, List<int>>();
        /// <summary>every run's centreline segments: ax, ay, bx, by, run index, glade level</summary>
        readonly float[] runSeg;
        readonly Dictionary<double, List<int>> runGrid = new Dictionary<double, List<int>>();
        readonly Dictionary<double, float[]> trimTiles = new Dictionary<double, float[]>();
        readonly Func<double, double, double> canopy;
        readonly object trimLock = new object();

        /// <param name="canopy">the forest under a point, 0..1 (TS Pack.forestGate: the cover levels' forest share); null: none</param>
        public TreeLineIndex(List<RunFeature> runs, BakedTreeLines baked, Func<double, double, double> canopy)
        {
            this.canopy = canopy;
            var outp = new List<float>();
            var op = new List<bool>();
            foreach (var ln in baked.Lines)
            {
                var p = ln.P;
                int n = p.Length / 4;
                if (n < 2) continue;
                double s = 0;
                bool[] po = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    int o = i * 4;
                    // DetMath: the open stretch is measured as TS measures it, so the same stems stand
                    if (i > 0) s += DetMath.hypot(p[o] - p[o - 4], p[o + 1] - p[o - 3]);
                    po[i] = ln.Open is double m && m != 0 && !double.IsNaN(m) && s < m;
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    int o = i * 4;
                    if (!(p[o + 3] > 0.02)) continue;
                    outp.Add((float)p[o]); outp.Add((float)p[o + 1]); outp.Add((float)p[o + 4]); outp.Add((float)p[o + 5]);
                    outp.Add((float)p[o + 2]); outp.Add((float)p[o + 3]);
                    op.Add(po[i]);
                }
            }
            seg = outp.ToArray();
            open = op.ToArray();
            Count = seg.Length / LINE_SEG;
            for (int i = 0; i < Count; i++)
            {
                int o = i * LINE_SEG;
                Add(grid, GRID, i, seg[o], seg[o + 1], seg[o + 2], seg[o + 3], seg[o + 4] + EDGE + TRENCH_WALL + BERM_W);
            }

            var rs = new List<double>();
            for (int ri = 0; ri < runs.Count; ri++)
            {
                var r = runs[ri];
                var pts = r.Points;
                double g = r.Gladed ? 1 : GladeLevel.TryGetValue(r.Difficulty ?? "", out var lv) ? lv : 0;
                for (int i = 0; i + 1 < pts.Length; i++) { rs.Add(pts[i][0]); rs.Add(pts[i][1]); rs.Add(pts[i + 1][0]); rs.Add(pts[i + 1][1]); rs.Add(ri); rs.Add(g); }
            }
            runSeg = new float[rs.Count];
            for (int i = 0; i < rs.Count; i++) runSeg[i] = (float)rs[i];
            for (int i = 0; i < rs.Count / 6; i++)
            {
                int o = i * 6;
                Add(runGrid, TRIM_TILE, i, rs[o], rs[o + 1], rs[o + 2], rs[o + 3], STRIP_NONE);
            }
        }

        /// <summary>the pack's baked lines with its cover levels as the gate, or null (no baked file, or no cover to gate by: TS BUG-159 leaves the lines off)</summary>
        public static TreeLineIndex Of(PackReader pack)
        {
            var baked = pack.LoadTreeLines();
            if (baked == null || pack.Cover == null) return null;
            var cover = pack.Cover;
            bool loaded = false;
            // the cover levels load on the first gated read (only the lean reads the gate)
            return new TreeLineIndex(pack.Features.Runs, baked, (x, y) =>
            {
                if (!loaded) lock (cover) { foreach (var l in cover.Levels) if (!l.Loaded) l.Load(pack.Dir); loaded = true; }
                var t = coverTmp ??= new double[4];
                return cover.Sample(x, y, t) > 0 ? t[0] : 0;
            });
        }

        [ThreadStatic] static double[] coverTmp;

        static void Add(Dictionary<double, List<int>> cells, double size, int id, double ax, double ay, double bx, double by, double pad)
        {
            double x0 = Math.Floor((Math.Min(ax, bx) - pad) / size), x1 = Math.Floor((Math.Max(ax, bx) + pad) / size);
            double y0 = Math.Floor((Math.Min(ay, by) - pad) / size), y1 = Math.Floor((Math.Max(ay, by) + pad) / size);
            for (double cy = y0; cy <= y1; cy++)
                for (double cx = x0; cx <= x1; cx++)
                {
                    double k = cy * 100003 + cx;
                    if (!cells.TryGetValue(k, out var a)) cells[k] = a = new List<int>();
                    a.Add(id);
                }
        }

        List<int> At(double x, double y) => grid.TryGetValue(Math.Floor(y / GRID) * 100003 + Math.Floor(x / GRID), out var a) ? a : null;

        internal static double Smooth(double e0, double e1, double v)
        {
            double t = Math.Min(1, Math.Max(0, (v - e0) / (e1 - e0)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>squared distance from (px, py) to segment a-b</summary>
        static double SegD2(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
            double t = l2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / l2 : 0;
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            double ex = px - (ax + dx * t), ey = py - (ay + dy * t);
            return ex * ex + ey * ey;
        }

        /// <summary>TS treeLines.ts h01: an integer hash to 0..1</summary>
        static double H01(double a, double b, double c)
        {
            unchecked
            {
                // DetMath: TS's 32-bit hash ops
                long sum = (long)DetMath.imul(DetMath.toInt32(a), 374761393) + DetMath.imul(DetMath.toInt32(b), 668265263)
                    + DetMath.imul(DetMath.toInt32(c), 1442695041);
                uint h = (uint)sum;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / (double)0x1000000;
            }
        }

        double Gate(double x, double y) => canopy != null ? Smooth(CANOPY_LO, CANOPY_HI, canopy(x, y)) : 1;

        /// <summary>
        /// Where a generated stem planned at (x, y) stands, into out; false when it has nowhere to go. A stem in a trench, or
        /// within STEM_GAP of its rim, moves straight out to just past the rim (plus a seeded 0..STEM_JITTER m), to the nearer
        /// bank first, else the far one; it is left out only when both land in another line's trench.
        /// </summary>
        public bool PlaceStem(double x, double y, double[] o)
        {
            if (At(x, y) == null) { o[0] = x; o[1] = y; return true; }
            return PushOut(x, y, o, false) || PushOut(x, y, o, true);
        }

        bool PushOut(double x, double y, double[] o, bool flip)
        {
            o[0] = x; o[1] = y;
            var s = seg;
            // DetMath here and in the passes below: placed stems stand where TS's do, bit for bit
            double jit = STEM_JITTER * H01(DetMath.round(x * 16), DetMath.round(y * 16), 77);
            for (int pass = 0; pass < 4; pass++)
            {
                double px = o[0], py = o[1];
                var ids = At(px, py);
                double worst = 0, cx = 0, cy = 0, need = 0;
                int sg = -1;
                if (ids != null)
                    foreach (int id in ids)
                    {
                        int q = id * LINE_SEG;
                        if (s[q + 5] < STEM_FAINT) continue;
                        double r = s[q + 4] + TRENCH_WALL + STEM_GAP;
                        double ax = s[q], ay = s[q + 1], dx = s[q + 2] - ax, dy = s[q + 3] - ay, l2 = dx * dx + dy * dy;
                        double t = l2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / l2 : 0;
                        t = t < 0 ? 0 : t > 1 ? 1 : t;
                        double qx = ax + dx * t, qy = ay + dy * t, d = DetMath.hypot(px - qx, py - qy);
                        if (r - d > worst) { worst = r - d; cx = qx; cy = qy; need = r; sg = q; }
                    }
                if (sg < 0) return true;
                double ux = o[0] - cx, uy = o[1] - cy, l = DetMath.hypot(ux, uy);
                if (l > 1e-3) { ux /= l; uy /= l; }
                else
                {
                    double dx = s[sg + 2] - s[sg], dy = s[sg + 3] - s[sg + 1], dl = DetMath.orElse(DetMath.hypot(dx, dy), 1), side = jit < STEM_JITTER / 2 ? 1 : -1;
                    ux = -dy / dl * side; uy = dx / dl * side;
                }
                if (flip && pass == 0) { ux = -ux; uy = -uy; }
                o[0] = cx + ux * (need + jit); o[1] = cy + uy * (need + jit);
            }
            var last = At(o[0], o[1]);
            if (last != null)
                foreach (int id in last)
                {
                    int q = id * LINE_SEG;
                    double r = s[q + 4] + TRENCH_WALL;
                    if (s[q + 5] >= STEM_FAINT && SegD2(o[0], o[1], s[q], s[q + 1], s[q + 2], s[q + 3]) < r * r) return false;
                }
            return true;
        }

        /// <summary>
        /// FEAT-373: the line whose rim is nearest (x, y), of those not faint and within their trench and berm reach: into out
        /// the distance to its centreline (m), its half-width (m), its strength under the forest gate (an open stretch ungated)
        /// and the unit direction (pack) from (x, y) toward it. False when there is none.
        /// </summary>
        public bool NearestLine(double x, double y, double[] o)
        {
            var ids = At(x, y);
            const double pad = EDGE + TRENCH_WALL + BERM_W;
            if (ids == null) return false;
            var s = seg;
            double best = pad;
            bool op = false;
            foreach (int i in ids)
            {
                int q = i * LINE_SEG;
                double hw = s[q + 4];
                if (s[q + 5] < STEM_FAINT) continue;
                double ax = s[q], ay = s[q + 1], dx = s[q + 2] - ax, dy = s[q + 3] - ay, l2 = dx * dx + dy * dy;
                double t = l2 > 0 ? ((x - ax) * dx + (y - ay) * dy) / l2 : 0;
                t = t < 0 ? 0 : t > 1 ? 1 : t;
                // DetMath: the trim level at a line's rim matches TS's
                double qx = ax + dx * t - x, qy = ay + dy * t - y, d = DetMath.hypot(qx, qy);
                if (d - hw >= best) continue;
                best = d - hw; op = open[i];
                o[0] = d; o[1] = hw; o[2] = s[q + 5]; o[3] = d > 1e-6 ? qx / d : 0; o[4] = d > 1e-6 ? qy / d : 0;
            }
            if (best >= pad) return false;
            if (!op) o[2] *= Gate(x, y);
            return true;
        }

        /// <summary>FEAT-303: how far a tree's lower branches are trimmed here, 0..1 (thread safe)</summary>
        public double TrimAt(double x, double y)
        {
            double tx = Math.Floor(x / TRIM_TILE), ty = Math.Floor(y / TRIM_TILE), key = ty * 100003 + tx;
            float[] t;
            lock (trimLock)
                if (!trimTiles.TryGetValue(key, out t)) trimTiles[key] = t = TrimTile(tx, ty);
            double fx = (x - tx * TRIM_TILE) / TRIM_RES, fy = (y - ty * TRIM_TILE) / TRIM_RES;
            int ix = (int)Math.Min(TRIM_N - 2, Math.Floor(fx)), iy = (int)Math.Min(TRIM_N - 2, Math.Floor(fy));
            double ax = fx - ix, ay = fy - iy;
            int o = iy * TRIM_N + ix;
            return (t[o] * (1 - ax) + t[o + 1] * ax) * (1 - ay) + (t[o + TRIM_N] * (1 - ax) + t[o + TRIM_N + 1] * ax) * ay;
        }

        float[] TrimTile(double tx, double ty)
        {
            var outp = new float[TRIM_N * TRIM_N];
            double x0 = tx * TRIM_TILE, y0 = ty * TRIM_TILE;
            runGrid.TryGetValue(ty * 100003 + tx, out var ids);
            var rs = runSeg;
            for (int j = 0; j < TRIM_N; j++)
                for (int i = 0; i < TRIM_N; i++)
                {
                    double x = x0 + i * TRIM_RES, y = y0 + j * TRIM_RES;
                    double d1 = double.PositiveInfinity, r1 = -1, d2 = double.PositiveInfinity, glade = 0;
                    if (ids != null)
                        foreach (int q in ids)
                        {
                            int o = q * 6;
                            double d = Math.Sqrt(SegD2(x, y, rs[o], rs[o + 1], rs[o + 2], rs[o + 3])), r = rs[o + 4];
                            glade = Math.Max(glade, rs[o + 5] * (1 - Smooth(GLADE_FULL, GLADE_NONE, d)));
                            if (r == r1) { if (d < d1) d1 = d; continue; }
                            if (d < d1) { d2 = d1; d1 = d; r1 = r; } else if (d < d2) d2 = d;
                        }
                    outp[j * TRIM_N + i] = (float)Math.Max(glade, STRIP_K * (1 - Smooth(STRIP_FULL, STRIP_NONE, d1 + d2)));
                }
            var seen = new HashSet<int>();
            var s = seg;
            for (double gy = Math.Floor((y0 - LINE_FAR) / GRID); gy <= Math.Floor((y0 + TRIM_TILE + LINE_FAR) / GRID); gy++)
                for (double gx = Math.Floor((x0 - LINE_FAR) / GRID); gx <= Math.Floor((x0 + TRIM_TILE + LINE_FAR) / GRID); gx++)
                {
                    if (!grid.TryGetValue(gy * 100003 + gx, out var a)) continue;
                    foreach (int q in a)
                    {
                        if (!seen.Add(q)) continue;
                        int o = q * LINE_SEG;
                        double ax = s[o], ay = s[o + 1], bx = s[o + 2], by = s[o + 3], k = 1 / Math.Max(0.2, s[o + 5]);
                        double reach = LINE_FAR / k;
                        int i0 = (int)Math.Max(0, Math.Floor((Math.Min(ax, bx) - reach - x0) / TRIM_RES)), i1 = (int)Math.Min(TRIM_N - 1, Math.Ceiling((Math.Max(ax, bx) + reach - x0) / TRIM_RES));
                        int j0 = (int)Math.Max(0, Math.Floor((Math.Min(ay, by) - reach - y0) / TRIM_RES)), j1 = (int)Math.Min(TRIM_N - 1, Math.Ceiling((Math.Max(ay, by) + reach - y0) / TRIM_RES));
                        for (int j = j0; j <= j1; j++)
                            for (int i = i0; i <= i1; i++)
                            {
                                double d = Math.Sqrt(SegD2(x0 + i * TRIM_RES, y0 + j * TRIM_RES, ax, ay, bx, by)) * k;
                                if (d >= LINE_FAR) continue;
                                double v = LINE_TRIM * (1 - Smooth(LINE_NEAR, LINE_FAR, d));
                                int w = j * TRIM_N + i;
                                if (v > outp[w]) outp[w] = (float)v;
                            }
                    }
                }
            return outp;
        }
    }
}
