using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>a round thing standing in a park: a trunk, a sign, a gate's post (pack metres)</summary>
    public readonly struct ParkPost
    {
        public readonly double X, Y, R;
        public ParkPost(double x, double y, double r) { X = x; Y = y; R = r; }
    }

    /// <summary>one of a park's lines: its name and the jumps built on it, from the top</summary>
    public sealed class ParkRow
    {
        public readonly string Name;
        public readonly IReadOnlyList<JumpShape> Jumps;
        public ParkRow(string name, IReadOnlyList<JumpShape> jumps) { Name = name; Jumps = jumps; }
    }

    /// <summary>a park as the other riders see it: its line from its higher end (null: none), and its lines with jumps on</summary>
    public sealed class ParkSite
    {
        public string Name;
        public double[][] Line;
        public readonly List<ParkRow> Lines = new List<ParkRow>();
    }

    /// <summary>
    /// What is built in the parks and stands round it: where another rider can go without riding over a feature or through a rope, a
    /// sign or a trunk. Engine-free; <see cref="ParkRoutes"/> plans on it.
    /// </summary>
    public sealed class ParkGround
    {
        /// <summary>how far a rider keeps from built snow, a post and a rope (m)</summary>
        const double SnowClear = 0.8, PostClear = 0.9, RopeClear = 0.8;
        /// <summary>the end of a run-out lower than this is ridden off to the side (m)</summary>
        const double Low = 0.35;
        /// <summary>a jump's run-in and way out, kept free of everybody not riding it: m above, m below, and to each side</summary>
        const double RunIn = 30, WayOut = 10, Beside = 3;
        /// <summary>what is this near a place is looked at (m)</summary>
        const double Near = 25;

        public IReadOnlyList<ParkSite> Sites { get; }
        public IReadOnlyList<JumpShape> Jumps { get; }
        readonly IReadOnlyList<ITerrainEdit> _snow;
        readonly IReadOnlyList<ParkPost> _posts;
        readonly IReadOnlyList<EdgeSpan> _ropes;
        readonly double _minX = double.PositiveInfinity, _minY = double.PositiveInfinity;
        readonly double _maxX = double.NegativeInfinity, _maxY = double.NegativeInfinity;

        /// <summary>the ridden ground, with everything built in it</summary>
        public IGround Ground { get; }

        /// <summary>`snow`: everything built, jumps, rails, boxes and pipes; `ground`: the ridden one, with it in</summary>
        public ParkGround(IGround ground, IReadOnlyList<ParkSite> sites, IReadOnlyList<ITerrainEdit> snow,
            IReadOnlyList<ParkPost> posts = null, IReadOnlyList<EdgeSpan> ropes = null)
        {
            Ground = ground;
            Sites = sites;
            Jumps = sites.SelectMany(s => s.Lines).SelectMany(l => l.Jumps).ToList();
            _snow = snow;
            _posts = posts ?? Array.Empty<ParkPost>();
            _ropes = ropes ?? Array.Empty<EdgeSpan>();
            foreach (var e in snow)
            {
                _minX = Math.Min(_minX, e.MinX - RunIn); _maxX = Math.Max(_maxX, e.MaxX + RunIn);
                _minY = Math.Min(_minY, e.MinY - RunIn); _maxY = Math.Max(_maxY, e.MaxY + RunIn);
            }
        }

        /// <summary>
        /// The pack's parks as laid, or a -parkTest line's `jumps` in a pack without; null when no jump is built.
        /// `ground`: the ridden one; `signs` and `edges`: what the furniture put there; `trees`: the trunks, read here for the
        /// parks only (null: none)
        /// </summary>
        public static ParkGround Of(Features features, PackParks parks, IReadOnlyList<IReadOnlyList<JumpShape>> jumps, IGround ground,
            IEnumerable<ParkSign> signs, IReadOnlyList<ParkEdge> edges, TreeColliders trees)
        {
            var sites = new List<ParkSite>();
            foreach (var park in features.Parks?.Parks ?? new List<Park>())
            {
                var site = new ParkSite { Name = park.Name, Line = park.Line };
                foreach (var line in park.Lines)
                {
                    var built = line.Features.Select(parks.Built).OfType<JumpShape>().ToList();
                    if (built.Count > 0) site.Lines.Add(new ParkRow(line.Name, built));
                }
                if (site.Lines.Count > 0) sites.Add(site);
            }
            var snow = parks.PipeSnows.Concat<ITerrainEdit>(parks.Jumps).Concat(parks.Jibs).ToList();
            if (sites.Count == 0 && jumps.Count > 0)
            {
                var test = new ParkSite { Name = "test line" };
                test.Lines.AddRange(jumps.Select(l => new ParkRow("jumps", l)));
                sites.Add(test);
                snow.AddRange(jumps.SelectMany(l => l));
            }
            if (sites.Count == 0) return null;
            var posts = signs.Select(s => new ParkPost(s.X, s.Y, ParkSignPlan.Width / 2)).ToList();
            foreach (var e in edges)
                foreach (int side in new[] { -1, 1 })
                    posts.Add(new ParkPost(e.GateX + Math.Cos(e.GateHeading) * ParkEdge.GateHalf * side,
                        e.GateY - Math.Sin(e.GateHeading) * ParkEdge.GateHalf * side, 0.3));
            if (trees != null)
                foreach (var t in trees.Trunks(sites.SelectMany(Middle), TreeReach)) posts.Add(new ParkPost(t.x, t.y, t.r));
            return new ParkGround(ground, sites, snow, posts, edges.SelectMany(e => e.Spans).ToList());
        }

        /// <summary>the trunks this near a park's line or a jump are read (m)</summary>
        const double TreeReach = 60;

        static IEnumerable<double[]> Middle(ParkSite site)
        {
            if (site.Line != null && site.Line.Length > 1)
            {
                var line = new CrowdLine(-1, Grade.Blue, site.Line);
                for (double s = 0; s <= line.Length; s += TreeReach / 2)
                {
                    line.At(s, out double x, out double y, out _, out _);
                    yield return new[] { x, y };
                }
            }
            foreach (var j in site.Lines.SelectMany(l => l.Jumps))
            {
                j.PointAt(-JumpLine.DropIn(j.Size), out double x, out double y);
                yield return new[] { x, y };
                yield return new[] { j.X, j.Y };
            }
        }

        /// <summary>whether a rider passing at (x, y) is clear of built snow, by <see cref="SnowClear"/> and `more` (m)</summary>
        public bool OffSnow(double x, double y, double more = 0)
        {
            double clear = SnowClear + more;
            foreach (var e in _snow)
            {
                if (x < e.MinX - clear || x > e.MaxX + clear || y < e.MinY - clear || y > e.MaxY + clear) continue;
                if (On(e, x, y) || On(e, x - clear, y) || On(e, x + clear, y) || On(e, x, y - clear) || On(e, x, y + clear)) return false;
            }
            return true;
        }

        static bool On(ITerrainEdit e, double x, double y)
        {
            if (e is PipeSnow pipe) return pipe.Covers(x, y);
            double high = e.Offset(x, y, out _, out _);
            if (high <= 0 || !(e is JumpShape jump) || high >= Low) return high > 0;
            jump.Local(x, y, out double s, out _);
            return s < jump.RunOutS;
        }

        /// <summary>whether a park rider can go here at all: snow with nothing built or standing on it, and no rope</summary>
        public bool Open(double x, double y) => OffSnow(x, y) && Stands(x, y) && !Roped(x, y);

        /// <summary>whether the ground is in here and no trunk, sign or post stands on it</summary>
        public bool Stands(double x, double y)
        {
            if (double.IsNaN(Ground.groundHeight(x, y))) return false;
            foreach (var p in _posts)
                if (Math.Abs(p.X - x) < Near && Geom2D.Length(p.X - x, p.Y - y) < p.R + PostClear) return false;
            return true;
        }

        /// <summary>whether (x, y) is on a rope or a net</summary>
        public bool Roped(double x, double y)
        {
            foreach (var r in _ropes)
                if (Math.Abs(r.X0 - x) < Near && Math.Abs(r.Y0 - y) < Near
                    && Geom2D.SegDist(x, y, r.X0, r.Y0, r.X1, r.Y1) < RopeClear) return true;
            return false;
        }

        /// <summary>on the run-in, the jump or the way out of one that `but` leaves in (null: any)</summary>
        public bool InTheWay(double x, double y, ICollection<JumpShape> but = null)
        {
            foreach (var j in Jumps)
            {
                if (but != null && but.Contains(j)) continue;
                j.Local(x, y, out double s, out double t);
                double half = (s < j.FloorS ? j.Spec.Width : j.Spec.LandingWidth) / 2;
                if (s > -RunIn && s < j.EndS + WayOut && Math.Abs(t) < half + Beside) return true;
            }
            return false;
        }

        /// <summary>whether an ordinary rider can pass or stop here: off built snow with room, and out of every jump rider's way</summary>
        public bool Quiet(double x, double y) =>
            x < _minX || x > _maxX || y < _minY || y > _maxY || (OffSnow(x, y, SnowClear) && !InTheWay(x, y));
    }
}
