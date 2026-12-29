using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>
    /// Finds a sign its place across the run: on the edge of the groomed snow, or in front of the trees where nothing is groomed,
    /// but never so far out that a rider on the line can't read it; clear of every run's line and of all that stands there, and in
    /// sight of a rider coming down. The other side of the run is tried next, then further up the hill. No place is
    /// an answer too: a sign in the way is worse than none.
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
        /// <summary>the furthest out its middle stands, however wide the run: further, a name is too small to read from the line.
        /// How far out the edge is looked for, and its gap to the edge (m)</summary>
        const double Most = 13, FurthestOut = 18, Inside = 0.5;
        const double SlowRowClear = 8, SignsApart = 20, LiftSignOut = 8;
        /// <summary>the chase camera's height and the panels' middle, over the snow, and what may stand over the line between (m)</summary>
        const double EyeHigh = 2.5, PanelHigh = 2.3, OverSight = 0.2, SightStep = 2;
        /// <summary>what stands under his line of sight is this high: forest or a building always hides a sign (m). Where there is
        /// a choice a sign keeps clear of open forest too, by its share of canopy</summary>
        const double TreesHigh = 10, FewTrees = 0.2;

        readonly IPropGround _ground;
        /// <summary>every run's line and building's outline, and those near the sign being placed</summary>
        readonly IReadOnlyList<(double[][] line, LineBox box)> _runs, _buildings;
        List<(double[][] line, LineBox box)> _runsNear, _buildingsNear;
        readonly Func<double, double, bool> _clear, _clearTight;
        readonly List<(double x, double y, double r)> _taken = new List<(double, double, double)>();
        readonly double[] _px = new double[4];

        /// <param name="keepOut">circles where something else stands: gateways, trial gates (pack metres)</param>
        public TrailSignPlace(Features features, string slug, IPropGround ground, IEnumerable<(double x, double y, double r)> keepOut)
        {
            _ground = ground;
            _runs = features.Runs.Where(r => !r.Area && r.Points != null && r.Points.Length >= 2)
                .Select(r => (r.Points, new LineBox(r.Points))).ToList();
            _buildings = features.Buildings.Where(b => b.Points != null && b.Points.Length >= 3)
                .Select(b => (b.Points, new LineBox(b.Points))).ToList();
            var parks = features.Parks?.Parks.Select(p => p.Outline).Where(o => o != null && o.Length >= 3).ToList()
                ?? new List<double[][]>();
            Func<double, double, bool> Off(Func<double, double, bool> lifts) =>
                (x, y) => lifts(x, y) && !Indoors(x, y) && !parks.Any(p => Geom2D.PointInPolygon(p, x, y));
            _clear = Off(SlowSignSites.LiftClear(features, SlowSignSites.LIFT_LINE_CLEAR));
            _clearTight = Off(SlowSignSites.LiftClear(features, LiftLine));
            _taken.AddRange(keepOut);
            _taken.AddRange(SlowSets.Rows(features, SlowSignSites.Sites(features, slug)).Select(r => (r.X, r.Y, SlowRowClear + r.Offset)));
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
            else if (Search(site, wide / 2) is TrailSignSpot found) spot = new TrailSignSpot(found.X, found.Y, turned ?? found.Heading);
            if (spot != null) _taken.Add((spot.Value.X, spot.Value.Y, SignsApart));
            return true;
        }

        /// <summary>the first place with all its room, else the first where only the least is kept, on a bank only if it must</summary>
        TrailSignSpot? Search(TrailSignSite site, double half)
        {
            const double Round = 150; // past the farthest station and its reader
            _runsNear = _runs.Where(r => r.box.Near(site.X, site.Y, Round)).ToList();
            _buildingsNear = _buildings.Where(b => b.box.Near(site.X, site.Y, Round)).ToList();
            foreach (var stations in new[] { site.Stations, site.Else })
                foreach (var (tight, level) in new[] { (false, Level), (true, LevelTight), (true, double.PositiveInfinity) })
                    foreach (var at in stations.Where(Outside))
                        foreach (int side in new[] { site.Side, -site.Side })
                            if (Across(site, at, side, half, tight, level) is TrailSignSpot found
                                && _ground.OnMap(found.X, found.Y)) return found;
            return null;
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

        TrailSignSpot? Across(TrailSignSite site, TrailStation at, int side, double half, bool tight, double level)
        {
            double sx = side * Math.Cos(at.Heading), sy = -side * Math.Sin(at.Heading);
            foreach (double off in Outs(site, at, sx, sy, half))
            {
                var spot = new TrailSignSpot(at.X + sx * off, at.Y + sy * off, at.Comes);
                if (Free(at, spot, half, tight) && Even(spot, half, level)
                    && (tight ? Seen(at.LastEye, spot, GroomedEdge.Trees) : Seen(at.Eye, spot, FewTrees))) return spot;
            }
            return null;
        }

        /// <summary>how far out its middle could stand: the best places, then each metre from the best one, further out first</summary>
        IEnumerable<double> Outs(TrailSignSite site, TrailStation at, double sx, double sy, double half)
        {
            bool top = site.Reason == TrailSignReason.LiftTop;
            // he stands still at a lift's top, so there it may be further out
            double least = OwnLine + half, most = Math.Max(least, top ? FurthestOut : Most), best;
            if (top) yield return best = LiftSignOut + half;
            else if (!_ground.HasMask) yield return best = most;
            else
            {
                bool groomed = _ground.MaskSample(at.X, at.Y, _px)[2] > 0.5;
                double edge = (groomed ? GroomedEdge.Find(_ground, at.X, at.Y, sx, sy, 1, FurthestOut, _px) : Forest(at, sx, sy))
                    ?? double.PositiveInfinity;
                // just off the groomed snow where there is room before the trees, else on its last metres
                double past = edge + half - Inside, on = Math.Max(least, Math.Min(Most, edge - half - Inside));
                bool room = groomed && past <= Most;
                yield return best = room ? Math.Max(least, past) : on;
                if (room) yield return on;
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

        bool Free(TrailStation at, TrailSignSpot spot, double half, bool tight)
        {
            foreach (double along in new[] { -half, 0, half })
            {
                var (x, y) = spot.Across(along);
                if (Canopy(x, y) >= GroomedEdge.Trees || _taken.Any(t => Geom2D.Length(t.x - x, t.y - y) < t.r)) return false;
                foreach (var (line, box) in _runsNear)
                {
                    if (!box.Near(x, y, OtherLine)) continue;
                    double away = Distance(line, x, y);
                    if (away < OwnLine || (away < OtherLine && !tight && Distance(line, at.X, at.Y) > 1)) return false;
                }
                if (!(tight ? _clearTight : _clear)(x, y)) return false;
            }
            return true;
        }

        bool Even(TrailSignSpot spot, double half, double level)
        {
            var (lx, ly) = spot.Across(-half);
            var (rx, ry) = spot.Across(half);
            return Math.Abs(_ground.Height(lx, ly) - _ground.Height(rx, ry)) <= level && !Rocky(lx, ly) && !Rocky(rx, ry);
        }

        bool Rocky(double x, double y) => _ground.HasMask && _ground.MaskHas(x, y) && _ground.MaskSample(x, y, _px)[0] > Rock;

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
