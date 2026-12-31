using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The colliders the mazes use, from U-29's ColliderFeed (Game.Ride will reference this assembly to put the rider on a
    /// chair, so this one can't reference it back; they come in as its methods):
    /// `new LiftLineColliders { Wall = feed.Wall, SetWall = feed.SetWall, Blocked = feed.Collider.blocked }`.
    /// </summary>
    public sealed class LiftLineColliders
    {
        /// <summary>ColliderFeed.Wall: a rope span for the session</summary>
        public Func<double, double, double, double, double, double, float[]> Wall;
        /// <summary>ColliderFeed.SetWall: the setting turns the ropes off and on</summary>
        public Action<float[], bool> SetWall;
        /// <summary>Collider.blocked(x, y, z, clear): a trunk, rock or wall within `clear` m</summary>
        public Func<double, double, double, double, bool> Blocked;
    }

    /// <summary>
    /// FEAT-441 (U-52), TS world/LiftLines.ts (FEAT-073, BUG-061, BUG-150): lift-line mazes at the bottom of each chairlift.
    /// Parallel lanes of webbing and rope on short posts (2 to 4 lanes by capacity) merge before the red "wait here" line,
    /// then the blue "load here" line where the chair swings in. The lanes run straight back from the stop line until they
    /// are out from under the terminal, then bend (up to 150 degrees) toward the runs riders arrive from, keeping clear of
    /// every lift line, other maze, building, trunk and rock; funnel fences flare from the mouth. A name board stands at
    /// the front. Each rope span is a collider wall. Built once the 1 m ground under the maze has loaded, within 900 m.
    /// This file is the plan and the rules, engine-free; the meshes are LiftLines.Unity.cs.
    /// </summary>
    public sealed partial class LiftLines
    {
        const double LANE_W = 2.2, POST_GAP = 2.5, ROPE_H = 0.95, STOP = 3, MERGE = 4, FUNNEL = 22, FUNNEL_FLARE = 0.5;
        /// <summary>runs whose lower end is this close to the loading point feed the lift; their arrival point this far up them (m)</summary>
        const double FEED_R = 150, ARRIVE = 50, BUILD_R = 900;
        /// <summary>how far behind the loading point the chair terminal ends: 14 m long on the station node, plus 1 m clear</summary>
        const double TERM_BACK = LiftRuntime.LOAD_OFFSET + 7 + 1;
        /// <summary>straight lanes from the stop line before the bend: out from under the terminal</summary>
        internal const double STRAIGHT = TERM_BACK - STOP > 8 ? TERM_BACK - STOP : 8;
        /// <summary>half width of the corridor along a lift line the bent lanes keep out of (m)</summary>
        const double LINE_CLEAR = 4.5;
        internal const double BEND_PAD = 2.5, MOUTH_MIN = 4;
        const double MAX_TURN = 150 * Math.PI / 180, MIN_TURN = 12 * Math.PI / 180;
        /// <summary>a minority side whose flow is at least this share of the main side's gets its own funnel fence</summary>
        const double MINOR_SHARE = 0.3;

        /// <summary>where riders come to a lift from, unit directions (pack x, y) from its loading point; null for none</summary>
        public sealed class Arrivals { public double[] main, minor; }

        sealed class Maze
        {
            public LiftRuntime lift;
            public bool built;
            public double ux, uy, halfW, len, bx, by;
            public MazePath path;
            public List<double[]> gate;
            public Arrivals arrive;
            public List<double[][]> fences = new List<double[][]>();
        }

        /// <summary>
        /// a straight part of a lift line, its stations' ends included: its lower end, unit up the line, its length, and how much
        /// further it reaches on the riders' left (<see cref="LiftLine.downWider"/>)
        /// </summary>
        public struct Corridor
        {
            public double bx, by, ux, uy, len, wider;

            public bool Holds(double x, double y)
            {
                double dx = x - bx, dy = y - by, along = dx * ux + dy * uy, right = dx * uy - dy * ux;
                return along > -TERM_BACK + 0.01 && along < len + TERM_BACK && right < LINE_CLEAR && -right - wider < LINE_CLEAR;
            }
        }

        /// <summary>one rope of a maze, post to post (pack x, y): the orange outer webbing, or a thinner blue lane rope</summary>
        readonly struct RopeLine
        {
            public readonly IList<double[]> Points;
            public readonly bool Outer;
            public RopeLine(IList<double[]> points, bool outer) { Points = points; Outer = outer; }
        }

        readonly PackStream stream;
        readonly LiftLineColliders colliders;
        readonly List<Maze> mazes = new List<Maze>();
        readonly List<Corridor> lines = new List<Corridor>();
        readonly List<float[]> walls = new List<float[]>();
        public bool Enabled { get; private set; } = true;

        /// <param name="colliders">where the rope walls go and what the bends keep clear of; null for none</param>
        public LiftLines(PackStream stream, IReadOnlyList<LiftRuntime> lifts, LiftLineColliders colliders)
        {
            this.stream = stream;
            this.colliders = colliders;
            foreach (var l in lifts)
            {
                double bx = l.bottom[0], by = l.bottom[1], tx = l.top[0], ty = l.top[1];
                double d = Geom2D.Length(tx - bx, ty - by);
                lines.AddRange(Corridors(l));
                if (l.kind != LiftKind.chair || d < 50) continue; // gondolas load inside their station; surface lifts and carpets have no maze
                double cap = l.feature.Capacity ?? 2000;
                int lanes = cap > 2800 ? 4 : cap > 1800 ? 3 : 2;
                var (ux, uy) = l.UpAtBottom;
                mazes.Add(new Maze { lift = l, ux = ux, uy = uy, halfW = lanes * LANE_W / 2, len = 14 + lanes * 4, bx = bx, by = by });
            }
        }

        /// <summary>a corridor under each straight part of lift l, from its loading point to its unloading point</summary>
        public static IEnumerable<Corridor> Corridors(LiftRuntime l)
        {
            var c = LiftBends.Corners(l.feature);
            if (!l.upFromA) Array.Reverse(c);
            (c[0], c[c.Length - 1]) = (l.bottom, l.top);
            for (int i = 1; i < c.Length; i++)
            {
                double[] p = c[i - 1], u = LiftBends.Direction(p, c[i]);
                double len = Geom2D.Length(c[i][0] - p[0], c[i][1] - p[1]);
                if (len > 1) yield return new Corridor { bx = p[0], by = p[1], ux = u[0], uy = u[1], len = len, wider = l.downWider };
            }
        }

        /// <summary>
        /// Build the mazes within 900 m of (x, y) whose 1 m ground has loaded (TS maintain). Unlike TS, which waits for the
        /// terrain to load the fine tiles, this asks for the tiles under each maze itself; true while any are on their way.
        /// </summary>
        public bool Maintain(double x, double y)
        {
            if (!Enabled) return false;
            var fine = stream.Reader.Fine;
            if (fine == null) return false;
            bool waiting = false;
            foreach (var m in mazes)
            {
                if (m.built || Geom2D.Length(m.bx - x, m.by - y) > BUILD_R) continue;
                const double r = 90; // the longest maze, its bend and its funnel
                if (!stream.Request(fine, m.bx - r, m.by - r, m.bx + r, m.by + r)) { waiting = true; continue; }
                if (double.IsNaN(Ground(m.bx, m.by))) continue;
                if (m.path == null) Plan(m);
                var mouth = m.path.At(m.path.total, 0);
                if (double.IsNaN(Ground(mouth[0], mouth[1]))) continue;
                var ropes = Ropes(m);
                AddWalls(ropes);
                Draw(m, ropes);
                m.built = true;
            }
            return waiting;
        }

        double Ground(double x, double y)
        {
            var f = stream.Reader.Fine;
            return f != null && f.Contains(x, y) ? f.Sample(x, y) : double.NaN;
        }

        /// <summary>the 1 m ground, else the DEM: what the posts, ropes and their walls stand on</summary>
        double GroundOrDem(double x, double y)
        {
            double h = Ground(x, y);
            return double.IsNaN(h) ? stream.Reader.DemHeight(x, y) : h;
        }

        /// <summary>the meshes of a maze, its posts, ropes, painted lines and name board (Unity side)</summary>
        partial void Draw(Maze m, List<RopeLine> ropes);

        /// <summary>the mazes drawn or hidden with the setting (Unity side)</summary>
        partial void ShowMeshes(bool on);

        /// <summary>
        /// True when (x, y) is inside the corral or at the loading line of lift `l` (BUG-150: the gold ring boards anywhere
        /// already; this adds the corral where a long maze reaches past it). False without a built maze or with the setting off.
        /// </summary>
        public bool InGate(LiftRuntime l, double x, double y)
        {
            if (!Enabled) return false;
            var m = mazes.Find(q => q.lift == l);
            if (m == null || !m.built || m.gate == null) return false;
            return LineDist(m.gate, x, y) < m.halfW + 1.5;
        }

        public void SetEnabled(bool on)
        {
            Enabled = on;
            ShowMeshes(on);
            if (colliders?.SetWall != null) foreach (var w in walls) colliders.SetWall(w, on);
        }

        /// <summary>distance from (x, y) to a polyline with flat ends (a point past either end is out) and round joins</summary>
        static double LineDist(List<double[]> pts, double x, double y)
        {
            double best = double.PositiveInfinity;
            bool @out = false;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                double ax = pts[i][0], ay = pts[i][1], ex = pts[i + 1][0] - ax, ey = pts[i + 1][1] - ay;
                double e2 = ex * ex + ey * ey, l2 = e2 > 0 ? e2 : 1e-9;
                double t = ((x - ax) * ex + (y - ay) * ey) / l2, c = Math.Max(0, Math.Min(1, t));
                double d = Geom2D.Length(x - ax - ex * c, y - ay - ey * c);
                if (d < best) { best = d; @out = (i == 0 && t < 0) || (i + 2 == pts.Count && t > 1); }
            }
            return @out ? double.PositiveInfinity : best;
        }

        /// <summary>
        /// BUG-061: for each run whose lower end is within FEED_R of the loading point, the direction to the point ARRIVE m up
        /// it, weighted by its length; summed per side of the line, the bigger side is `main`.
        /// </summary>
        Arrivals ArrivalsOf(Maze m)
        {
            var acc = new[] { new double[3], new double[3] };
            foreach (var r in stream.Reader.Features.Runs)
            {
                if (r.Area || r.Points == null || r.Points.Length < 2) continue;
                var p = r.Points;
                int lowEnd = p[0][2] < p[p.Length - 1][2] ? 0 : p.Length - 1, step = lowEnd == 0 ? 1 : -1;
                var lo = p[lowEnd];
                if (Geom2D.Length(lo[0] - m.bx, lo[1] - m.by) > FEED_R) continue;
                double d = 0;
                int i = lowEnd;
                var q = lo;
                while (i + step >= 0 && i + step < p.Length && d < ARRIVE)
                {
                    var n = p[i + step];
                    d += Geom2D.Length(n[0] - q[0], n[1] - q[1]);
                    q = n; i += step;
                }
                if (q[2] <= lo[2]) continue;
                double len = 0;
                for (int k = 1; k < p.Length; k++) len += Geom2D.Length(p[k][0] - p[k - 1][0], p[k][1] - p[k - 1][1]);
                double vx = q[0] - m.bx, vy = q[1] - m.by, l = Geom2D.Length(vx, vy);
                if (l < 1) continue;
                double w = Math.Min(len, 2000);
                int side = vx * m.uy - vy * m.ux >= 0 ? 0 : 1;
                acc[side][0] += vx / l * w; acc[side][1] += vy / l * w; acc[side][2] += w;
            }
            var (a, b) = acc[0][2] >= acc[1][2] ? (acc[0], acc[1]) : (acc[1], acc[0]);
            double[] Unit(double[] v)
            {
                double l = Geom2D.Length(v[0], v[1]);
                return v[2] > 0 && l > 1e-3 * v[2] ? new[] { v[0] / l, v[1] / l } : null;
            }
            return new Arrivals { main = Unit(a), minor = b[2] >= MINOR_SHARE * a[2] ? Unit(b) : null };
        }

        /// <summary>BUG-061: the maze's shape (the first clear bend toward the arrivals, else straight back) and its funnel fences</summary>
        void Plan(Maze m)
        {
            m.arrive = ArrivalsOf(m);
            var turns = new List<double>();
            if (m.arrive.main != null)
            {
                double bx = -m.ux, by = -m.uy, ax = m.arrive.main[0], ay = m.arrive.main[1];
                double t = Math.Atan2(bx * ay - by * ax, bx * ax + by * ay);
                if (Math.Abs(t) >= MIN_TURN)
                {
                    t = Math.Sign(t) * Math.Min(Math.Abs(t), MAX_TURN);
                    turns.Add(t); turns.Add(t * 0.6);
                    if (Math.Abs(t) >= Math.PI / 2) turns.Add(-t); // the other side still opens uphill
                }
            }
            MazePath Make(double t) => new MazePath(m.bx, m.by, m.ux, m.uy, m.halfW, m.len, t);
            m.path = turns.Select(Make).FirstOrDefault(p => Clear(m, p)) ?? Make(0);
            m.gate = m.path.GateLine();
            m.fences = Fences(m, m.path);
        }

        /// <summary>the bent part of the lanes (past STRAIGHT) touches nothing</summary>
        bool Clear(Maze m, MazePath p)
        {
            int n = Math.Max(1, (int)Math.Ceiling(p.total - STRAIGHT)), k = (int)Math.Ceiling(2 * m.halfW + 1);
            for (int i = 1; i <= n; i++)
            {
                double s = STRAIGHT + (p.total - STRAIGHT) * i / n;
                for (int j = 0; j <= k; j++)
                {
                    var q = p.At(s, -m.halfW - 0.5 + (2 * m.halfW + 1) * j / k);
                    if (Blocked(m, q[0], q[1])) return false;
                }
            }
            return true;
        }

        /// <summary>(x, y) is in a lift line's corridor, in another planned maze, or within 0.5 m of a trunk, rock or wall</summary>
        bool Blocked(Maze m, double x, double y)
        {
            foreach (var c in lines) if (c.Holds(x, y)) return true;
            foreach (var o in mazes) if (o != m && o.gate != null && LineDist(o.gate, x, y) < o.halfW + 1) return true;
            return colliders?.Blocked != null && colliders.Blocked(x, y, stream.Reader.DemHeight(x, y), 0.5);
        }

        /// <summary>funnel fences from the two mouth corners, flaring toward the arrivals, stopping short of anything in the way</summary>
        List<double[][]> Fences(Maze m, MazePath p)
        {
            var dir = p.Dir(p.total);
            double tx = dir[0], ty = dir[1], nx = ty, ny = -tx;
            var o = new List<double[][]>();
            foreach (int so in new[] { -1, 1 })
            {
                var a = p.At(p.total, so * m.halfW);
                var minor = m.arrive?.minor;
                var F = m.arrive?.main ?? new[] { tx, ty };
                if (minor != null && (nx * minor[0] + ny * minor[1]) * so > 0) F = minor;
                double fa = F[0] * tx + F[1] * ty, fo = (F[0] * nx + F[1] * ny) * so;
                double la = Math.Max(Math.Max(fa, -fo), 0.15), lo = Math.Max(fo, 0) + FUNNEL_FLARE, l = Geom2D.Length(la, lo);
                double dx = (tx * la + nx * so * lo) / l, dy = (ty * la + ny * so * lo) / l;
                int len = 0;
                while (len < FUNNEL && !Blocked(m, a[0] + dx * (len + 1), a[1] + dy * (len + 1))) len++;
                if (len >= 3) o.Add(new[] { a, new[] { a[0] + dx * len, a[1] + dy * len } });
            }
            return o;
        }

        /// <summary>
        /// The maze's ropes in drawing order: the outer webbing the full length, the lane ropes stopping MERGE m short of the
        /// stop line so the lanes merge, then the funnel fences.
        /// </summary>
        List<RopeLine> Ropes(Maze m)
        {
            var p = m.path;
            double halfW = m.halfW;
            int lanes = (int)Math.Floor(2 * halfW / LANE_W + 0.5);
            var o = new List<RopeLine>();
            foreach (int s in new[] { -1, 1 }) o.Add(new RopeLine(p.Line(0, p.total, s * halfW, POST_GAP), true));
            for (int i = 1; i < lanes; i++) o.Add(new RopeLine(p.Line(MERGE, p.total, -halfW + i * LANE_W, POST_GAP), false));
            foreach (var f in m.fences)
            {
                double[] a = f[0], b = f[1];
                int n = Math.Max(1, (int)Math.Floor(Geom2D.Length(b[0] - a[0], b[1] - a[1]) / POST_GAP + 0.5));
                var pts = new List<double[]>();
                for (int i = 0; i <= n; i++) pts.Add(new[] { a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n });
                o.Add(new RopeLine(pts, true));
            }
            return o;
        }

        /// <summary>a collider wall along each rope span, from 0.3 m under the lower rope end to 0.2 m over the higher</summary>
        void AddWalls(List<RopeLine> ropes)
        {
            if (colliders?.Wall == null) return;
            foreach (var r in ropes)
            {
                var pts = r.Points;
                double px = pts[0][0], py = pts[0][1], pz = GroundOrDem(px, py) + ROPE_H;
                for (int i = 1; i < pts.Count; i++)
                {
                    double x = pts[i][0], y = pts[i][1], z = GroundOrDem(x, y) + ROPE_H;
                    walls.Add(colliders.Wall(px, py, x, y, Math.Min(pz, z) - ROPE_H - 0.3, Math.Max(pz, z) + 0.2));
                    px = x; py = y; pz = z;
                }
            }
        }
    }

    /// <summary>
    /// BUG-061: a maze's centre line from the stop line (s = 0) to the mouth (s = total): STRAIGHT m back down the cable
    /// line, an arc of `turn` rad (counter-clockwise positive, seen from above), then straight to the mouth. `At(s, o)` is
    /// the point o m to the side of the centre line (pack x, y).
    /// </summary>
    public sealed class MazePath
    {
        public readonly double bx, by, ux, uy, halfW, turn, total, R;
        readonly double arc;

        public MazePath(double bx, double by, double ux, double uy, double halfW, double len, double turn)
        {
            this.bx = bx; this.by = by; this.ux = ux; this.uy = uy; this.halfW = halfW; this.turn = turn;
            R = halfW + LiftLines.BEND_PAD;
            arc = Math.Abs(turn) * R;
            total = Math.Max(len, turn != 0 ? LiftLines.STRAIGHT + arc + LiftLines.MOUTH_MIN : 0);
        }

        /// <summary>unit tangent at s, from the stop line toward the mouth</summary>
        public double[] Dir(double s)
        {
            double phi = s <= LiftLines.STRAIGHT || turn == 0 ? 0 : Math.Sign(turn) * Math.Min(s - LiftLines.STRAIGHT, arc) / R;
            double c = Math.Cos(phi), n = Math.Sin(phi), bx = -ux, by = -uy;
            return new[] { bx * c - by * n, bx * n + by * c };
        }

        public double[] At(double s, double o)
        {
            double bx = -ux, by = -uy;
            double x = this.bx - ux * 3, y = this.by - uy * 3; // 3: STOP
            var t = Dir(s);
            if (s <= LiftLines.STRAIGHT || turn == 0) { x += bx * s; y += by * s; }
            else
            {
                double g = Math.Sign(turn);
                // the arc's centre is R to the inside of the bend from where it starts
                double cx = x + bx * LiftLines.STRAIGHT - g * R * by, cy = y + by * LiftLines.STRAIGHT + g * R * bx;
                x = cx + g * R * t[1]; y = cy - g * R * t[0];
                double past = s - LiftLines.STRAIGHT - arc;
                if (past > 0) { x += t[0] * past; y += t[1] * past; }
            }
            return new[] { x + t[1] * o, y - t[0] * o };
        }

        /// <summary>points every ~`gap` m from s0 to s1 at offset o, both ends included</summary>
        public List<double[]> Line(double s0, double s1, double o, double gap)
        {
            int n = Math.Max(1, (int)Math.Ceiling((s1 - s0) / gap));
            var r = new List<double[]>();
            for (int i = 0; i <= n; i++) r.Add(At(s0 + (s1 - s0) * i / n, o));
            return r;
        }

        /// <summary>the centre line from the gate's front (LOAD_OFFSET / 2 ahead of the loading point) to 1 m past the mouth</summary>
        public List<double[]> GateLine()
        {
            var pts = new List<double[]> { new[] { bx + ux * LiftRuntime.LOAD_OFFSET * 0.5, by + uy * LiftRuntime.LOAD_OFFSET * 0.5 } };
            pts.AddRange(Line(0, total, 0, 1));
            var t = Dir(total);
            var e = pts[pts.Count - 1];
            pts.Add(new[] { e[0] + t[0], e[1] + t[1] });
            return pts;
        }
    }
}
