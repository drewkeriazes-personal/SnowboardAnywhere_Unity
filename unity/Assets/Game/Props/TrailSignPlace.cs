using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>where a sign stands: its middle between the posts, and the way a rider reading it faces</summary>
    public readonly struct TrailSignSpot
    {
        public readonly double X, Y, Heading;

        public TrailSignSpot(double x, double y, double heading) { X = x; Y = y; Heading = heading; }

        /// <summary>the point `right` metres to the reader's right of its middle</summary>
        public (double x, double y) Across(double right) => (X + Math.Cos(Heading) * right, Y - Math.Sin(Heading) * right);
    }

    /// <summary>a sign put right by hand when its pack is built (MapPacker's resorts/&lt;slug&gt;/signs.json): any of its place
    /// (pack metres), its heading (degrees clockwise from north), or gone</summary>
    public sealed class TrailSignFix
    {
        [JsonProperty("x")] public double? X { get; private set; }
        [JsonProperty("y")] public double? Y { get; private set; }
        [JsonProperty("heading")] public double? Heading { get; private set; }
        [JsonProperty("hide")] public bool Hide { get; private set; }
    }

    /// <summary>what may be wrong with a sign placed by hand: in a tree, on a run's line, over 30 m from its own, hidden,
    /// or against or behind a lamp pole</summary>
    public enum TrailSignDoubt { Trees, Run, OffRun, Sight, Lamp }

    /// <summary>how far a search in steps has come: no ground to ask yet, a place still to try, or its answer</summary>
    public enum TrailSignStep { NoGround, Looking, Done }

    /// <summary>
    /// Finds a sign its place across the run: on the edge of the groomed snow, or in front of the trees where nothing is groomed,
    /// but never so far out that a rider on the line can't read it; clear of every run's line and of all that stands there, and in
    /// sight of a rider coming down. The other side of the run is tried next, then further up the hill. Where the run goes through
    /// forest it stands in a gap between the trees the game draws. No place is an answer too: a sign in the way is worse than none.
    /// </summary>
    public sealed class TrailSignPlace
    {
        /// <summary>kept from the way he comes down, and from every other run's line (m; estimates)</summary>
        const double OwnLine = 5, OtherLine = 7;
        /// <summary>where nothing else is free: this near a lift's line, whose chairs reach about 4 m (m; estimates)</summary>
        const double LiftLine = 8;
        /// <summary>one end's snow over the other's: more is the bank of a cut road, where a level sign has one tall leg; and in a
        /// tight place (m). It stands on snow with less than this share of rock</summary>
        const double Level = 0.8, LevelTight = 1.6, Rock = 0.3;
        /// <summary>a settled winter's snow (m), for the rock that still shows: the mask's is a summer's, whole alps of it</summary>
        const double Snow = 1.2;
        /// <summary>the furthest out its middle stands, however wide the run: further, a name is too small to read from the line.
        /// How far out the edge is looked for, and its gap to the edge (m)</summary>
        const double Most = 13, FurthestOut = 18, Inside = 0.5;
        const double SlowRowClear = 8, SignsApart = 20, LiftSignOut = 8;
        /// <summary>the chase camera's height and the panels' middle, over the snow, and what may stand over the line between (m)</summary>
        const double EyeHigh = 2.5, PanelHigh = 2.3, OverSight = 0.2, SightStep = 2;
        /// <summary>what stands under his line of sight is this high: forest or a building always hides a sign (m). Where there is
        /// a choice a sign keeps clear of open forest too, by its share of canopy</summary>
        const double TreesHigh = 10, FewTrees = 0.2;
        /// <summary>kept from a drawn tree's boughs, or its trunk where they are higher up; where he stands to read it all, straight
        /// before it (m; estimates)</summary>
        const double TreeGap = 0.2, Reads = 14;
        /// <summary>kept from a lamp pole, so a rider fits between, and the radius one counts with (m; estimates): over twice what
        /// is drawn, or it could slip between two of the places <see cref="SignTrees.Seen"/> looks at</summary>
        const double LampGap = 2, LampR = 0.25;
        /// <summary>the share of the sign that shows past the trees from the better of his two eyes, and from the other</summary>
        const double Shows = 0.8, Glimpse = 0.6;

        /// <summary>how much room a place must have; each asks less than the one before</summary>
        sealed class Room
        {
            /// <summary>less from other runs' lines and lifts, and read from nearer</summary>
            public bool Tight;
            public double Level;
            /// <summary>the canopy may be closed: only the drawn trees count</summary>
            public bool Among;
            /// <summary>a tree may cover its arrows or its symbols from somewhere, never its names</summary>
            public bool Partly;
        }

        static readonly Room[] InTheOpen =
        {
            new Room { Level = Level }, new Room { Tight = true, Level = LevelTight },
            new Room { Tight = true, Level = double.PositiveInfinity },
        };
        static readonly Room[] InForest =
        {
            new Room { Tight = true, Among = true, Level = LevelTight },
            new Room { Tight = true, Among = true, Level = double.PositiveInfinity },
        };
        static readonly Room BehindTrees = new Room { Tight = true, Among = true, Level = double.PositiveInfinity, Partly = true };

        readonly IPropGround _ground;
        /// <summary>every run's line and building's outline, and those near the sign being placed</summary>
        readonly IReadOnlyList<(double[][] line, LineBox box)> _runs, _buildings;
        List<(double[][] line, LineBox box)> _runsNear, _buildingsNear;
        readonly IReadOnlyList<double[][]> _parks;
        readonly IReadOnlyList<(string name, double[][] line)> _named;
        readonly Func<double, double, bool> _lifts, _liftsTight;
        readonly SignTrees _trees;
        /// <summary>the lamp poles, as trunks with no crown; null: the resort has none</summary>
        readonly SignTrees _lamps;
        readonly List<(double x, double y, double r, TrailSignLeftWhy why)> _taken =
            new List<(double, double, double, TrailSignLeftWhy)>();
        readonly double[] _px = new double[4];
        /// <summary>the one search in steps; null: none under way</summary>
        Half _half;

        /// <summary>a search under way, and what was loaded where it looks when it began</summary>
        sealed class Half
        {
            public TrailSignSite Site;
            public IEnumerator<TrailSignSpot?> Tries;
            public List<(double x, double y)> At;
            public List<double> Ground;
        }

        /// <summary>the signs that found no place clear of trees, so one covers an arrow or a symbol from somewhere</summary>
        public readonly List<string> Partly = new List<string>();

        /// <param name="keepOut">circles where something else stands: gateways, trial gates (pack metres)</param>
        /// <param name="trees">null: not known, so a closed canopy is all trees</param>
        public TrailSignPlace(Features features, string slug, IPropGround ground, IEnumerable<(double x, double y, double r)> keepOut,
            SignTrees trees = null)
        {
            (_ground, _trees) = (ground, trees);
            _named = features.Runs.Where(r => !r.Area && r.Points != null && r.Points.Length >= 2).Select(r => (r.Name, r.Points)).ToList();
            _runs = _named.Select(r => (r.line, new LineBox(r.line))).ToList();
            _buildings = features.Buildings.Where(b => b.Points != null && b.Points.Length >= 3)
                .Select(b => (b.Points, new LineBox(b.Points))).ToList();
            _parks = features.Parks?.Parks.Select(p => p.Outline).Where(o => o != null && o.Length >= 3).ToList()
                ?? new List<double[][]>();
            var lamps = features.Lights?.Poles.Where(LampField.Whole).ToList();
            if (lamps?.Count > 0) _lamps = new SignTrees(lamps.Select(p => new SignTree(p.X, p.Y, LampR, high: p.Height)));
            _lifts = SlowSignSites.LiftClear(features, SlowSignSites.LIFT_LINE_CLEAR);
            _liftsTight = SlowSignSites.LiftClear(features, LiftLine);
            _taken.AddRange(keepOut.Select(k => (k.x, k.y, k.r, TrailSignLeftWhy.Gate)));
            _taken.AddRange(SlowSets.Rows(features, SlowSignSites.Sites(features, slug))
                .Select(r => (r.X, r.Y, SlowRowClear + r.Offset, TrailSignLeftWhy.Sign)));
        }

        /// <summary>circles round a resort's gateways, and its trial gates whether trials are on or not</summary>
        public static IEnumerable<(double x, double y, double r)> KeepOut(PackMeta meta, IEnumerable<SignPlace> gates)
        {
            const double Clear = 6;
            return meta.Gateways.Select(g => (g.X, g.Y, g.Span / 2 + Clear))
                .Concat(gates.SelectMany(c => c.Signs).Select(g => (g.X, g.Y, g.Width / 2 + Clear)));
        }

        /// <summary>
        /// a place for `site`'s sign, `wide` metres across, taken from then on; null when there is none. One given by hand is
        /// taken as it is. False while the ground or the mask there is not loaded: ask again.
        /// </summary>
        public bool Find(TrailSignSite site, double wide, TrailSignFix fix, out TrailSignSpot? spot)
        {
            spot = null;
            double? turned = fix?.Heading * Math.PI / 180;
            if (fix?.X != null && fix.Y != null) spot = new TrailSignSpot(fix.X.Value, fix.Y.Value, turned ?? site.Stations[0].Comes);
            else if (!Loaded(site)) return false;
            else
            {
                LookRound(site);
                if (Search(site, wide / 2).FirstOrDefault(s => s != null) is TrailSignSpot found)
                    spot = new TrailSignSpot(found.X, found.Y, turned ?? found.Heading);
            }
            Take(spot);
            return true;
        }

        /// <summary>
        /// <see cref="Find"/> a frame at a time: it tries places until a millisecond is gone, at least one, and goes on from there
        /// when asked again. One search is under way at a time. Another sign, or finer ground come in where it looks, starts it
        /// over, so its answer is the one a whole search gives on what is loaded when it ends.
        /// </summary>
        /// <param name="clock">the time (ms)</param>
        public TrailSignStep Step(TrailSignSite site, double wide, Func<double> clock, out TrailSignSpot? spot)
        {
            const double Budget = 1;
            spot = null;
            double until = clock() + Budget;
            if (_half?.Site != site || !_half.Ground.SequenceEqual(Ground(_half.At)))
            {
                if (!Loaded(site)) return TrailSignStep.NoGround;
                LookRound(site);
                var at = Looks(site);
                _half = new Half { Site = site, Tries = Search(site, wide / 2).GetEnumerator(), At = at, Ground = Ground(at).ToList() };
            }
            do
            {
                bool more = _half.Tries.MoveNext();
                spot = more ? _half.Tries.Current : null;
                if (more && spot == null) continue;
                Take(spot);
                return TrailSignStep.Done;
            }
            while (clock() < until);
            return TrailSignStep.Looking;
        }

        /// <summary>
        /// `site`'s sign where it now stands, with as many of its bowls as leave it as good a place, the nearest first. It never
        /// moves for them, so no other sign does. Asked once, when its place is found. Where the sign alone would
        /// not do, so one put there by hand, it takes them all
        /// </summary>
        /// <param name="wide">how wide a sign is (m)</param>
        public TrailSignSite WithBowls(TrailSignSite site, TrailSignSpot spot, Func<TrailSignSite, double> wide)
        {
            if (site.Bowls.Count == 0) return site;
            LookRound(site);
            var at = site.Stations.Concat(site.Else).OrderBy(s => s.Comes == spot.Heading ? 0 : 1)
                .ThenBy(s => Geom2D.Length(s.X - spot.X, s.Y - spot.Y)).First();
            bool Fits(TrailSignSite sign, Room room) => Wrong(sign, at, spot, wide(sign) / 2, room, true) == null;
            var rooms = _trees == null ? InTheOpen : InTheOpen.Concat(InForest).Append(BehindTrees);
            var had = rooms.FirstOrDefault(room => Fits(site, room));
            return Enumerable.Range(0, site.Bowls.Count).Select(less => site.With(site.Panels.Concat(site.Bowls.SkipLast(less))))
                .FirstOrDefault(sign => had == null || Fits(sign, had)) ?? site;
        }

        void Take(TrailSignSpot? spot)
        {
            _half = null; // it did not know of this one
            if (spot is TrailSignSpot s) _taken.Add((s.X, s.Y, SignsApart, TrailSignLeftWhy.Sign));
        }

        /// <summary>points that every tile a search for `site` reads has one of: its stations, where they are looked at from, and
        /// the corners round them all, which are nearer each other than a tile is wide</summary>
        static List<(double x, double y)> Looks(TrailSignSite site)
        {
            const double Round = 40; // the furthest out, half a sign and the slope beside it
            var at = site.Stations.Concat(site.Else).SelectMany(s => new[] { (x: s.X, y: s.Y), s.Eye, s.LastEye }).ToList();
            double left = at.Min(p => p.x) - Round, right = at.Max(p => p.x) + Round;
            double low = at.Min(p => p.y) - Round, high = at.Max(p => p.y) + Round;
            at.AddRange(new[] { (left, low), (left, high), (right, low), (right, high) });
            return at;
        }

        /// <summary>how fine the ground is at each, below zero before the mask is in</summary>
        IEnumerable<double> Ground(List<(double x, double y)> at) =>
            at.Select(p => _ground.FinestRes(p.x, p.y) * (_ground.HasMask && !_ground.MaskHas(p.x, p.y) ? -1 : 1));

        /// <summary>the first place with all its room, else the first where only the least is kept, on a bank only if it must, and
        /// among the trees only when nothing in the open will do; else the one the trees cover least. Null for each place that will
        /// not do, then the one that does, if any (<see cref="LookRound"/> first)</summary>
        IEnumerable<TrailSignSpot?> Search(TrailSignSite site, double half)
        {
            foreach (var rooms in _trees == null ? new[] { InTheOpen } : new[] { InTheOpen, InForest })
                foreach (var stations in new[] { site.Stations, site.Else })
                    foreach (var room in rooms)
                        foreach (var (at, spot) in Places(site, stations, half, room))
                            yield return Wrong(site, at, spot, half, room) == null ? spot : (TrailSignSpot?)null;
            if (_trees == null) yield break;
            double top = TrailSignKit.TopOf(site.Panels.Count), most = 0;
            TrailSignSpot? best = null;
            foreach (var (at, spot) in Places(site, site.Stations.Concat(site.Else), half, BehindTrees))
            {
                if (Wrong(site, at, spot, half, BehindTrees) == null)
                {
                    double shown = Views(at, spot).Sum(eye => _trees.Seen(eye, spot, half, top, _ground.Height).share);
                    if (shown > most) (best, most) = (spot, shown);
                }
                yield return null;
            }
            if (best == null) yield break;
            Partly.Add(site.Id);
            yield return best;
        }

        /// <summary>where a rider looks at it from: far off, the last he may, and close, straight before it</summary>
        static (double x, double y)[] Views(TrailStation at, TrailSignSpot spot) => new[]
        {
            at.Eye, at.LastEye, (spot.X - Math.Sin(spot.Heading) * Reads, spot.Y - Math.Cos(spot.Heading) * Reads),
        };

        /// <summary>do the drawn trees leave it to be read?</summary>
        bool ClearOfTrees(TrailStation at, TrailSignSpot spot, double half, double top, bool partly)
        {
            var eyes = Views(at, spot);
            if (partly) return eyes.Skip(1).All(eye => _trees.Seen(eye, spot, half, top, _ground.Height).names);
            if (_trees.Before(spot, half, top) || !_trees.Seen(eyes[2], spot, half, top, _ground.Height).names) return false;
            var (near, names) = _trees.Seen(eyes[1], spot, half, top, _ground.Height);
            if (!names) return false;
            double far = _trees.Seen(eyes[0], spot, half, top, _ground.Height).share;
            return Math.Max(far, near) >= Shows && Math.Min(far, near) >= Glimpse;
        }

        /// <summary>does a lamp pole stand against it, in the strip before it, or on a name from close by?</summary>
        bool ByALamp(TrailStation at, TrailSignSpot spot, double half, double top) => _lamps != null
            && (_lamps.InTheWay(spot.Across(-half), spot.Across(half), top, LampGap) || _lamps.Before(spot, half, top)
                || Views(at, spot).Skip(1).Any(eye => !_lamps.Seen(eye, spot, half, top, _ground.Height).names));

        void LookRound(TrailSignSite site)
        {
            const double Round = 150; // past the farthest station and its reader
            _half = null; // it reads the lists this replaces
            _runsNear = _runs.Where(r => r.box.Near(site.X, site.Y, Round)).ToList();
            _buildingsNear = _buildings.Where(b => b.box.Near(site.X, site.Y, Round)).ToList();
        }

        /// <summary>
        /// why no place was found: of all the places tried with the least room asked, the test most of them failed, each place
        /// counting for the first it fails (<see cref="Wrong"/>'s order: what stands there, then the ground, then the sight of it)
        /// </summary>
        public TrailSignLeftWhy Why(TrailSignSite site, double wide)
        {
            LookRound(site);
            var room = _trees == null ? InTheOpen.Last() : BehindTrees;
            var why = Places(site, site.Stations.Concat(site.Else), wide / 2, room)
                .Select(p => Wrong(site, p.at, p.spot, wide / 2, room))
                .Where(w => w != null).GroupBy(w => w.Value).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
            return why?.Key ?? TrailSignLeftWhy.Building; // no place at all: every station is indoors
        }

        /// <summary>what is wrong with a place given by hand, which is taken all the same</summary>
        public IEnumerable<TrailSignDoubt> Doubts(TrailSignSite site, TrailSignSpot spot, double wide)
        {
            const double Far = 30; // off its run (m)
            LookRound(site);
            var feet = Feet(spot, wide / 2);
            var at = site.Stations.Concat(site.Else).OrderBy(s => Geom2D.Length(s.X - spot.X, s.Y - spot.Y)).First();
            double top = TrailSignKit.TopOf(site.Panels.Count);
            if (_trees?.InTheWay(feet[0], feet[2], top, 0) ?? Canopy(spot.X, spot.Y) >= GroomedEdge.Trees)
                yield return TrailSignDoubt.Trees;
            if (feet.Any(p => OnRun(p, at, true))) yield return TrailSignDoubt.Run;
            if (Geom2D.Length(at.X - spot.X, at.Y - spot.Y) > Far
                && !_named.Any(r => site.Panels.Any(p => p.Name == r.name) && Distance(r.line, spot.X, spot.Y) <= Far))
                yield return TrailSignDoubt.OffRun;
            var up = (spot.X - Math.Sin(spot.Heading) * TrailSignSites.ReadLast, spot.Y - Math.Cos(spot.Heading) * TrailSignSites.ReadLast);
            double canopy = _trees == null ? GroomedEdge.Trees : double.PositiveInfinity;
            if (!new[] { at.LastEye, up }.Any(eye => Seen(eye, spot, canopy)
                && _trees?.Seen(eye, spot, wide / 2, top, _ground.Height).names != false))
                yield return TrailSignDoubt.Sight;
            if (ByALamp(at, spot, wide / 2, top)) yield return TrailSignDoubt.Lamp;
        }

        IEnumerable<(TrailStation at, TrailSignSpot spot)> Places(
            TrailSignSite site, IEnumerable<TrailStation> stations, double half, Room room)
        {
            foreach (var at in stations.Where(Outside))
                foreach (int side in new[] { site.Side, -site.Side })
                {
                    double sx = side * Math.Cos(at.Heading), sy = -side * Math.Sin(at.Heading);
                    foreach (double off in Outs(site, at, sx, sy, half, room))
                        yield return (at, new TrailSignSpot(at.X + sx * off, at.Y + sy * off, at.Comes));
                }
        }

        /// <summary>are the ground and the mask in, everywhere the sign may stand? Off the map there are none to wait for</summary>
        public bool Loaded(TrailSignSite site)
        {
            foreach (var at in site.Stations.Concat(site.Else))
                foreach (double aside in new[] { -FurthestOut, 0, FurthestOut })
                {
                    double x = at.X + Math.Cos(at.Heading) * aside, y = at.Y - Math.Sin(at.Heading) * aside;
                    if (!_ground.OnMap(x, y)) continue;
                    if (double.IsNaN(_ground.Height(x, y)) || (_ground.HasMask && !_ground.MaskHas(x, y))) return false;
                }
            return true;
        }

        /// <summary>how far out its middle could stand: the best places, then each metre from the best one, further out first</summary>
        IEnumerable<double> Outs(TrailSignSite site, TrailStation at, double sx, double sy, double half, Room room)
        {
            bool top = site.Reason == TrailSignReason.LiftTop;
            // he stands still at a lift's top, so there it may be further out
            double least = OwnLine + half, most = Math.Max(least, top ? FurthestOut : Most), best;
            if (top) yield return best = LiftSignOut + half;
            else if (room.Among) yield return best = least; // the canopy says nothing of the gaps: the nearest he can read
            else if (!_ground.HasMask) yield return best = most;
            else
            {
                bool groomed = _ground.MaskSample(at.X, at.Y, _px)[2] > 0.5;
                double edge = (groomed ? GroomedEdge.Find(_ground, at.X, at.Y, sx, sy, 1, FurthestOut, _px) : Forest(at, sx, sy))
                    ?? double.PositiveInfinity;
                // just off the groomed snow where there is room before the trees, else on its last metres
                double past = edge + half - Inside, on = Math.Max(least, Math.Min(Most, edge - half - Inside));
                bool fits = groomed && past <= Most;
                yield return best = fits ? Math.Max(least, past) : on;
                if (fits) yield return on;
            }
            for (double d = 1; d <= FurthestOut; d++)
            {
                if (best + d <= most) yield return best + d;
                if (best - d >= least) yield return best - d;
            }
        }

        double? Forest(TrailStation at, double sx, double sy)
        {
            for (double d = OwnLine; d <= FurthestOut; d += 1)
                if (Canopy(at.X + sx * d, at.Y + sy * d) >= GroomedEdge.Trees) return d;
            return null;
        }

        /// <summary>a gondola's top can be inside its lodge: a sign there waits until riders have been out of the door a while</summary>
        bool Outside(TrailStation at) => !Indoors(at.X, at.Y) && !Indoors((at.X + at.LastEye.x) / 2, (at.Y + at.LastEye.y) / 2);

        bool Indoors(double x, double y) => _buildingsNear.Any(b => b.box.Near(x, y, 0) && Geom2D.PointInPolygon(b.line, x, y));

        double Canopy(double x, double y) => _ground.HasMask && _ground.MaskHas(x, y) ? _ground.MaskSample(x, y, _px)[3] : 0;

        /// <summary>the snow under its left end, its middle and its right end</summary>
        static (double x, double y)[] Feet(TrailSignSpot spot, double half) =>
            new[] { spot.Across(-half), (spot.X, spot.Y), spot.Across(half) };

        /// <summary>the first thing wrong with a place, null when it is good</summary>
        /// <param name="stands">it has the place already, so its own circle is not in its way</param>
        TrailSignLeftWhy? Wrong(TrailSignSite site, TrailStation at, TrailSignSpot spot, double half, Room room, bool stands = false)
        {
            var feet = Feet(spot, half);
            if (!_ground.OnMap(spot.X, spot.Y)) return TrailSignLeftWhy.OffMap;
            foreach (var (x, y) in feet)
                foreach (var t in _taken)
                    if (Geom2D.Length(t.x - x, t.y - y) < t.r && !(stands && t.x == spot.X && t.y == spot.Y)) return t.why;
            if (feet.Any(p => Indoors(p.x, p.y))) return TrailSignLeftWhy.Building;
            if (feet.Any(p => _parks.Any(o => Geom2D.PointInPolygon(o, p.x, p.y)))) return TrailSignLeftWhy.Park;
            if (feet.Any(p => !(room.Tight ? _liftsTight : _lifts)(p.x, p.y))) return TrailSignLeftWhy.Lift;
            if (feet.Any(p => OnRun(p, at, room.Tight))) return TrailSignLeftWhy.Run;
            if (Rocky(feet[0]) || Rocky(feet[2])) return TrailSignLeftWhy.Rock;
            if (!(Math.Abs(_ground.Height(feet[0].x, feet[0].y) - _ground.Height(feet[2].x, feet[2].y)) <= room.Level))
                return TrailSignLeftWhy.Bank;
            double top = TrailSignKit.TopOf(site.Panels.Count);
            if (ByALamp(at, spot, half, top)) return TrailSignLeftWhy.Lamp;
            if (!room.Among && feet.Any(p => Canopy(p.x, p.y) >= GroomedEdge.Trees)) return TrailSignLeftWhy.Trees;
            if (_trees?.InTheWay(feet[0], feet[2], top, TreeGap) == true) return TrailSignLeftWhy.Trees;
            if (_trees != null && !ClearOfTrees(at, spot, half, top, room.Partly)) return TrailSignLeftWhy.Trees;
            var eye = room.Tight ? at.LastEye : at.Eye;
            double canopy = room.Among ? double.PositiveInfinity : room.Tight ? GroomedEdge.Trees : FewTrees;
            return Seen(eye, spot, canopy) ? (TrailSignLeftWhy?)null : TrailSignLeftWhy.Sight;
        }

        bool OnRun((double x, double y) p, TrailStation at, bool tight)
        {
            foreach (var (line, box) in _runsNear)
            {
                if (!box.Near(p.x, p.y, OtherLine)) continue;
                double away = Distance(line, p.x, p.y);
                if (away < OwnLine || (away < OtherLine && !tight && Distance(line, at.X, at.Y) > 1)) return true;
            }
            return false;
        }

        /// <summary>does the mask's rock show here once the winter's snow is on it?</summary>
        bool Rocky((double x, double y) p)
        {
            if (!_ground.HasMask || !_ground.MaskHas(p.x, p.y)) return false;
            double rock = _ground.MaskSample(p.x, p.y, _px)[0];
            if (rock <= Rock) return false;
            const double Near = 2; // the mask's own cell
            var snow = new RockSnow(Snow, RockSnow.Cliff(Slope(p, Exposure.RIDGE_D), Exposure.RIDGE_D));
            return snow.Mask(rock, Slope(p, Near), Near) > Rock;
        }

        /// <summary>the slope between the heights `d` m either side (radians)</summary>
        double Slope((double x, double y) p, double d) => Math.Atan(Geom2D.Length(
            _ground.Height(p.x + d, p.y) - _ground.Height(p.x - d, p.y),
            _ground.Height(p.x, p.y + d) - _ground.Height(p.x, p.y - d)) / (2 * d));

        static double Distance(double[][] line, double x, double y)
        {
            double d = double.PositiveInfinity;
            for (int i = 1; i < line.Length; i++)
                d = Math.Min(d, Geom2D.SegDist(x, y, line[i - 1][0], line[i - 1][1], line[i][0], line[i][1]));
            return d;
        }

        /// <summary>does a rider at `from` on his way down see the panels, over the ground and past buildings and any canopy closed
        /// to `trees`?</summary>
        bool Seen((double x, double y) from, TrailSignSpot spot, double trees)
        {
            double eye = _ground.Height(from.x, from.y), foot = _ground.Height(spot.X, spot.Y);
            if (double.IsNaN(foot)) return false;
            if (double.IsNaN(eye)) return true; // no ground to ask up there
            bool inside = Indoors(from.x, from.y);
            return SightLine.Clear((x, y) => _ground.Height(x, y) + (Canopy(x, y) >= trees || (!inside && Indoors(x, y)) ? TreesHigh : 0),
                from.x, from.y, eye + EyeHigh, spot.X, spot.Y, foot + PanelHigh, OverSight, SightStep);
        }
    }
}
