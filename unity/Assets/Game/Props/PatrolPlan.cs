using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>one patrol sign: where it stands, what it says, and the seed its hand and its wear come from</summary>
    public sealed class PatrolSign
    {
        public string Id;
        public TrailSignSpot Spot;
        public PatrolWords Words;
        public uint Seed;
        public PatrolDisc Disc;
        public List<MarkerStroke> Strokes;
    }

    /// <summary>
    /// The handwritten patrol signs of a resort: at which lifts' tops, where there, and saying what. Not at every lift, so they stay a
    /// surprise, but always where there is a hike to go on or the rope is close. All from the pack and hashes of the lift's place, on
    /// ground of its own (<see cref="WholeGround"/>), so a resort has the same ones each time. For a worker.
    /// </summary>
    public sealed class PatrolPlan
    {
        /// <summary>the share of the other lifts' tops that have one, and of the friendly ones that have a second beside them</summary>
        const double Share = 0.6, Paired = 0.35;
        /// <summary>places are looked for from this far past a lift's top, each this much further on, and no further aside than a
        /// message can be read from as he passes (m)</summary>
        const double Past = 12, Step = 6, Furthest = 10;
        const int Steps = 8;
        /// <summary>from middle to middle of a pair (m), and how far the two are turned from each other (radians)</summary>
        const double PairApart = 1.7, PairTurn = 0.12;
        /// <summary>kept from a trail sign, from the last of the way it is read over, and from the way off a lift to its runs (m)</summary>
        const double FromSign = 9, FromReader = 4, FromWay = 3;
        /// <summary>the rope and bare rock count this near the sign (m), rock from this many of the places looked at</summary>
        const double RopeNear = 90, RocksNear = 60, RockStep = 6;
        const int LeastRocks = 5;
        /// <summary>a hike goes no further than this and climbs at least this (m), nowhere steeper than a boot track goes</summary>
        const double HikeFar = 900, HikeUp = 15;
        static readonly double HikeSteep = Math.Tan(40 * Math.PI / 180);

        /// <summary>a name with one of these is a way across, a lift's or half a run, not one to send anyone down</summary>
        static readonly Regex NoRun = new Regex(@"\b(to|access|connector|egress|upload|download|lift|gondolar?)\b| - ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>tops within <see cref="TrailSignSites.LiftsShare"/> of each other are one place to a rider</summary>
        sealed class Top
        {
            public double[] At, Bottom;
            public string Id;
            public readonly List<(double x, double y, string name, int minutes)> Hikes =
                new List<(double x, double y, string name, int minutes)>();
            public double Luck(string what) => Hash.fnv01($"{Id} {what}");
        }

        readonly Features _features;
        readonly IPropGround _ground;
        readonly Boundary _boundary;
        readonly List<RunLine> _lines;
        readonly BowlWays _bowls;
        readonly double[] _px = new double[4];
        readonly HashSet<string> _said = new HashSet<string>();

        public readonly List<PatrolSign> Signs = new List<PatrolSign>();

        /// <param name="keepOut">circles where something else stands (<see cref="TrailSignPlace.KeepOut"/>)</param>
        /// <param name="trail">where the resort's trail signs stand</param>
        /// <param name="trees">the drawn trees near some places; null: not known</param>
        /// <param name="bowls">null: not known</param>
        public PatrolPlan(Features features, string slug, Box bounds, IPropGround ground,
            IEnumerable<(double x, double y, double r)> keepOut, IEnumerable<TrailSignSpot> trail,
            Func<IEnumerable<TrailSignSite>, SignTrees> trees = null, BowlWays bowls = null)
        {
            (_features, _ground, _bowls) = (features, ground, bowls);
            _boundary = Boundary.fromFeatures(features, bounds);
            _lines = RunLines.Of(features);
            var tops = Tops();
            var chosen = tops.Where(t => t.Hikes.Count > 0 || Rope(t.At[0], t.At[1]) != null || t.Luck("stands") < Share)
                .Select(t => (top: t, pair: t.Luck("pair") < Paired)).Select(t => (t.top, t.pair, site: Site(t.top, t.pair))).ToList();
            var place = new TrailSignPlace(features, slug, ground, keepOut.Concat(trail.SelectMany(Read)).Concat(tops.SelectMany(WaysOff)),
                trees?.Invoke(chosen.Select(t => t.site)));
            double highest = tops.Count == 0 ? 0 : tops.Max(t => t.At[2]);
            foreach (var (top, pair, site) in chosen)
                if (place.Find(site, Wide(pair), null, out var spot) && spot is TrailSignSpot at)
                    Stand(top, at, pair, top.At[2] == highest);
        }

        /// <summary>a pack's, null when it has no ground to stand on. No English jokes from "ski patrol" in the Alps or Japan</summary>
        /// <param name="trailOff">the trail signs are switched off</param>
        /// <param name="trailRule">or are the rule's, whatever the pack carries</param>
        /// <param name="wide">how wide a trail sign's board is, for a pack that carries none and has theirs looked for first</param>
        public static PatrolPlan Of(PackReader pack, PackContract contract, IReadOnlyList<(double x, double y, double r)> keepOut,
            bool trailOff, bool trailRule, Func<TrailSignSite, double> wide)
        {
            var ground = WholeGround.Of(pack);
            if (ground == null || pack.Meta.Grading != TrailGrading.NorthAmerica) return null;
            var features = pack.Features;
            SignTrees Trees(IEnumerable<TrailSignSite> sites) => SignTrees.Near(pack, contract, sites);
            var bowls = BowlWays.Of(pack);
            IEnumerable<TrailSignSpot> trail;
            if (trailOff) trail = Array.Empty<TrailSignSpot>();
            else if (!trailRule && features.TrailSigns is TrailSignsBlock block && block.Problem == null)
                trail = TrailSignPack.Read(block).Select(s => s.spot);
            else
            {
                const double Near = 150; // a lift's top and all that is read there
                var ends = TrailSignSites.LiftEnds(features);
                var sites = TrailSignSites.Of(features, bowls)
                    .Where(s => ends.Any(l => Geom2D.Length(l.top[0] - s.X, l.top[1] - s.Y) < Near)).ToList();
                var place = new TrailSignPlace(features, pack.Meta.Slug, ground, keepOut, Trees(sites));
                trail = sites.Select(s => place.Find(s, wide(s), null, out var spot) ? spot : null).OfType<TrailSignSpot>().ToList();
            }
            return new PatrolPlan(features, pack.Meta.Slug, pack.Meta.Bounds, ground, keepOut, trail, Trees, bowls);
        }

        static double Wide(bool pair) => PatrolDisc.Widest + (pair ? PairApart : 0);

        List<Top> Tops()
        {
            var tops = new List<Top>();
            foreach (var (lift, bottom, top) in TrailSignSites.LiftEnds(_features))
            {
                if (lift.Type == "magic_carpet" || top.Length < 3) continue;
                if (tops.Any(t => Geom2D.Length(t.At[0] - top[0], t.At[1] - top[1]) < TrailSignSites.LiftsShare)) continue;
                tops.Add(new Top { At = top, Bottom = bottom, Id = $"patrol {Math.Round(top[0])} {Math.Round(top[1])}" });
            }
            AddHikes(tops);
            return tops;
        }

        /// <summary>places on past the lift, on the side its hash says first, facing whoever gets off there</summary>
        static TrailSignSite Site(Top top, bool pair)
        {
            double x0 = top.At[0], y0 = top.At[1], heading = Math.Atan2(x0 - top.Bottom[0], y0 - top.Bottom[1]);
            return new TrailSignSite
            {
                Id = top.Id, Reason = TrailSignReason.LiftTop, Side = top.Luck("side") < 0.5 ? 1 : -1,
                Stations = Enumerable.Range(0, Steps).Select(i => Past + i * Step).Select(d =>
                    new TrailStation(x0 + Math.Sin(heading) * d, y0 + Math.Cos(heading) * d, heading, (x0, y0), (x0, y0))).ToList(),
                Stand = new TrailSignStand
                {
                    Furthest = Furthest, Top = 2.3, Middle = 1.6, Facing = (x, y) => Math.Atan2(x - x0, y - y0),
                },
            };
        }

        /// <summary>circles over a trail sign and over the snow it is read from</summary>
        static IEnumerable<(double x, double y, double r)> Read(TrailSignSpot s)
        {
            yield return (s.X, s.Y, FromSign);
            for (double back = FromReader; back <= TrailSignSites.ReadFrom; back += FromReader)
                yield return (s.X - Math.Sin(s.Heading) * back, s.Y - Math.Cos(s.Heading) * back, FromReader);
        }

        /// <summary>circles over the straight way from a lift to each run and bowl that starts there</summary>
        IEnumerable<(double x, double y, double r)> WaysOff(Top top)
        {
            double x = top.At[0], y = top.At[1];
            var to = RunsFrom(top).Select(l => (x: l.Top[0], y: l.Top[1])).ToList();
            if (_bowls != null)
                to.AddRange(_bowls.Ways.Where(w => Geom2D.Length(w.Top[0] - x, w.Top[1] - y) < TrailSignSites.LiftsShare)
                    .Select(w => (w.Top[0] + Math.Sin(w.Leaves) * TrailSignSites.Shows,
                        w.Top[1] + Math.Cos(w.Leaves) * TrailSignSites.Shows)));
            foreach (var (tx, ty) in to)
            {
                int n = (int)Math.Ceiling(Geom2D.Length(tx - x, ty - y) / FromWay);
                for (int i = 0; i <= n; i++) yield return (x + (tx - x) * i / Math.Max(1, n), y + (ty - y) * i / Math.Max(1, n), FromWay);
            }
        }

        IEnumerable<RunLine> RunsFrom(Top top) => _lines.Where(l => l.Highest
            && Geom2D.Length(l.Top[0] - top.At[0], l.Top[1] - top.At[1]) < TrailSignSites.AtLift
            && l.Top[2] < top.At[2] + TrailSignSites.OverLift);

        void Stand(Top top, TrailSignSpot at, bool pair, bool highest)
        {
            var facts = Facts(top, at, highest);
            var first = Write(top.Id, at, PatrolMessages.For(facts), top.Luck("hazard") < 0.5);
            if (first == null) return;
            if (!pair || first.Words.Hazard) return; // a warning stands alone
            var right = at.Across(PairApart / 2);
            var left = at.Across(-PairApart / 2);
            first.Spot = new TrailSignSpot(left.x, left.y, at.Heading + PairTurn);
            // the two are nothing alike, and one way at most is pointed out
            Write(top.Id + " b", new TrailSignSpot(right.x, right.y, at.Heading - PairTurn),
                PatrolMessages.For(facts).Where(w => !w.Hazard && (first.Words.Arrow == null || w.Arrow == null)),
                false, first.Disc);
        }

        /// <summary>the first message this place gets that no other sign has and that fits; a hike before all</summary>
        PatrolSign Write(string id, TrailSignSpot at, IEnumerable<PatrolWords> may, bool warns, PatrolDisc beside = null)
        {
            // what is about this place comes up more than what is true anywhere
            double Turn(PatrolWords w) => w.Key.StartsWith("hike") ? -2 : w.Hazard ? (warns ? -1 : 2)
                : Hash.fnv01($"{id} {w.Key}") - (w.Arrow != null || w.Key == "legs" || w.Key == "highest" ? 0.5 : 0);
            foreach (var words in may.Where(w => PatrolFace.Writes(w.Text) && !_said.Contains(w.Key)).OrderBy(Turn))
            {
                uint seed = Hash.fnv1a(id);
                var disc = new PatrolDisc(seed, words.Hazard);
                while (beside != null && Alike(disc.Plastic, beside.Plastic)) disc = new PatrolDisc(++seed, words.Hazard);
                if (!(PatrolFace.Write(words, disc, seed) is List<MarkerStroke> strokes)) continue;
                _said.Add(words.Key);
                var sign = new PatrolSign { Id = id, Spot = at, Words = words, Seed = seed, Disc = disc, Strokes = strokes };
                Signs.Add(sign);
                return sign;
            }
            return null;
        }

        static bool Alike(World.Built.Coat a, World.Built.Coat b) =>
            Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 0.25;

        PatrolFacts Facts(Top top, TrailSignSpot at, bool highest)
        {
            PatrolWay Way(string name, double x, double y)
            {
                int arrow = TrailSignSites.Arrow(Math.Atan2(x - at.X, y - at.Y), at.Heading);
                return new PatrolWay(MarkerHand.Plain(name), arrow >= 3 && arrow <= 5 ? (int?)null : arrow);
            }
            var facts = new PatrolFacts { HighestLift = highest };
            facts.Hikes.AddRange(top.Hikes.Select(h => (Way(h.name, h.x, h.y), h.minutes)));
            foreach (var line in RunsFrom(top).Where(l => !NoRun.IsMatch(l.Name)))
            {
                var (x, y) = line.At(TrailSignSites.Shows);
                facts.Runs.Add(new PatrolRun
                {
                    Way = Way(line.Name, x, y), Length = line.Length, Easy = line.Pieces.All(p => p.Difficulty is "novice" or "easy"),
                    Groomed = line.Pieces.All(p => p.Groomed), Expert = line.Pieces.Any(p => p.Difficulty is "expert" or "extreme"),
                    Gladed = line.Pieces.Any(p => p.Gladed),
                });
            }
            if (Rope(at.X, at.Y) is (double rx, double ry)) facts.Rope = Way("", rx, ry);
            if (Rocks(at) is (double kx, double ky)) facts.Rocks = Way("", kx, ky);
            return facts;
        }

        /// <summary>the nearest place on the boundary that has a rope, within reach</summary>
        (double x, double y)? Rope(double x, double y)
        {
            (double, double)? found = null;
            double best = RopeNear;
            for (int r = 0; r < (_boundary?.rings.Length ?? 0); r++)
            {
                var ring = _boundary.rings[r];
                int n = ring.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    double mx = (ring[2 * i] + ring[2 * j]) / 2, my = (ring[2 * i + 1] + ring[2 * j + 1]) / 2;
                    double away = Geom2D.Length(mx - x, my - y);
                    if (_boundary.open[r][i] == 0 && away < best) (found, best) = ((mx, my), away);
                }
            }
            return found;
        }

        /// <summary>the middle of the bare rock ahead of the sign's reader, when there is enough of it to call it that</summary>
        (double x, double y)? Rocks(TrailSignSpot at)
        {
            var bare = new List<(double x, double y)>();
            for (double x = at.X - RocksNear; x <= at.X + RocksNear; x += RockStep)
                for (double y = at.Y - RocksNear; y <= at.Y + RocksNear; y += RockStep)
                {
                    double dx = x - at.X, dy = y - at.Y;
                    if (Geom2D.Length(dx, dy) > RocksNear || dx * Math.Sin(at.Heading) + dy * Math.Cos(at.Heading) < 0) continue;
                    if (BareRock.At(_ground, (x, y), _px)) bare.Add((x, y));
                }
            return bare.Count < LeastRocks ? ((double, double)?)null : (bare.Average(p => p.x), bare.Average(p => p.y));
        }

        /// <summary>the named peaks higher than every lift's top near: each a hike from the one it is the shortest walk from</summary>
        void AddHikes(List<Top> tops)
        {
            foreach (var peak in _features.Peaks.Where(p => !string.IsNullOrWhiteSpace(p.Name)))
            {
                var near = tops.Where(t => Geom2D.Length(t.At[0] - peak.X, t.At[1] - peak.Y) < HikeFar).ToList();
                if (near.Any(t => t.At[2] + HikeUp > peak.Z)) continue;
                var from = near.Select(t => (top: t, minutes: Walk(t.At, peak.X, peak.Y))).Where(t => t.minutes > 0)
                    .OrderBy(t => t.minutes).FirstOrDefault();
                from.top?.Hikes.Add((peak.X, peak.Y, peak.Name, from.minutes));
            }
        }

        /// <summary>
        /// how long the straight way up to (x, y) takes on foot, to five minutes (0: nobody walks it): the Munter method, a kilometre or
        /// 100 m of climbing a unit and four units an hour
        /// </summary>
        int Walk(double[] top, double x, double y)
        {
            const double Piece = 8;
            double dx = x - top[0], dy = y - top[1], far = Geom2D.Length(dx, dy);
            if (far < 1 || (_boundary != null && _boundary.crossing(top[0], top[1], x, y) != 0)) return 0;
            int steps = Math.Max(1, (int)Math.Ceiling(far / Piece));
            double z = _ground.Height(top[0], top[1]), up = 0;
            for (int i = 1; i <= steps; i++)
            {
                double next = _ground.Height(top[0] + dx * i / steps, top[1] + dy * i / steps);
                if (!(Math.Abs(next - z) <= HikeSteep * far / steps)) return 0; // no ground known, too
                up += Math.Max(0, next - z);
                z = next;
            }
            return Math.Max(1, (int)Math.Round((far / 1000 + up / 100) / 4 * 60 / 5)) * 5;
        }
    }
}
