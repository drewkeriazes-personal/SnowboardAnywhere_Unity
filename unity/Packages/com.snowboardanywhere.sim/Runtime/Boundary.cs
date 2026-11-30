using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-305: the resort's outer edge, for the boundary rope and the out of bounds crossing (sim/Boundary.ts line for
    /// line; the design notes are there). From the pack's `features.boundary` when it has one, else the outline of its
    /// runs and lifts on a 10 m grid. Outer rings run counter-clockwise and holes clockwise, so in bounds is on the left
    /// of each span. A ring is x0, y0, x1, y1, ... closed (the last post links back to the first).
    /// </summary>
    public sealed class Boundary
    {
        const double CELL = 10; // m
        const double CLOSE = 200; // m: the closing radius (runs up to 2 x CLOSE apart join)
        const double MARGIN = 60; // m outside the run and lift lines
        const double MIN_AREA = 300000; // m2
        public const double SPACING = 12; // m between posts
        const double BUCKET = 64; // m: the span hash
        const double ROAD_PAD = 2; // m past a road's edge

        public readonly double[][] rings;
        /// <summary>"pack" or "runs"</summary>
        public readonly string source;
        /// <summary>per ring, per span (post i to post i + 1): 1 where there is no rope</summary>
        public readonly byte[][] open;
        /// <summary>the spans' hash: bucket key -> [ring index, post index] pairs</summary>
        readonly Dictionary<long, List<int>> hash = new Dictionary<long, List<int>>();
        readonly HashSet<long> seen = new HashSet<long>();

        static long key(double bx, double by) => ((long)bx + 32768) * 65536 + ((long)by + 32768);
        static double fl(double v) => Math.Floor(v / BUCKET);

        public Boundary(double[][] rings, string source)
        {
            this.rings = rings; this.source = source;
            open = rings.Select(r => new byte[r.Length / 2]).ToArray();
            for (int ri = 0; ri < rings.Length; ri++)
            {
                var r = rings[ri];
                int n = r.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    double x0 = Math.Min(r[2 * i], r[2 * j]), x1 = Math.Max(r[2 * i], r[2 * j]);
                    double y0 = Math.Min(r[2 * i + 1], r[2 * j + 1]), y1 = Math.Max(r[2 * i + 1], r[2 * j + 1]);
                    for (double by = fl(y0); by <= fl(y1); by++) for (double bx = fl(x0); bx <= fl(x1); bx++)
                    {
                        long k = key(bx, by);
                        if (!hash.TryGetValue(k, out var a)) hash[k] = a = new List<int>();
                        a.Add(ri); a.Add(i);
                    }
                }
            }
        }

        /// <summary>total rope length (m)</summary>
        public double length
        {
            get
            {
                double L = 0;
                foreach (var r in rings) { int n = r.Length / 2; for (int i = 0; i < n; i++) { int j = (i + 1) % n; L += Js.hypot(r[2 * j] - r[2 * i], r[2 * j + 1] - r[2 * i + 1]); } }
                return L;
            }
        }
        public int posts => rings.Sum(r => r.Length / 2);

        /// <summary>
        /// The rope crossed moving from (x0, y0) to (x1, y1): +1 out of bounds, -1 back in, 0 not crossed (or out and back
        /// in within the step). Meant for one frame's move; a long jump checks every bucket it spans.
        /// </summary>
        public double crossing(double x0, double y0, double x1, double y1)
        {
            double net = 0;
            seen.Clear();
            double bx0 = fl(Math.Min(x0, x1)), bx1 = fl(Math.Max(x0, x1));
            double by0 = fl(Math.Min(y0, y1)), by1 = fl(Math.Max(y0, y1));
            bool multi = bx0 != bx1 || by0 != by1;
            for (double by = by0; by <= by1; by++) for (double bx = bx0; bx <= bx1; bx++)
            {
                if (!hash.TryGetValue(key(bx, by), out var a)) continue;
                for (int k = 0; k < a.Count; k += 2)
                {
                    int ri = a[k], i = a[k + 1];
                    long id = ri * 10000000L + i;
                    if (open[ri][i] != 0) continue;
                    if (multi) { if (!seen.Add(id)) continue; } // one bucket (the usual frame) holds each span once

                    var r = rings[ri];
                    int n = r.Length / 2, j = (i + 1) % n;
                    double ax = r[2 * i], ay = r[2 * i + 1], ex = r[2 * j] - ax, ey = r[2 * j + 1] - ay;
                    double s0 = ex * (y0 - ay) - ey * (x0 - ax), s1 = ex * (y1 - ay) - ey * (x1 - ax);
                    if ((s0 > 0) == (s1 > 0)) continue;
                    // the move's line must separate the span's ends too
                    double mx = x1 - x0, my = y1 - y0;
                    double t0 = mx * (ay - y0) - my * (ax - x0), t1 = mx * (ay + ey - y0) - my * (ax + ex - x0);
                    if ((t0 > 0) == (t1 > 0)) continue;
                    net += s0 > 0 ? 1 : -1; // left (in) to right (out) is out
                }
            }
            return Js.sign(net);
        }

        /// <summary>The pack's polygon when it ships one, else the outline of its runs and lifts; null with nothing to go on.</summary>
        public static Boundary fromFeatures(Features f, Box bounds)
        {
            var given = f.Boundary.Where(b => b.Points != null && b.Points.Length >= 3).ToList();
            if (given.Count > 0)
            {
                // a ring inside an odd number of the others is a hole: wound clockwise, so it reads as out of bounds
                var hole = given.Select((b, i) => given.Where((o, j) => j != i && inPolygon(o.Points, b.Points[0][0], b.Points[0][1])).Count() % 2 == 1).ToList();
                var packRings = given.Select((b, i) =>
                {
                    var r = ccw(b.Points.SelectMany(p => new[] { p[0], p[1] }).ToArray());
                    return resample(hole[i] ? reverse(r) : r, SPACING);
                }).Where(r => r.Length >= 6).ToArray();
                if (packRings.Length > 0) return new Boundary(packRings, "pack").gaps(f);
            }
            var lines = new List<double[]>();
            foreach (var r in f.Runs) if (r.Points != null && r.Points.Length >= 2) lines.Add(r.Points.SelectMany(p => new[] { p[0], p[1] }).ToArray());
            foreach (var l in f.Lifts)
            {
                var s = l.Cable != null && l.Cable.Length >= 2 ? l.Cable : l.Stations;
                if (s != null && s.Length >= 2) lines.Add(s.SelectMany(p => new[] { p[0], p[1] }).ToArray());
            }
            if (lines.Count == 0) return null;
            var rings = outline(lines, bounds).Select(r => resample(ccw(chaikin(chaikin(r))), SPACING)).Where(r => r.Length >= 6).ToArray();
            return rings.Length > 0 ? new Boundary(rings, "runs").gaps(f) : null;
        }

        /// <summary>TS `r.width ?? 6`: the pack reader reads a missing width as 0</summary>
        static double roadWidth(RoadFeature r) => r.Width > 0 ? r.Width : 6;

        /// <summary>open the spans either side of a post inside a building footprint or within ROAD_PAD m of a road's edge</summary>
        Boundary gaps(Features f)
        {
            var items = new Dictionary<long, List<int>>(); // bucket -> indices: buildings b, roads ~r
            void put(double x0, double y0, double x1, double y1, int id)
            {
                for (double by = fl(y0); by <= fl(y1); by++) for (double bx = fl(x0); bx <= fl(x1); bx++)
                {
                    long k = key(bx, by);
                    if (!items.TryGetValue(k, out var a)) items[k] = a = new List<int>();
                    a.Add(id);
                }
            }
            for (int i = 0; i < f.Buildings.Count; i++)
            {
                var b = f.Buildings[i];
                if (b.Points.Length < 3) continue;
                double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
                foreach (var p in b.Points) { x0 = Math.Min(x0, p[0]); y0 = Math.Min(y0, p[1]); x1 = Math.Max(x1, p[0]); y1 = Math.Max(y1, p[1]); }
                put(x0, y0, x1, y1, i);
            }
            for (int i = 0; i < f.Roads.Count; i++)
            {
                var r = f.Roads[i];
                double pad = roadWidth(r) / 2 + ROAD_PAD;
                for (int p = 0; p + 1 < r.Points.Length; p++)
                {
                    double[] a = r.Points[p], b = r.Points[p + 1];
                    put(Math.Min(a[0], b[0]) - pad, Math.Min(a[1], b[1]) - pad, Math.Max(a[0], b[0]) + pad, Math.Max(a[1], b[1]) + pad, ~(i * 4096 + p));
                }
            }
            bool blocked(double x, double y)
            {
                if (!items.TryGetValue(key(fl(x), fl(y)), out var a)) return false;
                foreach (int id in a)
                {
                    if (id >= 0) { if (inPolygon(f.Buildings[id].Points, x, y)) return true; continue; }
                    int v = ~id, p = v % 4096;
                    var r = f.Roads[v / 4096];
                    double[] A = r.Points[p], B = r.Points[p + 1];
                    if (segDist(x, y, A[0], A[1], B[0], B[1]) < roadWidth(r) / 2 + ROAD_PAD) return true;
                }
                return false;
            }
            for (int ri = 0; ri < rings.Length; ri++)
            {
                var r = rings[ri];
                int n = r.Length / 2;
                var o = open[ri];
                for (int i = 0; i < n; i++) if (blocked(r[2 * i], r[2 * i + 1])) { o[i] = 1; o[(i + n - 1) % n] = 1; }
            }
            return this;
        }

        static bool inPolygon(double[][] pts, double x, double y)
        {
            bool c = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                double[] a = pts[i], b = pts[j];
                if ((a[1] > y) != (b[1] > y) && x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0]) c = !c;
            }
            return c;
        }

        static double segDist(double x, double y, double ax, double ay, double bx, double by)
        {
            double ex = bx - ax, ey = by - ay, L = ex * ex + ey * ey;
            double u = L > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * ex + (y - ay) * ey) / L)) : 0;
            return Js.hypot(x - ax - ex * u, y - ay - ey * u);
        }

        /// <summary>chamfer (3-4) distance in thirds of a cell from every cell where `seed` is 1</summary>
        static int[] chamfer(byte[] seed, int nx, int ny)
        {
            const int INF = 0x3fffffff;
            var d = new int[nx * ny];
            for (int i = 0; i < d.Length; i++) d[i] = seed[i] != 0 ? 0 : INF;
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i, v = d[k];
                if (i > 0) v = Math.Min(v, d[k - 1] + 3);
                if (j > 0) { v = Math.Min(v, d[k - nx] + 3); if (i > 0) v = Math.Min(v, d[k - nx - 1] + 4); if (i < nx - 1) v = Math.Min(v, d[k - nx + 1] + 4); }
                d[k] = v;
            }
            for (int j = ny - 1; j >= 0; j--) for (int i = nx - 1; i >= 0; i--)
            {
                int k = j * nx + i, v = d[k];
                if (i < nx - 1) v = Math.Min(v, d[k + 1] + 3);
                if (j < ny - 1) { v = Math.Min(v, d[k + nx] + 3); if (i < nx - 1) v = Math.Min(v, d[k + nx + 1] + 4); if (i > 0) v = Math.Min(v, d[k + nx - 1] + 4); }
                d[k] = v;
            }
            return d;
        }

        /// <summary>the 4-neighbours of cell k (-1 off the grid)</summary>
        static int[] nbs(int k, int nx, int ny)
        {
            int i = k % nx, j = (k - i) / nx;
            return new[] { i > 0 ? k - 1 : -1, i < nx - 1 ? k + 1 : -1, j > 0 ? k - nx : -1, j < ny - 1 ? k + nx : -1 };
        }

        /// <summary>the in bounds area of the lines on the grid, traced into rings (world metres, not yet smoothed)</summary>
        static List<double[]> outline(List<double[]> lines, Box b)
        {
            // two cells of padding on every side, so every outline closes
            double x0 = b.MinX - 2 * CELL, y0 = b.MinY - 2 * CELL;
            int nx = (int)Math.Ceiling((b.MaxX - b.MinX) / CELL) + 4, ny = (int)Math.Ceiling((b.MaxY - b.MinY) / CELL) + 4;
            var seed = new byte[nx * ny];
            foreach (var l in lines) for (int p = 0; p + 3 < l.Length; p += 2)
            {
                double ax = l[p], ay = l[p + 1], bx = l[p + 2], by = l[p + 3];
                int n = (int)Math.Max(1, Math.Ceiling(Js.hypot(bx - ax, by - ay) / (CELL / 2)));
                for (int s = 0; s <= n; s++)
                {
                    double i = Math.Floor((ax + (bx - ax) * s / n - x0) / CELL), j = Math.Floor((ay + (by - ay) * s / n - y0) / CELL);
                    if (i >= 2 && j >= 2 && i < nx - 2 && j < ny - 2) seed[(int)j * nx + (int)i] = 1;
                }
            }
            const double third = CELL / 3;
            var dIn = chamfer(seed, nx, ny);
            var @out = new byte[nx * ny];
            for (int k = 0; k < @out.Length; k++) @out[k] = (byte)(dIn[k] * third > CLOSE ? 1 : 0);
            for (int i = 0; i < nx; i++) { @out[i] = @out[i + nx] = @out[(ny - 1) * nx + i] = @out[(ny - 2) * nx + i] = 1; }
            for (int j = 0; j < ny; j++) { @out[j * nx] = @out[j * nx + 1] = @out[j * nx + nx - 1] = @out[j * nx + nx - 2] = 1; }
            var dOut = chamfer(@out, nx, ny);
            var inside = new byte[nx * ny];
            for (int k = 0; k < inside.Length; k++) inside[k] = (byte)(dOut[k] * third > CLOSE - MARGIN ? 1 : 0);
            // fill the holes: outside cells the border cannot reach
            var reach = new byte[nx * ny];
            var stack = new Stack<int>();
            stack.Push(0);
            reach[0] = 1;
            while (stack.Count > 0)
                foreach (int q in nbs(stack.Pop(), nx, ny))
                    if (q >= 0 && reach[q] == 0 && inside[q] == 0) { reach[q] = 1; stack.Push(q); }
            for (int k = 0; k < inside.Length; k++) if (reach[k] == 0) inside[k] = 1;
            // drop the small areas
            var label = new int[nx * ny];
            int next = 0;
            for (int k0 = 0; k0 < inside.Length; k0++)
            {
                if (inside[k0] == 0 || label[k0] != 0) continue;
                int id = ++next;
                var cells = new List<int> { k0 };
                label[k0] = id;
                for (int c = 0; c < cells.Count; c++)
                    foreach (int q in nbs(cells[c], nx, ny))
                        if (q >= 0 && inside[q] != 0 && label[q] == 0) { label[q] = id; cells.Add(q); }
                if (cells.Count * CELL * CELL < MIN_AREA) foreach (int k in cells) inside[k] = 0;
            }
            return march(inside, nx, ny).Select(r =>
            {
                var o = new double[r.Count];
                for (int i = 0; i < r.Count; i += 2) { o[i] = x0 + (r[i] + 0.5) * CELL; o[i + 1] = y0 + (r[i + 1] + 0.5) * CELL; }
                return o;
            }).ToList();
        }

        /// <summary>
        /// Marching squares on the cell centres: rings through the midpoints between inside and outside cells, in grid
        /// units (cell centre = integer). Every crossing midpoint belongs to exactly two squares, so the segments link into loops.
        /// </summary>
        static List<List<double>> march(byte[] v, int nx, int ny)
        {
            int H(int i, int j) => 2 * (j * nx + i);
            int V(int i, int j) => 2 * (j * nx + i) + 1;
            var link = new Dictionary<int, List<int>>();
            var order = new List<int>(); // TS Map iterates in insertion order
            void one(int a, int b)
            {
                if (!link.TryGetValue(a, out var l)) { link[a] = l = new List<int>(); order.Add(a); }
                l.Add(b);
            }
            void add(int a, int b) { one(a, b); one(b, a); }
            for (int j = 0; j < ny - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                int a = v[j * nx + i], b = v[j * nx + i + 1], c = v[(j + 1) * nx + i + 1], d = v[(j + 1) * nx + i];
                int code = a | (b << 1) | (c << 2) | (d << 3);
                if (code == 0 || code == 15) continue;
                int bot = H(i, j), right = V(i + 1, j), top = H(i, j + 1), left = V(i, j);
                switch (code)
                {
                    case 1: case 14: add(left, bot); break;
                    case 2: case 13: add(bot, right); break;
                    case 3: case 12: add(left, right); break;
                    case 4: case 11: add(right, top); break;
                    case 6: case 9: add(bot, top); break;
                    case 7: case 8: add(left, top); break;
                    case 5: add(left, bot); add(right, top); break; // a and c inside: kept apart (the flood fills are 4-connected)
                    case 10: add(bot, right); add(top, left); break; // b and d inside: kept apart
                }
            }
            var used = new HashSet<int>();
            var rings = new List<List<double>>();
            foreach (int start in order)
            {
                if (used.Contains(start)) continue;
                var ring = new List<double>();
                int prev = -1, cur = start;
                while (!used.Contains(cur))
                {
                    used.Add(cur);
                    int k = cur >> 1, i = k % nx, j = (k - i) / nx;
                    if ((cur & 1) != 0) { ring.Add(i); ring.Add(j + 0.5); } else { ring.Add(i + 0.5); ring.Add(j); }
                    var nb = link[cur];
                    int nxt;
                    if (nb[0] != prev) nxt = nb[0];
                    else if (nb.Count > 1) nxt = nb[1];
                    else break;
                    prev = cur; cur = nxt;
                }
                if (ring.Count >= 8) rings.Add(ring);
            }
            return rings;
        }

        static double[] chaikin(double[] r)
        {
            int n = r.Length / 2;
            var o = new double[n * 4];
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                double ax = r[2 * i], ay = r[2 * i + 1], bx = r[2 * j], by = r[2 * j + 1];
                o[4 * i] = 0.75 * ax + 0.25 * bx; o[4 * i + 1] = 0.75 * ay + 0.25 * by;
                o[4 * i + 2] = 0.25 * ax + 0.75 * bx; o[4 * i + 3] = 0.25 * ay + 0.75 * by;
            }
            return o;
        }

        /// <summary>counter-clockwise (positive area, x east y north)</summary>
        static double[] ccw(double[] r)
        {
            int n = r.Length / 2;
            double a = 0;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; a += r[2 * i] * r[2 * j + 1] - r[2 * j] * r[2 * i + 1]; }
            return a >= 0 ? r : reverse(r);
        }

        static double[] reverse(double[] r)
        {
            int n = r.Length / 2;
            var o = new double[r.Length];
            for (int i = 0; i < n; i++) { o[2 * i] = r[2 * (n - 1 - i)]; o[2 * i + 1] = r[2 * (n - 1 - i) + 1]; }
            return o;
        }

        /// <summary>posts every `step` m along the closed ring (the last span evened out)</summary>
        static double[] resample(double[] r, double step)
        {
            int n = r.Length / 2;
            double L = 0;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; L += Js.hypot(r[2 * j] - r[2 * i], r[2 * j + 1] - r[2 * i + 1]); }
            int m = (int)Math.Max(3, Js.round(L / step));
            double ds = L / m;
            var o = new double[m * 2];
            int seg = 0;
            double segStart = 0, segLen = Js.hypot(r[2] - r[0], r[3] - r[1]);
            for (int k = 0; k < m; k++)
            {
                double s = k * ds;
                while (s > segStart + segLen && seg < n - 1) { segStart += segLen; seg++; int jj = (seg + 1) % n; segLen = Js.hypot(r[2 * jj] - r[2 * seg], r[2 * jj + 1] - r[2 * seg + 1]); }
                int j = (seg + 1) % n;
                double u = segLen > 0 ? (s - segStart) / segLen : 0;
                o[2 * k] = r[2 * seg] + (r[2 * j] - r[2 * seg]) * u; o[2 * k + 1] = r[2 * seg + 1] + (r[2 * j + 1] - r[2 * seg + 1]) * u;
            }
            return o;
        }
    }
}
