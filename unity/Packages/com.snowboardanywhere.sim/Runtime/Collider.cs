using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// U-23: TS sim/Collider.ts. Spatial hash of vertical cylinders (tree trunks, rocks), walls, building footprints and
    /// brush for rider collisions. Cells are 8 m; lookups check the 3x3 neighbourhood. Entries are float arrays as the TS
    /// Float32Arrays are, every sum on them done in double, and each cell keeps its entries in insertion order, so queries
    /// answer as TS does in the same order. TS add's `into` (BUG-090, a view into one buffer per tree cell) has no C# twin:
    /// each entry is its own array.
    /// </summary>
    public sealed class Collider : ICollider
    {
        const double CELL = 8;
        /// <summary>BUG-090: floats per cylinder entry ([x, y, radius, zBase, zTop, kind, ground])</summary>
        public const int CYLINDER = 7;
        /// <summary>BUG-045: a rider this close above a wall's or building's top is standing on it, not in it (m)</summary>
        const double ON_TOP = 0.05;
        /// <summary>a stem thinner than this radius bends out of the way of a rider in the air (m)</summary>
        const double THIN_STEM = 0.05;

        /// <summary>Closed building footprint, counter-clockwise in x/y, for inside tests.</summary>
        sealed class Footprint
        {
            public double[][] pts;
            public double zBase, zTop;
        }

        readonly Dictionary<long, List<float[]>> cells = new Dictionary<long, List<float[]>>(); // [x, y, radius, zBase, zTop, kind, ground]
        readonly Dictionary<long, List<float[]>> brush = new Dictionary<long, List<float[]>>(); // [x, y, radius, zTop, drag]
        readonly Dictionary<long, List<float[]>> walls = new Dictionary<long, List<float[]>>(); // [x1, y1, x2, y2, zBase, zTop, ledge, realTop]
        readonly Dictionary<long, List<Footprint>> footprints = new Dictionary<long, List<Footprint>>();
        readonly Hit hit = new Hit { ground = double.NaN };

        static long cellOf(double v) => (long)Math.Floor(v / CELL);
        static long key(long cx, long cy) => (cx << 32) ^ (cy & 0xffffffffL);
        static long keyAt(double x, double y) => key(cellOf(x), cellOf(y));

        static List<T> cell<T>(Dictionary<long, List<T>> map, long k)
        {
            if (!map.TryGetValue(k, out var arr)) { arr = new List<T>(); map[k] = arr; }
            return arr;
        }

        /// <summary>Add a cylinder; returns its entry, which the caller may change in place (zBase [3], zTop [4]) or `remove`.
        /// `ground`: BUG-141, a rock's snow height at its centre, for its dome; NaN for everything else. `tapers`: a tree's
        /// trunk, marked by one more float past CYLINDER; it thins out over what stands above its foot (zBase + 1).</summary>
        public float[] add(double x, double y, double radius, double zBase, double zTop, int kind = 0, double ground = double.NaN,
            bool tapers = false)
        {
            var e = tapers
                ? new float[] { (float)x, (float)y, (float)radius, (float)zBase, (float)zTop, kind, (float)ground, 1 }
                : new float[] { (float)x, (float)y, (float)radius, (float)zBase, (float)zTop, kind, (float)ground };
            // BUG-154: the cell comes from the stored (float) x and y, as remove finds it
            cell(cells, keyAt(e[0], e[1])).Add(e);
            return e;
        }

        /// <summary>Remove a cylinder `add` returned (no-op when it was removed already).</summary>
        public void remove(float[] e)
        {
            long k = keyAt(e[0], e[1]);
            if (!cells.TryGetValue(k, out var arr) || !arr.Remove(e)) return;
            if (arr.Count == 0) cells.Remove(k);
        }

        /// <summary>BUG-082: remove the cylinders `add` returned for one owner (a tree or rock cell that unloads), and only
        /// those: other owners' cylinders in the same cells stay.</summary>
        public void removeAll(IEnumerable<float[]> list)
        {
            foreach (var e in list) remove(e);
        }

        /// <summary>BUG-082: how many cylinders the collider holds</summary>
        public int cylinderCount
        {
            get { int n = 0; foreach (var arr in cells.Values) n += arr.Count; return n; }
        }

        /// <summary>FEAT-159: brush, nothing to collide with but it slows a board riding through. Set zTop [3] in place as
        /// the snow buries it.</summary>
        public float[] addBrush(double x, double y, double radius, double zTop, double drag)
        {
            var e = new float[] { (float)x, (float)y, (float)radius, (float)zTop, (float)drag };
            cell(brush, keyAt(e[0], e[1])).Add(e); // BUG-154: as removeBrush finds it
            return e;
        }

        public void removeBrush(float[] e)
        {
            if (brush.TryGetValue(keyAt(e[0], e[1]), out var arr)) arr.Remove(e);
        }

        /// <summary>FEAT-159: 0..1 how much brush a board of half-width r at (x, y, z) is riding through: the strongest
        /// overlap, times the brush's drag and how far its top stands above the board (full from 0.4 m).</summary>
        public double brushAt(double x, double y, double z, double r)
        {
            if (brush.Count == 0) return 0;
            long cx = cellOf(x), cy = cellOf(y);
            double best = 0;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                if (!brush.TryGetValue(key(cx + i, cy + j), out var arr)) continue;
                foreach (var b in arr)
                {
                    double up = b[3] - z;
                    if (up <= 0) continue;
                    // DetMath: ColliderQueryTests holds brushAt to TS bit for bit
                    double reach = b[2] + r, d = DetMath.hypot(x - b[0], y - b[1]);
                    if (d >= reach) continue;
                    double v = b[4] * Math.Min(1, (reach - d) / (0.5 * b[2] + r)) * Math.Min(1, up / 0.4);
                    if (v > best) best = v;
                }
            }
            return best;
        }

        /// <summary>Add a vertical wall segment (a building edge or a railing), in every cell its bbox touches. `ledge` marks
        /// a building footprint's edge, whose top can be stepped or climbed onto.</summary>
        public float[] addWall(double x1, double y1, double x2, double y2, double zBase, double zTop, bool ledge = false)
        {
            var w = new float[] { (float)x1, (float)y1, (float)x2, (float)y2, (float)zBase, (float)zTop, ledge ? 1 : 0, (float)zTop };
            long cx0 = cellOf(Math.Min(x1, x2)), cx1 = cellOf(Math.Max(x1, x2));
            long cy0 = cellOf(Math.Min(y1, y2)), cy1 = cellOf(Math.Max(y1, y2));
            for (long cy = cy0; cy <= cy1; cy++) for (long cx = cx0; cx <= cx1; cx++) cell(walls, key(cx, cy)).Add(w);
            return w;
        }

        /// <summary>FEAT-073: switch a wall off or back on. An off wall's top drops below any rider; slot 7 keeps the real top.</summary>
        public void setWallActive(float[] w, bool on) { w[5] = on ? w[7] : float.NegativeInfinity; }

        /// <summary>Add a closed building footprint (counter-clockwise). Its edges become walls, and a point inside it is
        /// pushed out across the nearest edge instead of being held in by the walls.</summary>
        public void addFootprint(double[][] pts, double zBase, double zTop)
        {
            int n = pts.Length;
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % n];
                addWall(a[0], a[1], c[0], c[1], zBase, zTop, true);
                minX = Math.Min(minX, a[0]); maxX = Math.Max(maxX, a[0]); minY = Math.Min(minY, a[1]); maxY = Math.Max(maxY, a[1]);
            }
            var f = new Footprint { pts = pts, zBase = zBase, zTop = zTop };
            for (long cy = cellOf(minY); cy <= cellOf(maxY); cy++)
                for (long cx = cellOf(minX); cx <= cellOf(maxX); cx++) cell(footprints, key(cx, cy)).Add(f);
        }

        /// <summary>The footprint containing (x, y) at height z, or null.</summary>
        Footprint footprintAt(double x, double y, double z)
        {
            if (!footprints.TryGetValue(keyAt(x, y), out var arr)) return null;
            foreach (var f in arr) if (z < f.zTop - ON_TOP && z + 1.5 >= f.zBase && Geom2D.PointInPolygon(f.pts, x, y)) return f;
            return null;
        }

        /// <summary>BUG-045: the highest building top under (x, y) that a rider at height z can stand on: no more than `reach`
        /// above z and no more than 2 m below. -Infinity if none.</summary>
        public double floorAt(double x, double y, double z, double reach)
        {
            double best = double.NegativeInfinity;
            if (footprints.TryGetValue(keyAt(x, y), out var arr))
                foreach (var f in arr)
                    if (f.zTop <= z + reach && f.zTop >= z - 2 && f.zTop > best && Geom2D.PointInPolygon(f.pts, x, y)) best = f.zTop;
            return best;
        }

        /// <summary>Wall w's point nearest (x, y) as the fraction t along it, with its edge vector and squared length.</summary>
        static double nearestOnWall(float[] w, double x, double y, out double ex, out double ey, out double len2)
        {
            ex = (double)w[2] - w[0]; ey = (double)w[3] - w[1];
            double e2 = ex * ex + ey * ey;
            len2 = e2 > 0 ? e2 : 1e-6;
            return Math.Max(0, Math.Min(1, ((x - w[0]) * ex + (y - w[1]) * ey) / len2));
        }

        /// <summary>True when a rider at (x, y, z) would be inside a building, or within `clear` metres of a building wall,
        /// railing, trunk or rock. `clear` up to CELL is covered by the 3x3 lookup.</summary>
        public bool blocked(double x, double y, double z, double clear)
        {
            if (footprintAt(x, y, z) != null) return true;
            long cx = cellOf(x), cy = cellOf(y);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                long k = key(cx + i, cy + j);
                if (cells.TryGetValue(k, out var cyl))
                    foreach (var c in cyl)
                    {
                        if (z > c[4] || z + 1.5 < c[3]) continue;
                        if (Geom2D.Length(x - c[0], y - c[1]) < c[2] + clear) return true;
                    }
                if (walls.TryGetValue(k, out var ws))
                    foreach (var w in ws)
                    {
                        if (z > w[5] - ON_TOP || z + 1.5 < w[4]) continue;
                        double t = nearestOnWall(w, x, y, out double ex, out double ey, out _);
                        if (Geom2D.Length(x - w[0] - ex * t, y - w[1] - ey * t) < clear) return true;
                    }
            }
            return false;
        }

        /// <summary>BUG-141: the rideable rocks (kind 1 with a ground) as domes above the snow, H (the rock's top above the
        /// snow at its centre) times 1 - (d / R)^2, R its radius but at least `span`. `out.h` the highest dome here (0 off
        /// every rock), `gx`, `gy` its slope, and that rock's H, centre and dome radius.</summary>
        public RockDome rockDome(double x, double y, double span, RockDome @out)
        {
            @out.h = 0; @out.gx = 0; @out.gy = 0;
            long cx = cellOf(x), cy = cellOf(y);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                if (!cells.TryGetValue(key(cx + i, cy + j), out var cyl)) continue;
                foreach (var c in cyl)
                {
                    if (c[5] != 1 || float.IsNaN(c[6])) continue;
                    double R = Math.Max(c[2], span), dx = x - c[0], dy = y - c[1], d2 = dx * dx + dy * dy;
                    if (d2 >= R * R) continue;
                    double H = (double)c[4] - c[6], k = H / (R * R), h = H - k * d2;
                    if (h > @out.h) { @out.h = h; @out.gx = -2 * k * dx; @out.gy = -2 * k * dy; @out.H = H; @out.cx = c[0]; @out.cy = c[1]; @out.r = R; }
                }
            }
            return @out;
        }

        /// <summary>Cylinders (trunks, rocks) within r of (x, y): [x, y, radius, zBase, zTop, kind, ground]. r up to CELL.</summary>
        public List<float[]> near(double x, double y, double r, List<float[]> @out = null)
        {
            @out ??= new List<float[]>();
            @out.Clear();
            long cx = cellOf(x), cy = cellOf(y);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                if (cells.TryGetValue(key(cx + i, cy + j), out var cyl))
                    foreach (var c in cyl) if (Geom2D.Length(x - c[0], y - c[1]) < c[2] + r) @out.Add(c);
            return @out;
        }

        /// <summary>BUG-032: first obstacle on the segment a -> b, as a fraction 0..1 of the way from a; 1 when the line is
        /// clear. Trunks and rocks are padded by `pad` m; building walls count too. For the chase camera.</summary>
        public double segmentHit(double ax, double ay, double az, double bx, double by, double bz, double pad = 0.4)
        {
            double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            double best = 1;
            long cx0 = cellOf(Math.Min(ax, bx) - CELL), cx1 = cellOf(Math.Max(ax, bx) + CELL);
            long cy0 = cellOf(Math.Min(ay, by) - CELL), cy1 = cellOf(Math.Max(ay, by) + CELL);
            for (long cy = cy0; cy <= cy1; cy++) for (long cx = cx0; cx <= cx1; cx++)
            {
                long k = key(cx, cy);
                if (len2 > 1e-6 && cells.TryGetValue(k, out var cyl))
                    foreach (var c in cyl)
                    {
                        // where the line passes closest to the trunk, then step back to where it enters the padded circle
                        double r = c[2] + pad;
                        double t0 = ((c[0] - ax) * dx + (c[1] - ay) * dy) / len2;
                        double px = ax + dx * t0 - c[0], py = ay + dy * t0 - c[1];
                        double miss2 = px * px + py * py;
                        if (miss2 >= r * r) continue;
                        double t = t0 - Math.Sqrt((r * r - miss2) / len2);
                        if (t < 0 || t >= best) continue;
                        double z = az + (bz - az) * t;
                        if (z > c[4] || z < c[3]) continue; // passes over the top (a rock) or below the base
                        best = t;
                    }
                if (walls.TryGetValue(k, out var ws))
                    foreach (var w in ws)
                    {
                        double ex = (double)w[2] - w[0], ey = (double)w[3] - w[1];
                        double den = dx * ey - dy * ex;
                        if (Math.Abs(den) < 1e-9) continue;
                        double t = ((w[0] - ax) * ey - (w[1] - ay) * ex) / den;
                        double u = ((w[0] - ax) * dy - (w[1] - ay) * dx) / den;
                        if (t < 0 || t >= best || u < 0 || u > 1) continue;
                        double z = az + (bz - az) * t;
                        if (z > w[5] || z < w[4]) continue;
                        best = t;
                    }
            }
            return best;
        }

        /// <summary>how thick cylinder c is at height z for a rider in the air (m, its radius; 0: not in his way): a trunk tapers
        /// from its foot to nothing at its top, and a rock is ground a flying rider lands on, though a falling body stops on it</summary>
        static double AirRadius(float[] c, double z, Aloft aloft)
        {
            if (aloft == Aloft.Flying && !float.IsNaN(c[6])) return 0;
            if (c.Length <= CYLINDER) return c[2];
            double stem = c[2] * Math.Min(1, (c[4] - z) / ((double)c[4] - c[3] - 1));
            return stem < THIN_STEM ? 0 : stem;
        }

        /// <summary>Push a circle of radius r at (x, y, z) out of any cylinder or wall it overlaps; `aloft` for one off
        /// the snow (AirRadius). Returns the hit (one object, reused by every call) or null. Its lengths are DetMath:
        /// ColliderQueryTests holds the hit to TS bit for bit.</summary>
        public Hit resolve(double x, double y, double z, double r, Aloft aloft = Aloft.No)
        {
            Hit found = null;
            hit.inside = false; hit.ledge = false;
            // inside a building footprint (spawned, teleported or unloaded there): push out across the nearest edge. The
            // two-sided walls below would otherwise hold the rider in.
            var fp = footprintAt(x, y, z);
            if (fp != null)
            {
                var p = fp.pts;
                int n = p.Length;
                double bestD = double.PositiveInfinity, bx = x, by = y, bnx = 1, bny = 0;
                for (int i = 0; i < n; i++)
                {
                    double[] a = p[i], c = p[(i + 1) % n];
                    double ex = c[0] - a[0], ey = c[1] - a[1];
                    double e2 = ex * ex + ey * ey, len2 = e2 > 0 ? e2 : 1e-6;
                    double t = Math.Max(0, Math.Min(1, ((x - a[0]) * ex + (y - a[1]) * ey) / len2));
                    double px = a[0] + ex * t, py = a[1] + ey * t;
                    double d = DetMath.hypot(x - px, y - py);
                    if (d < bestD) { double l = Math.Sqrt(len2); bestD = d; bx = px; by = py; bnx = ey / l; bny = -ex / l; } // outward for CCW
                }
                x = bx + bnx * (r + 1e-3); y = by + bny * (r + 1e-3);
                set(x, y, bnx, bny, 0, fp.zTop, 0, double.NaN, false);
                hit.inside = true;
                found = hit;
            }
            long cx = cellOf(x), cy = cellOf(y);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                if (!cells.TryGetValue(key(cx + i, cy + j), out var arr)) continue;
                foreach (var c in arr)
                {
                    if (z > c[4] || z + 1.5 < c[3]) continue;
                    double radius = aloft == Aloft.No ? c[2] : AirRadius(c, z, aloft);
                    if (aloft != Aloft.No && radius <= 0) continue;
                    double dx = x - c[0], dy = y - c[1];
                    double d = DetMath.hypot(dx, dy);
                    double min = radius + r;
                    if (d < min)
                    {
                        double nx = d > 1e-4 ? dx / d : 1, ny = d > 1e-4 ? dy / d : 0;
                        x = c[0] + nx * min; y = c[1] + ny * min;
                        set(x, y, nx, ny, (int)c[5], c[4], c[2], c[6], false);
                        found = hit;
                    }
                }
            }
            // walls: push out along the segment normal
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                if (!walls.TryGetValue(key(cx + i, cy + j), out var arr)) continue;
                foreach (var w in arr)
                {
                    if (z > w[5] - ON_TOP || z + 1.5 < w[4]) continue;
                    double t = nearestOnWall(w, x, y, out double ex, out double ey, out double len2);
                    double px = w[0] + ex * t, py = w[1] + ey * t;
                    double dx = x - px, dy = y - py;
                    double d = DetMath.hypot(dx, dy);
                    if (d < r)
                    {
                        double nx, ny;
                        if (d > 1e-4) { nx = dx / d; ny = dy / d; }
                        else { double l = Math.Sqrt(len2); nx = ey / l; ny = -ex / l; }
                        x = px + nx * r; y = py + ny * r;
                        set(x, y, nx, ny, 0, w[5], 0, double.NaN, w[6] == 1);
                        found = hit;
                    }
                }
            }
            return found;
        }

        void set(double x, double y, double nx, double ny, int kind, double top, double radius, double ground, bool ledge)
        {
            hit.x = x; hit.y = y; hit.nx = nx; hit.ny = ny; hit.kind = kind; hit.top = top; hit.radius = radius; hit.ground = ground; hit.ledge = ledge;
        }
    }
}
