using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-333 / FEAT-334 / FEAT-381: the worn tree lines a pack bakes (meta.treeLines), as the physics reads them: the
    /// trench and berm they dig (`trenchAt`, part of the ground height) and how worn the snow is (`wornAt`, which also makes
    /// the line a mogul line). A port of the physics half of TS game/src/pack/treeLines.ts: the baked lines, the side-hit
    /// piles `finish` plans from the runs' braking, and the queries. Storage is float where TS keeps Float32Arrays (the
    /// segments, the piles, their reach, the runs), every sum in double. Not ported: planning lines from the runs for a pack
    /// with none baked, and the render side (trim, stem placement, nearest line); the FEAT-335 near index is a speed-up with
    /// the same answers, so the queries walk the segment grid cell instead.
    /// </summary>
    public sealed partial class TreeLines
    {
        const double FLAT_TAN = 0.2, STEEP_TAN = 0.36, PITCH_SPAN = 60;
        const double EDGE = 0.9;
        public const double LINE_MOGUL = 0.85, TRENCH_DEPTH = 1.0;
        const double CANOPY_LO = 0.3, CANOPY_HI = 0.55;
        const double TRENCH_WALL = 1.1, BERM_H = 0.15, BERM_W = 1.2;
        const double PILE_K0 = 0.015, PILE_K1 = 0.065, CURV_SPAN = 9, PILE_END_SIN = 0.3, PILE_FADE = 0.3;
        public const double PILE_H = 0.45, PILE_CAP = 0.6;
        const double PILE_SIZE = 0.6, PILE_SIZE_RANGE = 0.7, PILE_LEN = 8, PILE_LEN_RANGE = 14, PILE_GAP = 0.2, PILE_NONE = 0.15, PILE_W = 4.5;
        /// <summary>how far along the next segment a segment's pile past its end hands over to that segment's, m</summary>
        const double PILE_HANDOVER = 1;
        const double PILE_BRAKE = 0.35, PILE_AHEAD = 40, PILE_DROP0 = 0.05, PILE_DROP1 = 0.2, PILE_RUN_NEAR = 60, PILE_RUN_FAR = 170;
        const int LINE_SEG = 6; // floats per segment: ax, ay, bx, by, half-width, strength
        const double GRID = 16, TRIM_TILE = 256, STRIP_NONE = 170;

        /// <summary>integer hash to 0..1</summary>
        static double h01(int a, int b, int c) => (Moguls.hashBits(a, b, c) & 0xffffff) / (double)0x1000000;

        // segClosest's answer: how far along a-b the closest point is, and (px, py) less that point
        double segF, segEx, segEy;

        double segClosest(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
            double t = l2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / l2 : 0;
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            double ex = px - (ax + dx * t), ey = py - (ay + dy * t);
            segF = t; segEx = ex; segEy = ey;
            return ex * ex + ey * ey;
        }

        static long key(double x, double y, double cell) => (long)Math.Floor(y / cell) * 100003 + (long)Math.Floor(x / cell);

        /// <summary>
        /// a run's centreline downhill first, with its cumulative length (TS runLine). DetMath here and through the pile
        /// planning below: the lengths pick the hashed pile cells and the open stretch, which must land where TS's do.
        /// </summary>
        sealed class Line
        {
            public double[] z, s;
            public double len;
            public bool rev;
        }

        static double z(double[] q) => q.Length > 2 ? q[2] : double.NaN;

        static Line runLine(RunFeature r)
        {
            var p = r.Points;
            if (p == null || p.Length < 2) return null;
            bool rev = z(p[0]) < z(p[p.Length - 1]); // points without a z: NaN, as JS reads undefined
            int n = p.Length;
            var l = new Line { z = new double[n], s = new double[n], rev = rev };
            double px = 0, py = 0;
            for (int i = 0; i < n; i++)
            {
                var q = p[rev ? n - 1 - i : i];
                l.z[i] = z(q);
                if (i > 0) l.s[i] = l.s[i - 1] + DetMath.hypot(q[0] - px, q[1] - py);
                px = q[0]; py = q[1];
            }
            l.len = l.s[n - 1];
            return l.len > 20 ? l : null;
        }

        /// <summary>the run's pitch (downhill positive) round arc length s, over PITCH_SPAN m; DetMath, as it plans the piles</summary>
        static double pitchAt(Line l, double s)
        {
            double zAt(double q)
            {
                q = Math.Max(0, Math.Min(l.len, q));
                int i = 0;
                while (i + 2 < l.s.Length && l.s[i + 1] < q) i++;
                double sl = DetMath.orElse(l.s[i + 1] - l.s[i], 1), t = Math.Min(1, Math.Max(0, (q - l.s[i]) / sl));
                return l.z[i] + (l.z[i + 1] - l.z[i]) * t;
            }
            double a = Math.Max(0, s - PITCH_SPAN / 2), b = Math.Min(l.len, s + PITCH_SPAN / 2);
            return b - a > 1 ? (zAt(a) - zAt(b)) / (b - a) : 0;
        }

        /// <summary>the corridors' segments, LINE_SEG floats each</summary>
        float[] seg = new float[0];
        /// <summary>per segment: 1 where the forest gate does not apply (an entrance leaving the cat track)</summary>
        byte[] open = new byte[0];
        /// <summary>FEAT-381: per segment the side hit at its two ends, m (+ left of the line's direction); and its berm's reach</summary>
        float[] pile = new float[0], reach = new float[0];
        /// <summary>per segment: the next segment along its line, -1 at the line's end or a dropped point's gap</summary>
        int[] nextSeg = new int[0], prevSeg = new int[0];
        public int count { get; private set; }
        /// <summary>total length of the lines, m</summary>
        public double length { get; private set; }
        /// <summary>
        /// the side hit at each segment's start and end (two per segment, m, + left of the line's direction); segments run in
        /// the baked lines' order, one per point whose strength is over 0.02
        /// </summary>
        public ReadOnlySpan<float> Piles => pile;

        /// <summary>every run's centreline segments (ax, ay, bx, by) and, per segment, 0..1 how hard riders brake there</summary>
        readonly float[] runSeg, runBrake;
        readonly Dictionary<long, List<int>> runGrid = new Dictionary<long, List<int>>();
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        Func<double, double, double> canopy;

        sealed class Plan
        {
            public readonly List<double> x = new List<double>(), y = new List<double>(), w = new List<double>(), str = new List<double>();
            public readonly List<byte> open = new List<byte>();
        }

        /// <summary>the pack's baked lines, with the runs for where riders brake (the side hits); ready to query</summary>
        public TreeLines(IList<RunFeature> runs, BakedTreeLines baked)
        {
            var plans = new List<Plan>();
            foreach (var ln in baked.Lines)
            {
                var p = ln.P;
                int n = p.Length / 4;
                if (n < 2) continue;
                var plan = new Plan();
                double s = 0;
                for (int i = 0; i < n; i++)
                {
                    int o = i * 4;
                    // DetMath: compared with the baked open distance, as TS does
                    if (i > 0) s += DetMath.hypot(p[o] - p[o - 4], p[o + 1] - p[o - 3]);
                    plan.x.Add(p[o]); plan.y.Add(p[o + 1]); plan.w.Add(p[o + 2]); plan.str.Add(p[o + 3]);
                    plan.open.Add((byte)(ln.Open is double op && op != 0 && s < op ? 1 : 0));
                }
                plans.Add(plan);
            }
            var rs = new List<float>(); var brake = new List<float>();
            for (int ri = 0; ri < runs.Count; ri++)
            {
                var p = runs[ri].Points;
                var l = runLine(runs[ri]);
                for (int i = 0; i + 1 < p.Length; i++)
                {
                    rs.Add((float)p[i][0]); rs.Add((float)p[i][1]); rs.Add((float)p[i + 1][0]); rs.Add((float)p[i + 1][1]);
                    if (l == null) { brake.Add(0); continue; }
                    int j = l.rev ? p.Length - 2 - i : i;
                    double s = (l.s[j] + l.s[j + 1]) / 2, p1 = pitchAt(l, s + PILE_AHEAD);
                    brake.Add((float)(Geom2D.SmoothStep(pitchAt(l, s) - p1, PILE_DROP0, PILE_DROP1)
                        * (1 - Geom2D.SmoothStep(p1, FLAT_TAN, STEEP_TAN))));
                }
            }
            runSeg = rs.ToArray(); runBrake = brake.ToArray();
            for (int i = 0; i < runBrake.Length; i++)
                AddToGrid(runGrid, i, runSeg[i * 4], runSeg[i * 4 + 1], runSeg[i * 4 + 2], runSeg[i * 4 + 3], STRIP_NONE, TRIM_TILE);
            finish(plans);
        }

        static void AddToGrid(Dictionary<long, List<int>> g, int id, double ax, double ay, double bx, double by, double pad, double cell)
        {
            long x0 = (long)Math.Floor((Math.Min(ax, bx) - pad) / cell), x1 = (long)Math.Floor((Math.Max(ax, bx) + pad) / cell);
            long y0 = (long)Math.Floor((Math.Min(ay, by) - pad) / cell), y1 = (long)Math.Floor((Math.Max(ay, by) + pad) / cell);
            for (long cy = y0; cy <= y1; cy++)
                for (long cx = x0; cx <= x1; cx++)
                {
                    long k = cy * 100003 + cx;
                    if (!g.TryGetValue(k, out var a)) g[k] = a = new List<int>();
                    a.Add(id);
                }
        }

        void finish(List<Plan> plans)
        {
            var o = new List<float>(); var op = new List<byte>(); var pl = new List<float>(); var nx = new List<int>();
            var room = new Room(this, plans);
            for (int li = 0; li < plans.Count; li++)
            {
                var p = plans[li];
                var h = linePiles(p, li, room);
                for (int i = 0; i + 1 < p.x.Count; i++)
                    if (p.str[i] > 0.02)
                    {
                        nx.Add(i + 2 < p.x.Count && p.str[i + 1] > 0.02 ? nx.Count + 1 : -1);
                        o.Add((float)p.x[i]); o.Add((float)p.y[i]); o.Add((float)p.x[i + 1]); o.Add((float)p.y[i + 1]); o.Add((float)p.w[i]); o.Add((float)p.str[i]);
                        op.Add(p.open[i]); pl.Add(h[i]); pl.Add(h[i + 1]);
                    }
            }
            seg = o.ToArray(); open = op.ToArray(); pile = pl.ToArray(); nextSeg = nx.ToArray();
            prevSeg = new int[nextSeg.Length];
            for (int i = 0; i < prevSeg.Length; i++) prevSeg[i] = -1;
            for (int i = 0; i < nextSeg.Length; i++) if (nextSeg[i] >= 0) prevSeg[nextSeg[i]] = i;
            count = seg.Length / LINE_SEG;
            reach = new float[count];
            double len = 0;
            for (int i = 0; i < count; i++)
            {
                int k = i * LINE_SEG;
                len += Geom2D.Length(seg[k + 2] - (double)seg[k], seg[k + 3] - (double)seg[k + 1]);
                reach[i] = (float)(BERM_W + PILE_W * Math.Max(Math.Abs(pile[i * 2]), Math.Abs(pile[i * 2 + 1])));
                AddToGrid(grid, i, seg[k], seg[k + 1], seg[k + 2], seg[k + 3], seg[k + 4] + EDGE + TRENCH_WALL + (double)reach[i], GRID);
            }
            length = len;
        }

        /// <summary>FEAT-381: plan `p`'s side hit at each point (signed as `pile`); `li` seeds its piles</summary>
        float[] linePiles(Plan p, int li, Room room)
        {
            int n = p.x.Count;
            var h = new float[n];
            if (n < 3) return h;
            var X = p.x; var Y = p.y;
            // DetMath: these lengths pick the hashed pile cells (runLine)
            double len = 0;
            for (int i = 1; i < n; i++) len += DetMath.hypot(X[i] - X[i - 1], Y[i] - Y[i - 1]);
            int k = (int)Math.Max(1, DetMath.round(CURV_SPAN * (n - 1) / Math.Max(1, len)));
            double s = 0, c0 = 0, cLen = 0, size = 0;
            int cell = -1, bend = 0, bendSign = 0;
            bool skip = false;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) s += DetMath.hypot(X[i] - X[i - 1], Y[i] - Y[i - 1]);
                int a = Math.Max(0, i - k), b = Math.Min(n - 1, i + k);
                if (a == i || b == i) continue;
                double l0 = DetMath.hypot(X[i] - X[a], Y[i] - Y[a]), l1 = DetMath.hypot(X[b] - X[i], Y[b] - Y[i]);
                double turn = Math.Atan2((X[i] - X[a]) * (Y[b] - Y[i]) - (Y[i] - Y[a]) * (X[b] - X[i]), (X[i] - X[a]) * (X[b] - X[i]) + (Y[i] - Y[a]) * (Y[b] - Y[i]));
                double kappa = l0 + l1 > 0 ? turn / ((l0 + l1) / 2) : 0;
                int sign = kappa > 0 ? 1 : -1;
                if (Math.Abs(kappa) <= PILE_K0) { bendSign = 0; continue; }
                if (sign != bendSign) { bendSign = sign; bend++; skip = h01(li, bend, 31) < PILE_NONE; }
                if (skip) continue;
                while (s >= c0 + cLen)
                {
                    c0 += cLen; cell++;
                    cLen = PILE_LEN + PILE_LEN_RANGE * h01(li, cell, 32);
                    size = h01(li, cell, 33) < PILE_GAP ? 0 : PILE_SIZE + PILE_SIZE_RANGE * h01(li, cell, 34);
                }
                if (size == 0) continue;
                double v = PILE_H * size * Math.Sin(Math.PI * (s - c0) / cLen) * p.str[i]
                    * Geom2D.SmoothStep(Math.Abs(kappa), PILE_K0, PILE_K1)
                    * (1 + PILE_BRAKE * brakeAt(X[i], Y[i]));
                double top = Math.Min(PILE_CAP - BERM_H * p.str[i], v);
                double tx = X[b] - X[a], ty = Y[b] - Y[a], tl = Math.Max(1e-9, Geom2D.Length(tx, ty));
                top = Math.Min(top, room.PileRoom(li, s, X[i], Y[i], sign * ty / tl, -sign * tx / tl, p.w[i] + TRENCH_WALL));
                h[i] = (float)(-sign * top);
            }
            return h;
        }

        /// <summary>FEAT-381: 0..1 how hard riders brake at (x, y): the nearest run's, fading with the distance to it</summary>
        double brakeAt(double x, double y)
        {
            if (!runGrid.TryGetValue(key(x, y, TRIM_TILE), out var ids)) return 0;
            var rs = runSeg;
            double best = PILE_RUN_FAR * PILE_RUN_FAR, br = 0;
            foreach (int q in ids)
            {
                int o = q * 4;
                double d2 = segClosest(x, y, rs[o], rs[o + 1], rs[o + 2], rs[o + 3]);
                if (d2 < best) { best = d2; br = runBrake[q]; }
            }
            return br * (1 - Geom2D.SmoothStep(Math.Sqrt(best), PILE_RUN_NEAR, PILE_RUN_FAR));
        }

        /// <summary>the forest the lines are gated by (TS Pack.forestGate); without one they count everywhere</summary>
        public void setCanopy(Func<double, double, double> c) { canopy = c; }

        static readonly List<int> none = new List<int>();

        List<int> near(double x, double y) => grid.TryGetValue(key(x, y, GRID), out var ids) ? ids : none;

        double rawOpen;

        /// <summary>the line's raw weight here, 0..1, before the canopy gate; the open segments' share into rawOpen</summary>
        double rawAt(double x, double y)
        {
            rawOpen = 0;
            var s = seg;
            double w = 0;
            foreach (int i in near(x, y))
            {
                int o = i * LINE_SEG;
                double hw = s[o + 4], str = s[o + 5];
                if (str <= w && (open[i] == 0 || str <= rawOpen)) continue;
                double r = hw + EDGE, d2 = segClosest(x, y, s[o], s[o + 1], s[o + 2], s[o + 3]);
                if (d2 >= r * r) continue;
                double v = str * (1 - Geom2D.SmoothStep(Math.Sqrt(d2), hw * 0.5, r));
                if (v > w) w = v;
                if (open[i] != 0 && v > rawOpen) rawOpen = v;
            }
            return w;
        }

        /// <summary>
        /// FEAT-333: the height the snow is dug down (negative, TRENCH_DEPTH at full strength) or banked up (the berm and
        /// FEAT-381 side hits) by a tree line here, m, under the forest only (and on an entrance's open stretch)
        /// </summary>
        public double trenchAt(double x, double y)
        {
            var s = seg;
            double dig = 0, digOpen = 0, berm = 0, bermOpen = 0;
            foreach (int i in near(x, y))
            {
                int o = i * LINE_SEG;
                double hw = s[o + 4], str = s[o + 5];
                double rim = hw + TRENCH_WALL, r = rim + reach[i];
                double d2 = segClosest(x, y, s[o], s[o + 1], s[o + 2], s[o + 3]);
                if (d2 >= r * r) continue;
                double f = segF, ex = segEx, ey = segEy, dx = s[o + 2] - (double)s[o], dy = s[o + 3] - (double)s[o + 1], l2 = dx * dx + dy * dy;
                double d = Math.Sqrt(d2);
                double t = -TRENCH_DEPTH * str * Math.Min(1, (hw + 0.2) / 1.2) * (1 - Geom2D.SmoothStep(d, 0.3 * rim, rim));
                double pl = pile[i * 2] + (pile[i * 2 + 1] - (double)pile[i * 2]) * f;
                double ph = pl != 0 && d > 0 && l2 > 0
                    ? Math.Abs(pl) * Geom2D.SmoothStep(Geom2D.Sign(pl) * (dx * ey - dy * ex) / (Math.Sqrt(l2) * d), 0, PILE_END_SIN)
                        * pastEnd(i, f, x, y)
                    : 0;
                double bw = BERM_W + PILE_W * ph;
                double u = (d - rim + 0.3) / (bw + 0.3), sn = Math.Sin(Math.PI * u), b = u > 0 && u < 1 ? (BERM_H * str + ph) * (sn * sn) : 0;
                if (open[i] != 0) { if (t < digOpen) digOpen = t; if (b > bermOpen) bermOpen = b; }
                else { if (t < dig) dig = t; if (b > berm) berm = b; }
            }
            if (dig == 0 && berm == 0 && digOpen == 0 && bermOpen == 0) return 0;
            double g = dig != 0 || berm != 0 ? gate(x, y) : 0;
            double dd = Math.Min(dig * g, digOpen), bb = Math.Max(berm * g, bermOpen);
            return dd + bb * Math.Max(0, 1 + dd / Math.Min(PILE_FADE, Math.Max(BERM_H, bb)));
        }

        /// <summary>
        /// 1 unless (x, y) is past segment `i`'s end `f` (0 or 1) and beside the segment joined there, then fading to 0 over
        /// PILE_HANDOVER m along it: past its end a segment measures its pile round its end point, which puts the pile's
        /// foot further in than the next segment's own, over that segment's trench wall, where it sinks as a wall
        /// </summary>
        double pastEnd(int i, double f, double x, double y)
        {
            int j = f >= 1 ? nextSeg[i] : f <= 0 ? prevSeg[i] : -1;
            if (j < 0) return 1;
            int o = j * LINE_SEG;
            double ax = seg[o], ay = seg[o + 1], bx = seg[o + 2], by = seg[o + 3];
            if (f <= 0) { (ax, bx) = (bx, ax); (ay, by) = (by, ay); }
            double dx = bx - ax, dy = by - ay, l = Geom2D.Length(dx, dy);
            if (l <= 0) return 1;
            return 1 - Geom2D.SmoothStep(((x - ax) * dx + (y - ay) * dy) / l, 0, PILE_HANDOVER);
        }

        double gate(double x, double y) => canopy != null ? Geom2D.SmoothStep(canopy(x, y), CANOPY_LO, CANOPY_HI) : 1;

        /// <summary>a line under this share of its strength (faint, or gated off outside the forest) carries no assist</summary>
        const double AHEAD_FAINT = 0.05;

        /// <summary>
        /// The line whose trench (out to its rim) holds (x, y), the nearest centreline of those, walked from the
        /// closest point in the direction nearer the heading (hx, hy): the offset to it and its half-width, the point `aim`
        /// m along it, and the tightest radius over the next `ahead` m (the turn over a `window` m stretch) with how far
        /// along it starts. The walk follows the line's own segments and stops at its end or a dropped point's gap. False
        /// when no line holds the point.
        /// </summary>
        public bool ahead(double x, double y, double hx, double hy, double aim, double ahead, double window, LineAhead o)
        {
            var s = seg;
            int best = -1;
            double bestD2 = double.PositiveInfinity, bestF = 0;
            foreach (int i in near(x, y))
            {
                int k = i * LINE_SEG;
                double rim = s[k + 4] + TRENCH_WALL, d2 = segClosest(x, y, s[k], s[k + 1], s[k + 2], s[k + 3]);
                if (d2 >= rim * rim || d2 >= bestD2) continue;
                if (s[k + 5] * (open[i] != 0 ? 1 : gate(x, y)) < AHEAD_FAINT) continue;
                best = i; bestD2 = d2; bestF = segF;
            }
            if (best < 0) return false;
            int q = best * LINE_SEG;
            double dx = s[q + 2] - (double)s[q], dy = s[q + 3] - (double)s[q + 1];
            bool fwd = dx * hx + dy * hy >= 0;
            double cx = s[q] + dx * bestF, cy = s[q + 1] + dy * bestF;
            o.Offset = Math.Sqrt(bestD2); o.HalfWidth = s[q + 4];
            // the walk's points: the closest point, then each segment end in the walking direction
            var px = o.Px; var py = o.Py;
            int n = 0, at = best;
            px[n] = cx; py[n] = cy; n++;
            double walked = 0, reach = Math.Max(aim, ahead + window);
            while (n < px.Length)
            {
                int k = at * LINE_SEG;
                double ex = fwd ? s[k + 2] : s[k], ey = fwd ? s[k + 3] : s[k + 1];
                double l = Geom2D.Length(ex - px[n - 1], ey - py[n - 1]);
                if (l > 1e-6) { px[n] = ex; py[n] = ey; n++; walked += l; }
                if (walked >= reach) break;
                at = fwd ? nextSeg[at] : prevSeg[at];
                if (at < 0) break;
            }
            o.Points = n;
            // the aim point, and the tangent of the first stretch
            double run = 0;
            o.AimX = px[n - 1]; o.AimY = py[n - 1];
            for (int j = 1; j < n; j++)
            {
                double l = Geom2D.Length(px[j] - px[j - 1], py[j] - py[j - 1]);
                if (run + l >= aim)
                {
                    double t = (aim - run) / l;
                    o.AimX = px[j - 1] + (px[j] - px[j - 1]) * t; o.AimY = py[j - 1] + (py[j] - py[j - 1]) * t;
                    break;
                }
                run += l;
            }
            double tl = Math.Max(1e-9, Geom2D.Length(dx, dy)) * (fwd ? 1 : -1);
            o.Tx = dx / tl; o.Ty = dy / tl;
            // the tightest turn: the heading change from each stretch to the first one at least `window` m on
            o.Radius = double.PositiveInfinity; o.RadiusAt = 0;
            double sj = 0;
            for (int j = 0; j + 1 < n && sj <= ahead; j++)
            {
                double sk = sj, hj = Math.Atan2(px[j + 1] - px[j], py[j + 1] - py[j]);
                for (int k = j + 1; k + 1 < n; k++)
                {
                    sk += Geom2D.Length(px[k] - px[k - 1], py[k] - py[k - 1]);
                    if (sk - sj < window) continue;
                    double turn = Math.Abs(RiderMath.Wrap(Math.Atan2(px[k + 1] - px[k], py[k + 1] - py[k]) - hj));
                    double r = turn > 1e-6 ? (sk - sj) / turn : double.PositiveInfinity;
                    if (r < o.Radius) { o.Radius = r; o.RadiusAt = sj; }
                    break;
                }
                sj += Geom2D.Length(px[j + 1] - px[j], py[j + 1] - py[j]);
            }
            return true;
        }

        /// <summary>0..1 how worn the snow is here by a tree line (0 off them and outside the forest)</summary>
        public double wornAt(double x, double y)
        {
            double w = rawAt(x, y);
            return w > 0 ? Math.Max(w * gate(x, y), rawOpen) : 0;
        }
    }
}
