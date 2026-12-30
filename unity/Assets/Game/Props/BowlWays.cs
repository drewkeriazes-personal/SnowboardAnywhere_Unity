using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a bowl, glade or park drawn as an outline that a rider gets into from a lift's top, downhill all the way</summary>
    public sealed class BowlWay
    {
        public RunFeature Bowl;
        /// <summary>the lift's ends (pack metres)</summary>
        public double[] Bottom, Top;
        /// <summary>how far he rides to be in its upper half (m)</summary>
        public double Ride;
        /// <summary>the way he sets off (radians clockwise from north)</summary>
        public double Leaves;
    }

    /// <summary>why no lift's sign names a bowl: no heights to tell by, for lessons or racing, a hike or a climb, or too far; or
    /// there is a way</summary>
    public enum BowlWhy { NoHeights, Lesson, Climb, Far, HasWay }

    /// <summary>
    /// The way from each lift's top into the bowls that have an outline and no line down: found by riding downhill on the pack's
    /// ground, a grid step at a time. A run drawn as a line is <see cref="RunLines"/>'s.
    /// </summary>
    public sealed class BowlWays
    {
        /// <summary>the search's grid; he sets off from anywhere this near the lift's top (m)</summary>
        const double Cell = 8, Unload = 30;
        /// <summary>what he may climb in all: a flat summit's bumps, or a short skate (m)</summary>
        const double MostClimb = 3;
        /// <summary>the longest ride to one: 45 s at 40 km/h; and how far it is looked for to say why there is none (m)</summary>
        const double Longest = 500, Looked = 1000;
        /// <summary>nobody is sent down steeper than this</summary>
        static readonly double Steepest = Math.Tan(54 * Math.PI / 180);
        /// <summary>a longer way to the same place is worth keeping only if it climbs this much less (m)</summary>
        const double Saves = 0.5;
        /// <summary>an outline that drops less is a beginners' area or a playground (m)</summary>
        const double LeastDrop = 12;

        static readonly Regex Lessons = new Regex(@"\b(learning|training|beginner|rac(e|ing)|slalom|adventure)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Hike = new Regex(@"\bhik(e|ing)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        sealed class Outline
        {
            public readonly RunFeature Run;
            public readonly LineBox Box;
            public readonly double Top, Middle;
            public readonly BowlWhy? Never;

            public Outline(RunFeature run)
            {
                Run = run;
                Box = new LineBox(run.Points);
                double foot = run.Points.Min(p => p[2]);
                Top = run.Points.Max(p => p[2]);
                Middle = (Top + foot) / 2;
                Never = Hike.IsMatch(run.Name) ? BowlWhy.Climb
                    : Lessons.IsMatch(run.Name) || Top - foot < LeastDrop ? BowlWhy.Lesson : (BowlWhy?)null;
            }

            public bool Holds(Place p) => Box.Near(p.X, p.Y, 0) && Geom2D.PointInPolygon(Run.Points, p.X, p.Y);

            /// <summary>the packs grade a bowl extreme when it is hiked to, so one that starts over the lift is</summary>
            public bool Over(double[] top) => Run.Difficulty == "extreme" && Top > top[2] + MostClimb;
        }

        /// <summary>a grid point he can ride to, by the shortest way for what it climbs</summary>
        readonly struct Place
        {
            public readonly int I, J;
            public readonly double X, Y, Z, Ride, Climbed;
            /// <summary>the place before it in the list; -1: he sets off here</summary>
            public readonly int From;

            public Place(int i, int j, double x, double y, double z, double ride, double climbed, int from)
            {
                (I, J, X, Y, Z, Ride, Climbed, From) = (i, j, x, y, z, ride, climbed, from);
            }
        }

        readonly Func<double, double, double> _height;
        readonly List<Outline> _outlines;
        readonly List<(LiftFeature lift, double[] bottom, double[] top)> _lifts;
        readonly Dictionary<(double[] top, bool climbs), List<Place>> _looked =
            new Dictionary<(double[], bool), List<Place>>();

        /// <summary>every way there is, the shortest first</summary>
        public IReadOnlyList<BowlWay> Ways { get; }

        /// <param name="height">the ground (NaN: not known)</param>
        public BowlWays(Features features, Func<double, double, double> height)
        {
            _height = height;
            _lifts = TrailSignSites.LiftEnds(features);
            var lines = new HashSet<string>(RunLines.Of(features).Select(l => l.Name));
            _outlines = features.Runs.Where(r => r.Area && RunLines.Signs(r) && !lines.Contains(r.Name)
                && r.Points != null && r.Points.Length >= 3 && RunLines.HasHeights(r)).Select(r => new Outline(r)).ToList();
            Ways = _lifts.SelectMany(l => From(l.bottom, l.top)).OrderBy(w => w.Ride).ThenBy(w => w.Bowl.Name, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// a pack's, on its 4 m ground, or 16 m where it has none; null with neither. Never the finest: the game loads that as the
        /// rider comes, and the signs must not hang on what is in. Slow, so for a worker.
        /// </summary>
        public static BowlWays Of(PackReader pack)
        {
            var ground = pack.Coarse ?? pack.Mid;
            return ground == null ? null : new BowlWays(pack.Features, new WholeGround(ground).Height);
        }

        IEnumerable<BowlWay> From(double[] bottom, double[] top)
        {
            var near = Near(top, Longest).Where(o => o.Never == null && !o.Over(top)).ToList();
            if (near.Count == 0) yield break;
            var places = Down(top, Longest, false);
            foreach (var bowl in near)
            {
                int end = Into(places, bowl);
                if (end >= 0)
                    yield return new BowlWay
                    {
                        Bowl = bowl.Run, Bottom = bottom, Top = top, Ride = places[end].Ride, Leaves = Leaves(places, top, end, bowl),
                    };
            }
        }

        IEnumerable<Outline> Near(double[] top, double reach) => _outlines.Where(o => o.Box.Near(top[0], top[1], reach));

        static int Into(List<Place> places, Outline bowl) => places.FindIndex(p => p.Z >= bowl.Middle && bowl.Holds(p));

        /// <summary>everywhere he can ride to from a lift's top within `reach` metres, the nearest first</summary>
        /// <param name="climbs">as if climbing were free, to tell a climb from a long way</param>
        List<Place> Down(double[] top, double reach, bool climbs)
        {
            int half = (int)(reach / Cell), across = 2 * half + 1;
            var ground = new double[across, across];
            var least = new double[across, across];
            for (int i = 0; i < across; i++)
                for (int j = 0; j < across; j++)
                {
                    ground[i, j] = _height(top[0] + (i - half) * Cell, top[1] + (j - half) * Cell);
                    least[i, j] = double.PositiveInfinity;
                }
            // by whole metres ridden: a step is longer than one, so a list is complete when its turn comes
            var due = new List<Place>[(int)reach + 1];
            void Ride(int i, int j, double step, double z, double ridden, double climbed, int from)
            {
                if (i < 0 || j < 0 || i >= across || j >= across || ridden + step > reach) return;
                double up = ground[i, j] - z;
                if (!(up >= -Steepest * step)) return; // NaN too
                if (!climbs) climbed += Math.Max(0, up);
                if (climbed > MostClimb || climbed > least[i, j] - Saves) return;
                ref var list = ref due[(int)(ridden + step)];
                (list ??= new List<Place>()).Add(new Place(i, j, top[0] + (i - half) * Cell, top[1] + (j - half) * Cell,
                    ground[i, j], ridden + step, climbed, from));
            }
            int start = (int)(Unload / Cell);
            for (int i = -start; i <= start; i++)
                for (int j = -start; j <= start; j++)
                {
                    double away = Cell * Geom2D.Length(i, j);
                    if (away <= Unload) Ride(half + i, half + j, away, ground[half, half], 0, 0, -1);
                }
            var places = new List<Place>();
            foreach (var list in due)
            {
                if (list == null) continue;
                foreach (var p in list)
                {
                    if (p.Climbed > least[p.I, p.J] - Saves) continue;
                    least[p.I, p.J] = p.Climbed;
                    places.Add(p);
                    for (int i = -1; i <= 1; i++)
                        for (int j = -1; j <= 1; j++)
                            if (i != 0 || j != 0)
                                Ride(p.I + i, p.J + j, Cell * Geom2D.Length(i, j), p.Z, p.Ride, p.Climbed, places.Count - 1);
                }
            }
            return places;
        }

        /// <summary>
        /// the way he sets off for a bowl. A way on the grid zigzags, so it is straightened: to the furthest place on it he can ride
        /// straight to. Into a bowl that starts at the lift there is no way to follow: to the middle of its first metres
        /// </summary>
        double Leaves(List<Place> places, double[] top, int end, Outline bowl)
        {
            double shows = TrailSignSites.Shows;
            if (places[end].Ride < shows)
            {
                var first = places.Where(p => p.Ride <= places[end].Ride + shows && bowl.Holds(p)).ToList();
                return Math.Atan2(first.Average(p => p.X) - top[0], first.Average(p => p.Y) - top[1]);
            }
            var way = new List<Place>();
            for (int i = end; i >= 0 && places[i].Ride >= shows; i = places[i].From) way.Add(places[i]);
            way.Reverse();
            var aim = way[0];
            foreach (var p in way.TakeWhile(p => Straight(top, p))) aim = p;
            return Math.Atan2(aim.X - top[0], aim.Y - top[1]);
        }

        bool Straight(double[] top, Place to)
        {
            double dx = to.X - top[0], dy = to.Y - top[1], length = Geom2D.Length(dx, dy);
            int steps = Math.Max(1, (int)Math.Ceiling(length / Cell));
            double z = _height(top[0], top[1]), climbed = 0;
            for (int i = 1; i <= steps; i++)
            {
                double next = _height(top[0] + dx * i / steps, top[1] + dy * i / steps), up = next - z;
                climbed += Math.Max(0, up);
                if (!(up >= -Steepest * length / steps) || climbed > MostClimb) return false;
                z = next;
            }
            return true;
        }

        /// <summary>why no sign names a bowl, by the best of its outlines. It looks further than the signs do: only for
        /// a report</summary>
        public BowlWhy Why(string name)
        {
            var bowls = _outlines.Where(o => o.Run.Name == name).ToList();
            if (bowls.Count == 0) return BowlWhy.NoHeights;
            if (Ways.Any(w => w.Bowl.Name == name)) return BowlWhy.HasWay;
            var open = bowls.Where(o => o.Never == null).ToList();
            if (open.Count == 0) return bowls[0].Never.Value;
            bool Found(bool climbs) => open.Any(o => _lifts.Any(l => o.Box.Near(l.top[0], l.top[1], Looked)
                && (climbs || !o.Over(l.top)) && Into(LookedFrom(l.top, climbs), o) >= 0));
            return !Found(false) && Found(true) ? BowlWhy.Climb : BowlWhy.Far;
        }

        List<Place> LookedFrom(double[] top, bool climbs)
        {
            if (!_looked.TryGetValue((top, climbs), out var places))
                _looked[(top, climbs)] = places = Down(top, Looked, climbs);
            return places;
        }

        /// <summary>one height set, each tile read when it is first asked for and kept, whatever the game has loaded of it</summary>
        sealed class WholeGround
        {
            readonly HeightSet _pack, _own;
            readonly bool[,] _asked;

            public WholeGround(HeightSet pack)
            {
                (_pack, _own) = (pack, new HeightSet("", pack.Meta));
                _asked = new bool[pack.Meta.TilesX, pack.Meta.TilesY];
            }

            public double Height(double x, double y)
            {
                // a height is made of the samples half a cell round it, which may be in the next tile
                double round = _pack.Meta.Res / 2;
                int Tile(double at) => (int)Math.Floor(at / _pack.Size);
                double east = x - _pack.Meta.MinX, north = y - _pack.Meta.MinY;
                for (int tx = Tile(east - round); tx <= Tile(east + round); tx++)
                    for (int ty = Tile(north - round); ty <= Tile(north + round); ty++)
                    {
                        if (tx < 0 || ty < 0 || tx >= _pack.Meta.TilesX || ty >= _pack.Meta.TilesY || _asked[tx, ty]) continue;
                        _asked[tx, ty] = true;
                        if (_pack.ReadTile(tx, ty) is float[] heights) _own.SetTile(tx, ty, heights);
                    }
                return _own.Sample(x, y);
            }
        }
    }
}
