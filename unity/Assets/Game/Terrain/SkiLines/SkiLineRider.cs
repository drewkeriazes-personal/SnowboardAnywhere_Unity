using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// Rides the day's lines down the open faces, the same ones each time for a pack: riders cross the top of a face and drop
    /// in where they like, link turns down the fall line, go round the trees and over the groomers, and are done on the flat or
    /// in the track of someone before them.
    /// </summary>
    public sealed class SkiLineRider
    {
        /// <summary>
        /// The same riders every time, so a line is a place to know. These ones left lines at 9:30 on all three faces Vail's
        /// Back Bowls signs look out on; a change to what is drawn from the random, or when, moves them all.
        /// </summary>
        public const int Seed = 888;
        /// <summary>lines a day for each square km of open face</summary>
        const double LinesPerKm2 = 110;
        /// <summary>m: a step, and the shortest line worth one and the longest</summary>
        const double Step = 1, Shortest = 48, Longest = 3000;
        const int StepsPerPoint = 4;
        /// <summary>slopes (rise over run): a face to ride, too steep for one, where a drop-in starts and where a run is out</summary>
        const double Face = 0.2, Cliff = 1.2, Top = 0.14, Flat = 0.09;
        /// <summary>m: how far up a face a drop-in is looked for</summary>
        const double Climb = 700;
        /// <summary>the share of groups that cross the top first, and how much a traverse drops (rise over run)</summary>
        const double Crossing = 0.6, CrossingDrop = 0.06;
        const double CrossingWidth = 1.15;
        /// <summary>the share of groups that go where the last one went</summary>
        const double Following = 0.5;
        /// <summary>the share of riders who stay on a groomer they come to, and how wide one the rest still cross (m)</summary>
        const double StayOn = 0.35, Groomer = 80;
        /// <summary>m: riders in someone's track this long stay in it</summary>
        const double Followed = 45;
        /// <summary>m over which a groove comes in at a line's ends</summary>
        const double Taper = 10;
        /// <summary>radians off the way he is going that a rider looks for room, the least first</summary>
        static readonly double[] Ways = { 0, 0.25, -0.25, 0.5, -0.5, 0.8, -0.8, 1.15, -1.15 };
        /// <summary>how far off it he goes for fresh snow</summary>
        static readonly double[] FreshWays = { 0, 0.15, -0.15, 0.3, -0.3, 0.5, -0.5 };
        /// <summary>m, a cell of the snow already ridden</summary>
        const double Fresh = 6;

        readonly SkiLineGround _ground;
        readonly Random _random;
        /// <summary>the line, from 1, first through each cell of <see cref="Fresh"/> m, and the cells across</summary>
        readonly int[] _through;
        readonly int _across;
        readonly List<SkiLine> _lines = new List<SkiLine>();

        readonly struct DropIn
        {
            public readonly double X, Y, Heading, Rank;
            public DropIn(double x, double y, double heading, double rank) { X = x; Y = y; Heading = heading; Rank = rank; }
        }

        SkiLineRider(SkiLineGround ground, int seed)
        {
            _ground = ground;
            _random = new Random(seed);
            _across = (int)(ground.Width * SkiLineGround.Res / Fresh) + 1;
            _through = new int[_across * ((int)(ground.Height * SkiLineGround.Res / Fresh) + 1)];
        }

        /// <summary>the day's lines, the first ridden first</summary>
        public static List<SkiLine> Day(SkiLineGround ground, int seed = Seed)
        {
            var rider = new SkiLineRider(ground, seed);
            var drops = rider.DropIns();
            drops.Sort((a, b) => a.Rank.CompareTo(b.Rank));
            foreach (var d in drops) rider.RideDown(d);
            rider._lines.Sort((a, b) => a.Rank.CompareTo(b.Rank));
            return rider._lines;
        }

        double Between(double from, double to) => from + (to - from) * _random.NextDouble();

        List<DropIn> DropIns()
        {
            const double grid = 40;
            var faces = new List<(double X, double Y)>();
            for (double y = _ground.MinY + grid / 2; y < _ground.MinY + _ground.Height * SkiLineGround.Res; y += grid)
                for (double x = _ground.MinX + grid / 2; x < _ground.MinX + _ground.Width * SkiLineGround.Res; x += grid)
                    if (_ground.Open(x, y) && Slope(x, y, out _) is double s && s > Face && s < Cliff) faces.Add((x, y));
            var drops = new List<DropIn>();
            double wanted = faces.Count * grid * grid / 1e6 * LinesPerKm2;
            (double X, double Y) face = default;
            for (int tries = 0; drops.Count < wanted && tries < 20 * wanted; tries++)
            {
                // some follow the ones before them to the same face, which leaves others alone
                if (tries == 0 || _random.NextDouble() > Following) face = faces[_random.Next(faces.Count)];
                if (_random.NextDouble() < 0.25 + _ground.Ridden(face.X, face.Y))
                    Group(face.X + Between(-grid, grid), face.Y + Between(-grid, grid), drops);
            }
            return drops;
        }

        /// <summary>the riders who drop in together from the top of the face under (x, y)</summary>
        void Group(double x, double y, List<DropIn> drops)
        {
            if (!ClimbToTop(ref x, ref y, out double down)) return;
            double first = _random.NextDouble();
            double Rank(double wait) => Math.Min(0.999, first + (1 - first) * wait);
            var top = _random.NextDouble() < Crossing ? Cross(x, y, down, first) : null;
            if (top == null)
            {
                drops.Add(new DropIn(x, y, down, first));
                return;
            }
            var p = top.Points;
            // a few close together, then a gap: how riders spread along a ridge
            double at = Between(5, 60);
            while (at < (p.Count - 1) * StepsPerPoint * Step)
            {
                int k = (int)(at / (StepsPerPoint * Step));
                double along = Math.Atan2(p[k + 1].Y - p[k].Y, p[k + 1].X - p[k].X);
                drops.Add(new DropIn(p[k].X, p[k].Y, along, Rank(0.02 + 0.5 * _random.NextDouble() * _random.NextDouble())));
                at += _random.NextDouble() < 0.45 ? Between(13, 28) : Between(45, 180);
            }
        }

        /// <summary>up the fall line to where the face begins; false for a face with no open top</summary>
        bool ClimbToTop(ref double x, ref double y, out double down)
        {
            down = 0;
            double climbed = 0;
            for (; climbed < Climb; climbed += 4)
            {
                if (!(Slope(x, y, out double way) is double s) || !_ground.Open(x, y)) break;
                down = way;
                double nx = x - Math.Cos(way) * 4, ny = y - Math.Sin(way) * 4;
                if (s < Top) return climbed > 0;
                if (!_ground.Open(nx, ny)) return true;
                x = nx; y = ny;
            }
            return false;
        }

        /// <summary>the slope at (x, y), null where the heights end, and the way down it</summary>
        double? Slope(double x, double y, out double down)
        {
            down = 0;
            if (!_ground.Fall(x, y, out double e, out double n)) return null;
            down = Math.Atan2(n, e);
            return Geom2D.Length(e, n);
        }

        /// <summary>a traverse from the top of a face, a little downhill the whole way; null when there is no room for one</summary>
        SkiLine Cross(double x, double y, double down, double rank)
        {
            double side = _random.NextDouble() < 0.5 ? 1 : -1, length = Between(120, 550);
            var line = new Tracer(rank, true);
            double heading = down + side * 1.4;
            for (double gone = 0; gone < length; gone += Step)
            {
                if (!(Slope(x, y, out double way) is double s) || s < Flat) break;
                double across = way + side * Math.Acos(Math.Min(1, CrossingDrop / s));
                if (!Room(x, y, 0, ref across)) break;
                heading += Turn(heading, across) * Step / 18;
                x += Math.Cos(heading) * Step; y += Math.Sin(heading) * Step;
                if (!_ground.Open(x, y)) break;
                line.Add(x, y);
            }
            return Keep(line);
        }

        void RideDown(DropIn d)
        {
            double x = d.X, y = d.Y, way = d.Heading;
            // his own turns: how long a pair is and how far across the hill he takes it, a little different each time
            double pair = Between(22, 60), swing = Between(0.55, 1.05), phase = _random.NextDouble() < 0.5 ? 0 : Math.PI;
            double thisPair = pair, thisSwing = swing;
            double followed = 0, groomed = 0;
            int me = _lines.Count + 1;
            var line = new Tracer(d.Rank, false);
            for (double gone = 0; gone < Longest; gone += Step)
            {
                if (!(Slope(x, y, out double down) is double s) || s < Flat && gone > Shortest || s > Cliff) break;
                double free = down;
                if (!Room(x, y, me, ref free)) break;
                bool tight = Math.Abs(free - down) > 0.3;
                way += Turn(way, free) * Step / (tight ? 8 : 16);
                double half = Math.Floor(phase / Math.PI);
                phase += 2 * Math.PI * Step / (tight ? Math.Min(thisPair, 20) : thisPair);
                if (Math.Floor(phase / Math.PI) != half)
                {
                    thisPair = pair * Between(0.7, 1.35);
                    thisSwing = swing * Between(0.75, 1.15);
                }
                // on the flatter ground he runs straight
                double turn = thisSwing * Math.Sin(phase) * Geom2D.SmoothStep(s, 0.1, 0.3) * Math.Min(1, gone / 15) * (tight ? 0.5 : 1);
                x += Math.Cos(way + turn) * Step; y += Math.Sin(way + turn) * Step;
                if (!_ground.Rideable(x, y)) break;
                if (!_ground.Open(x, y))
                {
                    if (groomed == 0 && _random.NextDouble() < StayOn || groomed > Groomer) break;
                    if (groomed == 0) Keep(line);
                    groomed += Step;
                    line = new Tracer(d.Rank, false);
                    continue;
                }
                groomed = 0;
                line.Add(x, y);
                followed = Math.Max(0, followed + (Mark(x, y, me) ? Step : -Step / 2));
                if (followed > Followed) break;
            }
            Keep(line);
        }

        /// <summary>
        /// Is there room to go on? <paramref name="way"/> is turned to the nearest way that has it: open snow 10 and 20 m on, as
        /// wide as his turns, and fresh if there is any near his way. <paramref name="me"/> is his line, 0 for one who
        /// does not look for fresh snow.
        /// </summary>
        bool Room(double x, double y, int me, ref double way)
        {
            if (me > 0)
                foreach (double off in FreshWays)
                    if (Clear(x, y, way + off, me)) { way += off; return true; }
            foreach (double off in Ways)
                if (Clear(x, y, way + off, 0)) { way += off; return true; }
            // nothing wide enough: straight on through what gap there is
            return _ground.Rideable(x + 3 * Math.Cos(way), y + 3 * Math.Sin(way));
        }

        bool Clear(double x, double y, double way, int me)
        {
            const double wide = 4;
            double c = Math.Cos(way), s = Math.Sin(way);
            for (int k = 1; k <= 2; k++)
            {
                double fx = x + 10 * k * c, fy = y + 10 * k * s;
                for (int side = -1; side <= 1; side++)
                {
                    double px = fx - side * wide * s, py = fy + side * wide * c;
                    if (!_ground.Rideable(px, py) || me > 0 && _through[Cell(px, py)] is int by && by != 0 && by != me) return false;
                }
            }
            return true;
        }

        static double Turn(double from, double to) => Math.IEEERemainder(to - from, 2 * Math.PI);

        /// <summary>he goes through (x, y): true where someone was before him</summary>
        bool Mark(double x, double y, int me)
        {
            int at = Cell(x, y);
            int last = _through[at];
            if (last != 0 && last != me) return true;
            _through[at] = me;
            return false;
        }

        int Cell(double x, double y) =>
            (int)((y - _ground.MinY) / Fresh) * _across + (int)((x - _ground.MinX) / Fresh);

        SkiLine Keep(Tracer t)
        {
            var line = t.Line(Shortest);
            if (line != null) _lines.Add(line);
            return line;
        }

        /// <summary>the steps of one line, and the points it is drawn from</summary>
        sealed class Tracer
        {
            readonly double _rank;
            readonly bool _traverse;
            readonly List<(double X, double Y)> _steps = new List<(double, double)>();

            public Tracer(double rank, bool traverse) { _rank = rank; _traverse = traverse; }

            public void Add(double x, double y) => _steps.Add((x, y));

            public SkiLine Line(double shortest)
            {
                int arcs = (_steps.Count - 1) / StepsPerPoint;
                double length = arcs * StepsPerPoint * Step;
                if (length < shortest) return null;
                var line = new SkiLine(_rank, _traverse);
                for (int k = 0; k <= arcs; k++)
                {
                    var (x, y) = _steps[k * StepsPerPoint];
                    double at = k * StepsPerPoint * Step, end = Math.Min(1, Math.Min(at, length - at) / Taper);
                    line.Points.Add(new SkiLinePoint(x, y, k < arcs ? Bow(k * StepsPerPoint) : 0, end * (_traverse ? CrossingWidth : 1)));
                }
                return line;
            }

            double Bow(int from)
            {
                var a = _steps[from]; var m = _steps[from + StepsPerPoint / 2]; var b = _steps[from + StepsPerPoint];
                double cx = b.X - a.X, cy = b.Y - a.Y;
                return (cx * (m.Y - a.Y) - cy * (m.X - a.X)) / Geom2D.Length(cx, cy);
            }
        }
    }
}
