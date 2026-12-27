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
        /// <summary>the furthest out its middle stands, however wide the run: further, a name is too small to read from the line.
        /// How far out the edge is looked for, and its gap to the edge (m)</summary>
        const double Most = 13, FurthestOut = 18, Inside = 0.5;
        const double SlowRowClear = 8, SignsApart = 9, LiftSignOut = 8;
        /// <summary>the chase camera's height and the panels' middle, over the snow, and what may stand over the line between (m)</summary>
        const double EyeHigh = 2.5, PanelHigh = 2.3, OverSight = 0.2, SightStep = 2;
        /// <summary>trees under his line of sight are this high: closed forest always hides a sign (m)</summary>
        const double TreesHigh = 10;

        readonly IPropGround _ground;
        readonly IReadOnlyList<RunFeature> _runs;
        readonly Func<double, double, bool> _clear;
        readonly List<(double x, double y, double r)> _taken = new List<(double, double, double)>();
        readonly double[] _px = new double[4];

        /// <param name="keepOut">circles where something else stands: gateways, trial gates (pack metres)</param>
        public TrailSignPlace(Features features, string slug, IPropGround ground, IEnumerable<(double x, double y, double r)> keepOut)
        {
            _ground = ground;
            _runs = features.Runs.Where(r => !r.Area && r.Points != null && r.Points.Length >= 2).ToList();
            var structures = SlowSignSites.SignClear(features);
            var parks = features.Parks?.Parks.Select(p => p.Outline).Where(o => o != null && o.Length >= 3).ToList()
                ?? new List<double[][]>();
            _clear = (x, y) => structures(x, y) && !parks.Any(p => Geom2D.PointInPolygon(p, x, y));
            _taken.AddRange(keepOut);
            _taken.AddRange(SlowSets.Rows(features, SlowSignSites.Sites(features, slug)).Select(r => (r.X, r.Y, SlowRowClear + r.Offset)));
        }

        /// <summary>
        /// a place for `site`'s sign, `wide` metres across, taken from then on; null when there is none. False while the ground
        /// or the mask there is not loaded: ask again.
        /// </summary>
        public bool Find(TrailSignSite site, double wide, out TrailSignSpot? spot)
        {
            spot = null;
            if (!Loaded(site)) return false;
            foreach (var at in site.Stations)
                foreach (int side in new[] { site.Side, -site.Side })
                    if (Across(site, at, side, wide) is TrailSignSpot found)
                    {
                        spot = found;
                        _taken.Add((found.X, found.Y, SignsApart));
                        return true;
                    }
            return true;
        }

        /// <summary>a place given by hand is taken as it is</summary>
        public void Take(TrailSignSpot spot) => _taken.Add((spot.X, spot.Y, SignsApart));

        bool Loaded(TrailSignSite site)
        {
            foreach (var at in site.Stations)
                foreach (double aside in new[] { -FurthestOut, 0, FurthestOut })
                {
                    double x = at.X + Math.Cos(at.Heading) * aside, y = at.Y - Math.Sin(at.Heading) * aside;
                    if (double.IsNaN(_ground.Height(x, y)) || (_ground.HasMask && !_ground.MaskHas(x, y))) return false;
                }
            return true;
        }

        TrailSignSpot? Across(TrailSignSite site, TrailStation at, int side, double wide)
        {
            double sx = side * Math.Cos(at.Heading), sy = -side * Math.Sin(at.Heading);
            foreach (double off in Outs(site, at, sx, sy, wide / 2))
            {
                var spot = new TrailSignSpot(at.X + sx * off, at.Y + sy * off, at.Heading);
                if (Free(at, spot, wide / 2) && Seen(at, spot)) return spot;
            }
            return null;
        }

        /// <summary>how far out its middle could stand, the best first</summary>
        IEnumerable<double> Outs(TrailSignSite site, TrailStation at, double sx, double sy, double half)
        {
            if (site.Reason == TrailSignReason.LiftTop) { yield return LiftSignOut + half; yield break; }
            double least = OwnLine + half;
            if (!_ground.HasMask) { yield return Math.Max(least, Most); yield break; }
            bool groomed = _ground.MaskSample(at.X, at.Y, _px)[2] > 0.5;
            double edge = (groomed ? GroomedEdge.Find(_ground, at.X, at.Y, sx, sy, 1, FurthestOut, _px) : Forest(at, sx, sy))
                ?? double.PositiveInfinity;
            // just off the groomed snow where there is room before the trees, else on its last metres
            if (groomed && edge + half - Inside <= Most) yield return Math.Max(least, edge + half - Inside);
            yield return Math.Max(least, Math.Min(Most, edge - half - Inside));
        }

        double? Forest(TrailStation at, double sx, double sy)
        {
            for (double d = OwnLine; d <= FurthestOut; d += 1)
                if (Canopy(at.X + sx * d, at.Y + sy * d) >= GroomedEdge.Trees) return d;
            return null;
        }

        double Canopy(double x, double y) => _ground.HasMask && _ground.MaskHas(x, y) ? _ground.MaskSample(x, y, _px)[3] : 0;

        bool Free(TrailStation at, TrailSignSpot spot, double half)
        {
            foreach (double along in new[] { -half, 0, half })
            {
                var (x, y) = spot.Across(along);
                if (Canopy(x, y) >= GroomedEdge.Trees || !_clear(x, y)) return false;
                if (_taken.Any(t => Geom2D.Length(t.x - x, t.y - y) < t.r)) return false;
                foreach (var r in _runs)
                {
                    double away = Distance(r.Points, x, y);
                    if (away < OwnLine || (away < OtherLine && Distance(r.Points, at.X, at.Y) > 1)) return false;
                }
            }
            return true;
        }

        static double Distance(double[][] line, double x, double y)
        {
            double d = double.PositiveInfinity;
            for (int i = 1; i < line.Length; i++)
                d = Math.Min(d, Geom2D.SegDist(x, y, line[i - 1][0], line[i - 1][1], line[i][0], line[i][1]));
            return d;
        }

        /// <summary>does a rider on his way down see the panels, over the ground and past the trees?</summary>
        bool Seen(TrailStation at, TrailSignSpot spot)
        {
            double eye = _ground.Height(at.EyeX, at.EyeY), foot = _ground.Height(spot.X, spot.Y);
            if (double.IsNaN(foot)) return false;
            if (double.IsNaN(eye)) return true; // no ground to ask up there
            return SightLine.Clear((x, y) => _ground.Height(x, y) + (Canopy(x, y) >= GroomedEdge.Trees ? TreesHigh : 0),
                at.EyeX, at.EyeY, eye + EyeHigh, spot.X, spot.Y, foot + PanelHigh, OverSight, SightStep);
        }
    }
}
