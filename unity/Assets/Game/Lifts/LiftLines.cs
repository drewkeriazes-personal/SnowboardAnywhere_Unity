using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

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
    /// </summary>
    public sealed class LiftLines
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
        static readonly Color C_POST = new Color(0.18f, 0.19f, 0.21f), C_OUTER = new Color(0.95f, 0.45f, 0.08f), C_INNER = new Color(0.12f, 0.33f, 0.75f),
            C_LOAD = new Color(0.1f, 0.25f, 0.7f), C_WAIT = new Color(0.8f, 0.12f, 0.1f);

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

        /// <summary>a lift line's corridor: bottom (loading point), unit up the line, rideable length</summary>
        struct Corridor { public double bx, by, ux, uy, len; }

        public readonly GameObject Root = new GameObject("lift lines");
        readonly PackStream stream;
        readonly LiftLineColliders colliders;
        readonly List<Maze> mazes = new List<Maze>();
        readonly List<Corridor> lines = new List<Corridor>();
        readonly List<float[]> walls = new List<float[]>();
        readonly Material mat;
        public bool Enabled { get; private set; } = true;

        public LiftLines(PackStream stream, IReadOnlyList<LiftRuntime> lifts, LiftLineColliders colliders, Transform parent = null)
        {
            this.stream = stream;
            this.colliders = colliders;
            Root.transform.SetParent(parent, false);
            mat = new Material(Resources.Load<Shader>("Lift"));
            mat.SetFloat("_Metallic", 0);
            mat.SetFloat("_Smoothness", 0.2f);
            foreach (var l in lifts)
            {
                double bx = l.bottom[0], by = l.bottom[1], tx = l.top[0], ty = l.top[1];
                double d = Geom2D.Length(tx - bx, ty - by);
                if (d > 1) lines.Add(new Corridor { bx = bx, by = by, ux = (tx - bx) / d, uy = (ty - by) / d, len = d });
                if (l.kind != LiftKind.chair || d < 50) continue; // gondolas load inside their station; surface lifts and carpets have no maze
                double cap = l.feature.Capacity ?? 2000;
                int lanes = cap > 2800 ? 4 : cap > 1800 ? 3 : 2;
                mazes.Add(new Maze { lift = l, ux = (tx - bx) / d, uy = (ty - by) / d, halfW = lanes * LANE_W / 2, len = 14 + lanes * 4, bx = bx, by = by });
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
                Build(m);
                m.built = true;
            }
            return waiting;
        }

        double Ground(double x, double y)
        {
            var f = stream.Reader.Fine;
            return f != null && f.Contains(x, y) ? f.Sample(x, y) : double.NaN;
        }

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
            Root.SetActive(on);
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
            foreach (var c in lines)
            {
                double dx = x - c.bx, dy = y - c.by, along = dx * c.ux + dy * c.uy;
                if (along > -TERM_BACK + 0.01 && along < c.len + TERM_BACK && Math.Abs(dx * c.uy - dy * c.ux) < LINE_CLEAR) return true;
            }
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

        // ---------------------------------------------------------------- the mesh

        void Build(Maze m)
        {
            var pos = new List<Vector3>();
            var nor = new List<Vector3>();
            var col = new List<Color>();
            var idx = new List<int>();
            var origin = WorldFrame.ToUnity(m.bx, m.by, Ground(m.bx, m.by));
            double G(double x, double y) { double h = Ground(x, y); return double.IsNaN(h) ? stream.Reader.DemHeight(x, y) : h; }
            // a box stretched from p to q (pack x, y, z), w wide and h tall, on its base
            void Beam(double[] p, double[] q, double w, double h, Color c)
            {
                double dx = q[0] - p[0], dy = q[1] - p[1], dz = q[2] - p[2];
                double dLen = Geom2D.Length(dx, dy), l = dLen > 0 ? dLen : 1e-6, sx = -dy / l * w / 2, sy = dx / l * w / 2;
                var v = new[] { new[] { p[0] - sx, p[1] - sy, p[2] }, new[] { p[0] + sx, p[1] + sy, p[2] }, new[] { q[0] + sx, q[1] + sy, q[2] }, new[] { q[0] - sx, q[1] - sy, q[2] } };
                var top = v.Select(a => new[] { a[0], a[1], a[2] + h }).ToArray();
                var faces = new (double[][] quad, double[] n)[]
                {
                    (new[] { top[0], top[1], top[2], top[3] }, new double[] { 0, 0, 1 }),
                    (new[] { v[1], v[2], top[2], top[1] }, new[] { -dy / l, dx / l, 0 }),
                    (new[] { v[3], v[0], top[0], top[3] }, new[] { dy / l, -dx / l, 0 }),
                    (new[] { v[0], v[1], top[1], top[0] }, new[] { -dx / l, -dy / l, -dz / l }),
                    (new[] { v[2], v[3], top[3], top[2] }, new[] { dx / l, dy / l, dz / l }),
                };
                foreach (var (quad, n) in faces)
                {
                    int i0 = pos.Count;
                    foreach (var a in quad) { pos.Add(WorldFrame.ToUnity(a[0], a[1], a[2]) - origin); nor.Add(WorldFrame.Dir(n)); col.Add(c); }
                    // TS winds these counter-clockwise in three.js space; Unity's mirrored z reverses them
                    idx.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
                }
            }
            void Post(double x, double y) { double z = G(x, y); Beam(new[] { x - 0.04, y, z - 0.3 }, new[] { x + 0.04, y, z - 0.3 }, 0.08, ROPE_H + 0.35, C_POST); }
            // a rope along the points on a post at each, sagging between them; a collider wall along each span
            void Rope(IList<double[]> pts, Color c, bool wide)
            {
                double px = pts[0][0], py = pts[0][1], pz = G(px, py) + ROPE_H;
                Post(px, py);
                for (int i = 1; i < pts.Count; i++)
                {
                    double x = pts[i][0], y = pts[i][1], z = G(x, y) + ROPE_H;
                    Post(x, y);
                    // three pieces per span, the middle 0.12 m lower
                    double mx = (px + x) / 2, my = (py + y) / 2, mz = (pz + z) / 2 - 0.12;
                    var q1 = new[] { px + (mx - px) * 0.5, py + (my - py) * 0.5, (pz + mz) / 2 - 0.04 };
                    var q2 = new[] { mx + (x - mx) * 0.5, my + (y - my) * 0.5, (mz + z) / 2 - 0.04 };
                    var e = new[] { x, y, z };
                    foreach (var (s, f) in new[] { (new[] { px, py, pz }, q1), (q1, q2), (q2, e) }) Beam(s, f, wide ? 0.04 : 0.025, wide ? 0.08 : 0.025, c);
                    if (colliders?.Wall != null) walls.Add(colliders.Wall(px, py, x, y, Math.Min(pz, z) - ROPE_H - 0.3, Math.Max(pz, z) + 0.2));
                    px = x; py = y; pz = z;
                }
            }
            var p = m.path;
            double halfW = m.halfW;
            int lanes = (int)Math.Floor(2 * halfW / LANE_W + 0.5);
            // outer webbing the full length; the lane ropes stop short of the stop line so the lanes merge
            foreach (int s in new[] { -1, 1 }) Rope(p.Line(0, p.total, s * halfW, POST_GAP), C_OUTER, true);
            for (int i = 1; i < lanes; i++) Rope(p.Line(MERGE, p.total, -halfW + i * LANE_W, POST_GAP), C_INNER, false);
            foreach (var f in m.fences)
            {
                double[] a = f[0], b = f[1];
                int n = Math.Max(1, (int)Math.Floor(Geom2D.Length(b[0] - a[0], b[1] - a[1]) / POST_GAP + 0.5));
                var pts = new List<double[]>();
                for (int i = 0; i <= n; i++) pts.Add(new[] { a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n });
                Rope(pts, C_OUTER, true);
            }
            // painted lines on the snow: red "wait here" at the stop line, blue "load here" where the chair comes
            void Paint(double s, Color c)
            {
                var a = p.At(s, -halfW - 0.5);
                var b = p.At(s, halfW + 0.5);
                Beam(new[] { a[0], a[1], G(a[0], a[1]) + 0.03 }, new[] { b[0], b[1], G(b[0], b[1]) + 0.03 }, 0.35, 0.01, c);
            }
            Paint(0, C_WAIT);
            Paint(-STOP, C_LOAD);
            var mesh = new Mesh { name = $"lift line {m.lift.feature.Name}", indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nor);
            mesh.SetColors(col);
            mesh.SetTriangles(idx, 0);
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(Root.transform, false);
            go.transform.position = origin;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Sign(m, p.At(0, halfW + 1.2), G);
        }

        /// <summary>the lift's name board on two posts at the front corner of the maze, facing back down the line</summary>
        void Sign(Maze m, double[] p, Func<double, double, double> G)
        {
            string name = m.lift.feature.Name ?? "Chairlift";
            double z = G(p[0], p[1]);
            var board = Primitive(PrimitiveType.Quad, new Color(0.17f, 0.11f, 0.07f));
            board.name = $"lift sign {name}";
            board.transform.position = WorldFrame.ToUnity(p[0], p[1], z + 1.9);
            // a quad faces -z; turned to face back down the line, toward riders arriving
            board.transform.rotation = Quaternion.Euler(0, (float)(Math.Atan2(m.ux, m.uy) * 180 / Math.PI), 0);
            board.transform.localScale = new Vector3(2.4f, 0.6f, 1);
            var text = new GameObject("name", typeof(TextMesh)).GetComponent<TextMesh>();
            text.transform.SetParent(board.transform, false);
            text.transform.localPosition = new Vector3(0, 0, -0.01f);
            text.transform.localScale = new Vector3(1 / 2.4f, 1 / 0.6f, 1) * 0.05f;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.text = name;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 48;
            text.characterSize = Math.Min(1f, 40f / Math.Max(1, name.Length));
            text.color = new Color(0.96f, 0.92f, 0.82f);
            for (int s = -1; s <= 1; s += 2)
            {
                var leg = Primitive(PrimitiveType.Cube, C_POST);
                leg.transform.position = WorldFrame.ToUnity(p[0] + m.uy * s, p[1] - m.ux * s, z + 0.95);
                leg.transform.localScale = new Vector3(0.08f, 1.9f, 0.08f);
            }
        }

        /// <summary>a Unity primitive under Root without its collider, painted one colour (the material reads vertex colours)</summary>
        GameObject Primitive(PrimitiveType type, Color c)
        {
            var g = GameObject.CreatePrimitive(type);
            UnityEngine.Object.DestroyImmediate(g.GetComponent<UnityEngine.Collider>());
            g.transform.SetParent(Root.transform, false);
            var mf = g.GetComponent<MeshFilter>();
            var mesh = UnityEngine.Object.Instantiate(mf.sharedMesh);
            mesh.colors = Enumerable.Repeat(c, mesh.vertexCount).ToArray();
            mf.sharedMesh = mesh;
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return g;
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
