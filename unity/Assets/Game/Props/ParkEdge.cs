using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>one piece of a park's fence, post to post (pack metres); a net hangs from the rope of <see cref="Net"/> ones</summary>
    public readonly struct EdgeSpan
    {
        public readonly double X0, Y0, X1, Y1;
        public readonly bool Net;

        public EdgeSpan(double x0, double y0, double x1, double y1, bool net) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; Net = net; }
    }

    /// <summary>
    /// A park's edge and entrance, laid out from the pack: rope on poles down both sides of its outline, a safety net
    /// beside each jump, along a halfpipe's decks and on the wings that close in to the entrance, and nothing where a run,
    /// a lift, a road or a building crosses the edge, at the park's exit, or on a feature's snow and run-in. How much a real park fences:
    /// Snowpark Kreischberg (Commons) and Sundance's park rope the edge on thin poles, and net only what a rider could
    /// hit. Not solid, as the boundary rope is not: a wall at riding speed is a crash.
    /// </summary>
    public sealed class ParkEdge
    {
        /// <summary>between posts (m)</summary>
        public const double PostEvery = 5;
        /// <summary>the entrance: its opening's half width, how far down the park's line it stands at most, and how far above the
        /// first feature's run-in it has to stay (m)</summary>
        public const double GateHalf = 5, GateDown = 20, GateClear = 15;
        /// <summary>how far up the hill of the entrance its wings start at the park's edges (m)</summary>
        const double WingBack = 8;
        /// <summary>the bottom of the park's line left open: the way out (m)</summary>
        public const double Exit = 25;
        /// <summary>the gap either side of another run's line, a lift's cable, and past a road's edge (m)</summary>
        const double RunGap = 8, LiftGap = 4, RoadGap = 2;
        /// <summary>how far the fence keeps from built snow, and from the run-in's and the landing's width (m)</summary>
        const double SnowClear = 1, LaneClear = 2;
        /// <summary>a pipe's net: how far back from its lips it stands (m)</summary>
        const double PipeBack = 6;
        /// <summary>a piece of fence shorter than this many spans marks no edge: left out</summary>
        const int MinSpans = 3;

        public IReadOnlyList<EdgeSpan> Spans => _spans;
        /// <summary>the entrance's middle (pack metres) and the way in (radians clockwise from north)</summary>
        public double GateX { get; private set; }
        public double GateY { get; private set; }
        public double GateHeading { get; private set; }
        public string Name { get; }
        public ParkSize Size { get; }

        readonly List<EdgeSpan> _spans = new List<EdgeSpan>();
        readonly double[][] _line;
        readonly double _length;
        readonly IReadOnlyList<PipeSnow> _pipes;

        /// <summary>
        /// `park`'s edge among the pack's features and the built jumps, jibs and pipes; null for one with no line or outline
        /// </summary>
        public static ParkEdge Plan(Park park, Features features, IReadOnlyList<JumpShape> jumps, IReadOnlyList<JibShape> jibs,
            IReadOnlyList<PipeSnow> pipes) =>
            park.Outline.Length < 3 || LengthOf(park.Line) < GateDown + Exit ? null : new ParkEdge(park, features, jumps, jibs, pipes);

        ParkEdge(Park park, Features features, IReadOnlyList<JumpShape> jumps, IReadOnlyList<JibShape> jibs, IReadOnlyList<PipeSnow> pipes)
        {
            _pipes = pipes;
            Name = string.IsNullOrWhiteSpace(park.Name) ? "Terrain Park" : park.Name;
            Size = park.Size;
            _line = park.Line;
            _length = LengthOf(_line);
            double gate = GateDown;
            while (gate > 0 && Near(gate, jumps, jibs)) gate -= 1;
            var (gx, gy, heading) = At(gate);
            GateX = gx; GateY = gy; GateHeading = heading;
            double top = Math.Max(0, gate - WingBack), half = park.Width / 2;
            var ring = Boundary.resample(park.Outline.SelectMany(p => new[] { p[0], p[1] }).ToArray(), PostEvery);
            var openings = Openings(features, park.OsmId, park.Outline);
            AddSides(ring, top, half, openings, jumps, jibs);
            AddWings(top, half, jumps, jibs);
        }

        /// <summary>the entrance at `along` stands on a feature's run-in or closer than <see cref="GateClear"/> above it</summary>
        bool Near(double along, IReadOnlyList<JumpShape> jumps, IReadOnlyList<JibShape> jibs)
        {
            var (x, y, _) = At(along);
            foreach (var j in jumps)
            {
                j.Local(x, y, out double s, out double t);
                if (s > -GateClear && s < j.EndS && Math.Abs(t) < j.Spec.LandingWidth) return true;
            }
            foreach (var j in jibs)
            {
                j.Local(x, y, out double s, out double t);
                if (s > -GateClear && s < j.PlanLength && Math.Abs(t) < JibShape.LaneHalf) return true;
            }
            for (double ahead = 0; ahead <= GateClear; ahead += PostEvery)
            {
                var (px, py, _) = At(along + ahead);
                if (_pipes.Any(p => p.Covers(px, py))) return true;
            }
            return false;
        }

        /// <summary>the net along both decks of a pipe, between its ends</summary>
        public static List<EdgeSpan> AlongPipe(PipeShape pipe)
        {
            var spans = new List<EdgeSpan>();
            double length = pipe.Length * pipe.CosPitch, back = pipe.HalfWidth + PipeBack;
            int n = Math.Max(1, (int)Math.Round(length / PostEvery));
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < n; i++)
                {
                    pipe.FromPlan(length * i / n, side * back, out double ax, out double ay);
                    pipe.FromPlan(length * (i + 1) / n, side * back, out double bx, out double by);
                    spans.Add(new EdgeSpan(pipe.X + ax, pipe.Y + ay, pipe.X + bx, pipe.Y + by, true));
                }
            return spans;
        }

        void AddSides(double[] ring, double top, double half, List<Func<double, double, bool>> openings,
            IReadOnlyList<JumpShape> jumps, IReadOnlyList<JibShape> jibs)
        {
            int n = ring.Length / 2;
            double[] Post(int i) => new[] { ring[2 * (i % n)], ring[2 * (i % n) + 1] };
            var stands = new bool[n];
            var net = new bool[n];
            for (int i = 0; i < n; i++)
            {
                double[] a = Post(i), b = Post(i + 1), m = { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2 };
                Project(m[0], m[1], out double along, out double off);
                bool side = along >= top && along <= _length - Exit && off > half / 2; // the ends' caps cross the line
                stands[i] = side && !openings.Exists(open => open(m[0], m[1])) && !OnFeature(a, jumps, jibs) && !OnFeature(m, jumps, jibs)
                    && !OnFeature(b, jumps, jibs);
                net[i] = BesideJump(m, half, jumps);
            }
            int start = Math.Max(0, Array.IndexOf(stands, false)); // from an open span, so no run wraps past here; 0 when all stand
            for (int k = 0; k < n;)
            {
                int run = 0;
                while (k + run < n && stands[(start + k + run) % n]) run++;
                if (run >= MinSpans)
                    for (int q = 0; q < run; q++)
                    {
                        int i = (start + k + q) % n;
                        double[] a = Post(i), b = Post(i + 1);
                        _spans.Add(new EdgeSpan(a[0], a[1], b[0], b[1], net[i]));
                    }
                k += Math.Max(1, run);
            }
        }

        /// <summary>the net from each edge in to the entrance, so the opening is the way in</summary>
        void AddWings(double top, double half, IReadOnlyList<JumpShape> jumps, IReadOnlyList<JibShape> jibs)
        {
            var (tx, ty, th) = At(top);
            foreach (int side in new[] { -1, 1 })
            {
                double ax = tx + Math.Cos(th) * half * side, ay = ty - Math.Sin(th) * half * side;
                double bx = GateX + Math.Cos(GateHeading) * GateHalf * side, by = GateY - Math.Sin(GateHeading) * GateHalf * side;
                int n = Math.Max(1, (int)Math.Round(Geom2D.Length(bx - ax, by - ay) / PostEvery));
                for (int i = 0; i < n; i++)
                {
                    double u = (double)i / n, v = (i + 1.0) / n;
                    double[] a = { ax + (bx - ax) * u, ay + (by - ay) * u }, b = { ax + (bx - ax) * v, ay + (by - ay) * v };
                    if (!OnFeature(a, jumps, jibs) && !OnFeature(b, jumps, jibs)) _spans.Add(new EdgeSpan(a[0], a[1], b[0], b[1], true));
                }
            }
        }

        /// <summary>what opens the edge: other runs, lifts, roads and buildings, each a test of a point</summary>
        static List<Func<double, double, bool>> Openings(Features features, string ownRun, double[][] outline)
        {
            double x0 = outline.Min(p => p[0]), x1 = outline.Max(p => p[0]), y0 = outline.Min(p => p[1]), y1 = outline.Max(p => p[1]);
            var open = new List<Func<double, double, bool>>();
            foreach (var r in features.Runs)
                if (r.OsmId == null || r.OsmId != ownRun) Add(r.Points, RunGap);
            foreach (var l in features.Lifts) Add(l.Cable.Length >= 2 ? l.Cable : l.Stations, LiftGap);
            foreach (var r in features.Roads) Add(r.Points, r.Width / 2 + RoadGap);
            foreach (var b in features.Buildings)
                if (b.Points.Length >= 3) open.Add((x, y) => Geom2D.PointInPolygon(b.Points, x, y));
            return open;

            void Add(double[][] line, double pad)
            {
                for (int i = 0; i + 1 < (line?.Length ?? 0); i++)
                {
                    double[] a = line[i], b = line[i + 1];
                    if (Math.Max(a[0], b[0]) < x0 - pad || Math.Min(a[0], b[0]) > x1 + pad) continue; // most of a resort is nowhere near
                    if (Math.Max(a[1], b[1]) < y0 - pad || Math.Min(a[1], b[1]) > y1 + pad) continue;
                    open.Add((x, y) => Geom2D.SegDist(x, y, a[0], a[1], b[0], b[1]) < pad);
                }
            }
        }

        /// <summary>a point on a feature's built snow, its run-in or its way out</summary>
        bool OnFeature(double[] p, IReadOnlyList<JumpShape> jumps, IReadOnlyList<JibShape> jibs)
        {
            foreach (var j in jumps)
            {
                j.Local(p[0], p[1], out double s, out double t);
                if (s > -j.LaneLead && s < j.EndS + JumpShape.LaneTail && Math.Abs(t) < j.Spec.LandingWidth / 2 + LaneClear) return true;
                if (OnSnow(j, p[0], p[1], SnowClear)) return true;
            }
            foreach (var j in jibs)
            {
                j.Local(p[0], p[1], out double s, out double t);
                if (s > -JibShape.LaneLeadMin && s < j.PlanLength + JibShape.LaneTail
                    && Math.Abs(t) < JibShape.LaneHalf + LaneClear) return true;
                if (OnSnow(j, p[0], p[1], SnowClear)) return true;
            }
            return _pipes.Any(s => s.Covers(p[0], p[1]));
        }

        /// <summary>within `clear` m of a feature's built snow</summary>
        internal static bool OnSnow(ITerrainEdit e, double x, double y, double clear)
        {
            if (x < e.MinX - clear || x > e.MaxX + clear || y < e.MinY - clear || y > e.MaxY + clear) return false;
            for (int k = -1; k <= 1; k++)
                for (int q = -1; q <= 1; q++)
                    if (e.Offset(x + k * clear, y + q * clear, out _, out _) > 0) return true;
            return false;
        }

        /// <summary>beside a jump from its kicker to the end of its landing, where a rider who drifts in the air comes down</summary>
        static bool BesideJump(double[] p, double half, IReadOnlyList<JumpShape> jumps)
        {
            foreach (var j in jumps)
            {
                j.Local(p[0], p[1], out double s, out double t);
                if (s > 0 && s < j.EndS && Math.Abs(t) < 2 * half) return true;
            }
            return false;
        }

        /// <summary>the point `along` m down the park's line and the heading there</summary>
        (double x, double y, double heading) At(double along)
        {
            int i = 0;
            for (; i + 2 < _line.Length; i++)
            {
                double seg = Segment(_line, i);
                if (along <= seg) break;
                along -= seg;
            }
            double[] a = _line[i], b = _line[i + 1];
            double len = Segment(_line, i), ux = (b[0] - a[0]) / len, uy = (b[1] - a[1]) / len;
            return (a[0] + ux * along, a[1] + uy * along, Math.Atan2(ux, uy));
        }

        /// <summary>the distance down the park's line of its point nearest (x, y), and how far off the line that is</summary>
        void Project(double x, double y, out double along, out double off)
        {
            along = 0; off = double.PositiveInfinity;
            double before = 0;
            for (int i = 0; i + 1 < _line.Length; i++)
            {
                double[] a = _line[i], b = _line[i + 1];
                double len = Segment(_line, i);
                double u = len > 0 ? Math.Max(0, Math.Min(len, ((x - a[0]) * (b[0] - a[0]) + (y - a[1]) * (b[1] - a[1])) / len)) : 0;
                double d = Geom2D.SegDist(x, y, a[0], a[1], b[0], b[1]);
                if (d < off) { off = d; along = before + u; }
                before += len;
            }
        }

        static double Segment(double[][] line, int i) => Geom2D.Length(line[i + 1][0] - line[i][0], line[i + 1][1] - line[i][1]);

        static double LengthOf(double[][] line)
        {
            double len = 0;
            for (int i = 0; i + 1 < line.Length; i++) len += Segment(line, i);
            return len;
        }
    }
}
