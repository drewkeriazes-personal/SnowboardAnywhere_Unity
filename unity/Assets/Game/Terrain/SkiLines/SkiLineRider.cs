using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// Rides the day's lines down the open faces, the same ones each time for a pack: riders come onto a face where one starts,
    /// some by a traverse across its top, link turns down the fall line, go round the trees and over the groomers, and are done
    /// on the flat, on a groomer, in the trees or in the track of someone before them. A track that would stop anywhere else is
    /// not left at all: each line is one rider's whole run.
    /// </summary>
    public sealed class SkiLineRider
    {
        /// <summary>
        /// The same riders every time, so a line is a place to know. These ones left lines at 9:30 on all three faces Vail's
        /// Back Bowls signs look out on; a change to what is drawn from the random, or when, moves them all.
        /// </summary>
        public const int Seed = 890;
        /// <summary>riders a day who set out on each square km of open face; about two in five get somewhere and leave a line</summary>
        const double LinesPerKm2 = 200;
        /// <summary>m: a step, and the shortest line worth one and the longest</summary>
        const double Step = 1, Shortest = 48, Longest = 5000;
        const int StepsPerPoint = SkiLineTrace.StepsPerPoint;
        /// <summary>
        /// slopes (rise over run): a face to ride, too steep for one (Terrain.shader draws rock from there), still rising to a
        /// ridge, and where a run is out
        /// </summary>
        const double Face = 0.2, Cliff = 0.85, Rising = 0.04, Flat = 0.09;
        /// <summary>m: how far a rider comes out of a wood, or off a road along the ridge, before he is on open snow</summary>
        const double Edge = 12;
        /// <summary>m: how far up a face its top is looked for, how far down from there the face may be, and a run-out</summary>
        const double Climb = 900, Approach = 200, RunOut = 25;
        /// <summary>the share of groups that cross the top first, and how much a traverse drops (rise over run)</summary>
        const double Crossing = 0.6, CrossingDrop = 0.06;
        /// <summary>how much of his way is down the hill while he comes off a ridge onto the face, 1 is straight down</summary>
        const double OffRidge = 0.5;
        /// <summary>m from a traverse that a group takes it rather than make its own</summary>
        const double SharedTraverse = 30;
        /// <summary>the share of groups that go where the last one went</summary>
        const double Following = 0.5;
        /// <summary>the share of riders who stay on a road they come to, and how far over groomed snow the rest still go (m)</summary>
        const double StayOn = 0.2, Groomer = 150;
        /// <summary>m up a groomer after which its slope says what it is, and the least of a run down the face: less is a road</summary>
        const double Road = 20, RoadSlope = 0.25;
        /// <summary>m in from its side, where the slope is a groomer's own and not the bank's</summary>
        const double OnRoad = 6;
        /// <summary>m along a road over which the track of one who stays is lost in the others</summary>
        const double OntoGroomer = 24;
        /// <summary>m: riders in someone's track this long stay in it, and how far off they turn in to it</summary>
        const double Followed = 45, JoinFrom = 10, JoinWithin = 32;
        /// <summary>radians: how far off his way the track he joins may be, and may run</summary>
        const double JoinAside = 0.7, JoinAcross = 0.9;
        /// <summary>how often a rider tries for a run that gets somewhere</summary>
        const int Goes = 4;
        /// <summary>radians off the way he is going that a rider looks for room, the least first</summary>
        static readonly double[] Ways = { 0, 0.25, -0.25, 0.5, -0.5, 0.8, -0.8, 1.15, -1.15 };
        /// <summary>how far off it he goes for fresh snow</summary>
        static readonly double[] FreshWays = { 0, 0.15, -0.15, 0.3, -0.3, 0.5, -0.5 };
        /// <summary>m, a cell of the snow already ridden</summary>
        const double Fresh = 6;

        readonly SkiLineGround _ground;
        readonly SkiLineCrowd _crowd;
        readonly Random _random;
        /// <summary>
        /// the rider's line, from 1, first through each cell of <see cref="Fresh"/> m, his point there, and the cells across
        /// </summary>
        readonly int[] _through, _point;
        readonly int _across;
        readonly List<SkiLine> _lines = new List<SkiLine>();
        readonly List<Top> _tops = new List<Top>();

        /// <summary>a traverse, the last of its points anyone got down from, and those riders mean to drop in at</summary>
        sealed class Top
        {
            public SkiLine Line;
            public int Last;
            public readonly List<int> DropIns = new List<int>();
        }

        readonly struct DropIn
        {
            public readonly double X, Y, Heading, Rank;
            public readonly SkiLineMeets From;
            /// <summary>the traverse he drops in from and the point of it, null for one who comes straight onto the face</summary>
            public readonly Top Top;
            public readonly int At;

            public DropIn(double x, double y, double heading, double rank, SkiLineMeets from, Top top = null, int at = 0)
            {
                X = x; Y = y; Heading = heading; Rank = rank; From = from; Top = top; At = at;
            }
        }

        SkiLineRider(SkiLineGround ground, int seed)
        {
            _ground = ground;
            _crowd = new SkiLineCrowd(ground);
            _random = new Random(seed);
            _across = (int)(ground.Width * SkiLineGround.Res / Fresh) + 1;
            _through = new int[_across * ((int)(ground.Height * SkiLineGround.Res / Fresh) + 1)];
            _point = new int[_through.Length];
        }

        /// <summary>the day's lines, the first ridden first</summary>
        public static List<SkiLine> Day(SkiLineGround ground, int seed = Seed)
        {
            var rider = new SkiLineRider(ground, seed);
            var drops = rider.DropIns();
            drops.Sort((a, b) => a.Rank.CompareTo(b.Rank));
            foreach (var d in drops) rider.RideDown(d);
            foreach (var top in rider._tops)
            {
                if (top.Last == 0) continue; // nobody got down from it
                // it was made by the one who went furthest, and turns down with him
                top.Line.Points.RemoveRange(top.Last + 1, top.Line.Points.Count - top.Last - 1);
                rider._lines.Add(top.Line);
            }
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
            if (!(ClimbToTop(ref x, ref y, out double down) is SkiLineMeets from)) return;
            double first = _random.NextDouble();
            var top = NearTop(x, y);
            bool shared = top != null;
            if (top == null && _random.NextDouble() < Crossing && Cross(x, y, down, first, from) is SkiLine line)
                _tops.Add(top = new Top { Line = line });
            if (top == null)
            {
                drops.Add(new DropIn(x, y, down, first, from));
                return;
            }
            first = Math.Max(first, top.Line.Rank);
            var p = top.Line.Points;
            // a few close together, then a gap: how riders spread along a ridge
            double length = (p.Count - 1) * StepsPerPoint * Step;
            int riders = shared ? 1 + _random.Next(3) : int.MaxValue;
            // those who come later go beside someone's track, which leaves the gaps
            double start = shared && top.DropIns.Count > 0
                ? top.DropIns[_random.Next(top.DropIns.Count)] * StepsPerPoint * Step + Between(13, 28) : Between(5, 60);
            for (double at = start; at < length && riders-- > 0;
                at += shared || _random.NextDouble() < 0.45 ? Between(13, 28) : Between(45, 180))
            {
                int k = (int)(at / (StepsPerPoint * Step));
                if (!_ground.Open(p[k].X, p[k].Y)) continue;
                double wait = 0.02 + 0.5 * _random.NextDouble() * _random.NextDouble();
                if (top.DropIns.Exists(o => Math.Abs(o - k) < 3)) continue;
                top.DropIns.Add(k);
                double along = Math.Atan2(p[k + 1].Y - p[k].Y, p[k + 1].X - p[k].X);
                drops.Add(new DropIn(p[k].X, p[k].Y, along, Math.Min(0.999, first + (1 - first) * wait), SkiLineMeets.Line, top, k));
            }
        }

        /// <summary>the traverse that is there already for riders who come onto the face at (x, y): everybody takes it</summary>
        Top NearTop(double x, double y)
        {
            foreach (var top in _tops)
                foreach (var p in top.Line.Points)
                    if (Geom2D.Length(p.X - x, p.Y - y) < SharedTraverse) return top;
            return null;
        }

        /// <summary>
        /// up the fall line, round the trees and over the groomers in it, to where riders come onto the face: a ridge, a wood, or
        /// the edge of a groomer that runs along the top. A groomed run down the face is no start: from across the valley it is
        /// snow like the rest, and a track that began there would begin nowhere. Null for a face with nothing to come from.
        /// </summary>
        SkiLineMeets? ClimbToTop(ref double x, ref double y, out double down)
        {
            down = 0;
            (double X, double Y, double Down) edge = default;
            double groomed = 0, steep = 0;
            for (double climbed = 0; climbed < Climb; climbed += 4)
            {
                if (!(Slope(x, y, out double way) is double s)) return null;
                if (s > Flat) down = way; // over a bench he keeps on the way he came
                else if (climbed == 0) return null; // no way up from level snow
                steep += s * 4;
                if (Ridge(x, y, down)) return SkiLineMeets.Ridge;
                if (!Up(ref x, ref y, down)) return null;
                if (_ground.InWood(x, y)) return SkiLineMeets.Trees;
                if (_ground.Open(x, y)) groomed = 0;
                else if (groomed == 0)
                {
                    edge = (x, y, down);
                    groomed = 4;
                    steep = 0;
                }
                else if ((groomed += 4) >= Road && steep / (groomed - 4) < RoadSlope)
                {
                    (x, y, down) = edge;
                    return SkiLineMeets.Groomer;
                }
            }
            return null;
        }

        /// <summary>a cell on up the hill, or past what stands there; false with no way by</summary>
        bool Up(ref double x, ref double y, double down)
        {
            foreach (double off in Ways)
            {
                double nx = x - 4 * Math.Cos(down + off), ny = y - 4 * Math.Sin(down + off);
                if (!_ground.Rideable(nx, ny) && !_ground.InWood(nx, ny)) continue;
                x = nx; y = ny;
                return true;
            }
            return false;
        }

        /// <summary>the hill goes up no further from here, near or a little way on: a bench does</summary>
        bool Ridge(double x, double y, double down)
        {
            double c = Math.Cos(down), s = Math.Sin(down);
            for (int k = 1; k <= 3; k++)
                if (!_ground.Fall(x - 12 * k * c, y - 12 * k * s, out double e, out double n) || e * c + n * s > Rising) return false;
            return true;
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
        SkiLine Cross(double x, double y, double down, double rank, SkiLineMeets from)
        {
            double side = _random.NextDouble() < 0.5 ? 1 : -1, length = Between(120, 550);
            var trace = new SkiLineTrace(x, y);
            double heading = down + side * 1.4;
            for (double gone = 0; gone < length; gone += Step)
            {
                if (!(Slope(x, y, out double way) is double s) || s < Flat && gone > Shortest) break;
                if (s > Rising) down = way; // a ridge's level top has no way down of its own
                double across = down + side * Math.Acos(Math.Min(OffRidge, CrossingDrop / s));
                double free = across;
                FindRoom(x, y, false, ref free);
                if (Math.Abs(free - across) > 0.3) break; // down the hill is no way across it
                heading += Turn(heading, free) * Step / 18;
                x += Math.Cos(heading) * Step; y += Math.Sin(heading) * Step;
                // out of the wood or off the ridge's cat road he comes from, and on to no other
                if (!_ground.Open(x, y) && !(gone < Edge && (_ground.Rideable(x, y) || from == SkiLineMeets.Trees))) break;
                trace.Add(x, y);
            }
            if (trace.Last < Shortest) return null;
            var line = trace.Line(rank, true, from, SkiLineMeets.Line);
            return _crowd.Add(line) ? line : null;
        }

        void RideDown(DropIn d)
        {
            SkiLine line = null;
            for (int go = 0; go < Goes && line == null; go++) line = Run(d);
            if (line == null || !_crowd.Add(line)) return;
            _lines.Add(line);
            if (d.Top != null) d.Top.Last = Math.Max(d.Top.Last, d.At);
            for (int k = 0; k < line.Points.Count; k++)
            {
                Mark(line.Points[k].X, line.Points[k].Y, k);
                if (k > 0) Mark((line.Points[k - 1].X + line.Points[k].X) / 2, (line.Points[k - 1].Y + line.Points[k].Y) / 2, k);
            }
        }

        /// <summary>one go at a run from a drop-in to somewhere a run ends; null when it comes to nothing</summary>
        SkiLine Run(DropIn d)
        {
            var trace = new SkiLineTrace(d.X, d.Y);
            var to = Trace(d, trace);
            if (trace.Last < Shortest) return null;
            var line = trace.Line(d.Rank, false, d.From, to ?? SkiLineMeets.Line);
            int room = _crowd.RoomTo(line);
            if (to != null && room == line.Points.Count - 1) return line;
            // he can't stop here, or there are lines enough here already: he turned in to someone's track before it
            for (int at = room * StepsPerPoint; at >= Shortest; at -= StepsPerPoint)
            {
                line = Join(trace, at)?.Line(d.Rank, false, d.From, SkiLineMeets.Line);
                if (line != null && _crowd.RoomTo(line) == line.Points.Count - 1) return line;
            }
            return null;
        }

        /// <summary>rides on from a drop-in to where he stops, and says what he stops on; null where nobody would</summary>
        SkiLineMeets? Trace(DropIn d, SkiLineTrace trace)
        {
            double x = d.X, y = d.Y, way = d.Heading, going = way;
            // his own turns: how long a pair is and how far across the hill he takes it, a little different each time
            double pair = Between(22, 60), swing = Between(0.55, 1.05), phase = _random.NextDouble() < 0.5 ? 0 : Math.PI;
            double thisPair = pair, thisSwing = swing;
            double followed = 0, groomed = 0, fall = 0, level = 0;
            bool onFace = false, stays = false, open = false;
            for (double gone = 0; gone < Longest; gone += Step)
            {
                if (!(Slope(x, y, out double down) is double s) || s > Cliff) return null;
                onFace |= s > Face;
                if (!onFace && gone > Approach) return null;
                level = onFace && s < Flat ? level + Step : 0;
                if (level > RunOut) return SkiLineMeets.Flat;
                double free = down;
                if (stays) StayOnGroomer(x, y, way, ref free);
                else FindRoom(x, y, true, ref free);
                bool tight = Math.Abs(Turn(down, free)) > 0.3;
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
                going = Dodge(x, y, going, way + turn);
                x += Math.Cos(going) * Step; y += Math.Sin(going) * Step;
                bool leaving = d.From == SkiLineMeets.Trees && !open && gone < Edge;
                if (!_ground.Rideable(x, y) && !leaving)
                {
                    if (!_ground.InWood(x, y)) return null;
                    trace.Add(x, y);
                    trace.OnToAPoint();
                    // a wood too thin to be gone in is no end
                    var (ex, ey) = trace[trace.Last];
                    return _ground.InWood((float)ex, (float)ey) ? SkiLineMeets.Trees : (SkiLineMeets?)null;
                }
                trace.Add(x, y);
                if (_ground.Open(x, y))
                {
                    open = true;
                    groomed = 0;
                    stays = false;
                    followed = Math.Max(0, followed + (_through[Cell(x, y)] != 0 ? Step : -Step / 2));
                    if (followed > Followed) return null;
                    continue;
                }
                if (groomed == 0) fall = 0;
                groomed += Step;
                fall += s * Step;
                if (groomed == OnRoad) stays = open && s < RoadSlope && _random.NextDouble() < StayOn;
                // a road takes him away; down a groomed run he rides on, and his track with him
                if (groomed >= (stays ? OntoGroomer : Groomer) && fall / groomed < RoadSlope)
                    return open ? SkiLineMeets.Groomer : (SkiLineMeets?)null;
            }
            return null;
        }

        /// <summary>the way he takes this step: the one he means to, or hard round a tree that stands close in it</summary>
        double Dodge(double x, double y, double going, double wanted)
        {
            const double hard = 0.2; // radians a step: a 5 m radius
            foreach (double off in Ways)
            {
                double c = Math.Cos(wanted + off), s = Math.Sin(wanted + off);
                if (!_ground.Rideable(x + 3 * c, y + 3 * s) || !_ground.Rideable(x + 7 * c, y + 7 * s)) continue;
                return off == 0 ? wanted : going + Math.Clamp(Turn(going, wanted + off), -hard, hard);
            }
            return wanted;
        }

        /// <summary>the run up to a step, and from there into the nearest track that goes his way; null with none</summary>
        SkiLineTrace Join(SkiLineTrace trace, int step)
        {
            var (x, y) = trace[step];
            if (!_ground.Rideable(x, y)) return null;
            double way = trace.Heading(step), best = double.MaxValue, bx = 0, by = 0, bestWay = 0;
            for (double cy = y - JoinWithin; cy <= y + JoinWithin; cy += Fresh)
                for (double cx = x - JoinWithin; cx <= x + JoinWithin; cx += Fresh)
                {
                    if (!_ground.Rideable(cx, cy) || _through[Cell(cx, cy)] == 0) continue;
                    var p = _lines[_through[Cell(cx, cy)] - 1].Points;
                    int k = _point[Cell(cx, cy)];
                    // not where it comes in or is lost
                    if (k == 0 || k + 1 >= p.Count || p[k].Width < 1) continue;
                    double l = Geom2D.Length(p[k].X - x, p[k].Y - y);
                    double goes = Math.Atan2(p[k + 1].Y - p[k - 1].Y, p[k + 1].X - p[k - 1].X);
                    double aside = Math.Abs(Turn(way, Math.Atan2(p[k].Y - y, p[k].X - x))), across = Math.Abs(Turn(way, goes));
                    if (l < JoinFrom || l > JoinWithin || aside > JoinAside || across > JoinAcross) continue;
                    double worth = l + 20 * (aside + across);
                    if (worth >= best) continue;
                    best = worth; bx = p[k].X; by = p[k].Y; bestWay = goes;
                }
            return best < double.MaxValue ? trace.Into(step, bx, by, bestWay, _ground) : null;
        }

        /// <summary>the way along the groomer he is on, as near to his own as it goes</summary>
        void StayOnGroomer(double x, double y, double way, ref double free)
        {
            foreach (double off in Ways)
            {
                double c = Math.Cos(way + off), s = Math.Sin(way + off);
                bool on = true;
                for (int k = 6; k <= 18; k += 6)
                    on &= _ground.Rideable(x + k * c, y + k * s) && !_ground.Open(x + k * c, y + k * s);
                if (!on) continue;
                free = way + off;
                return;
            }
        }

        /// <summary>
        /// <paramref name="way"/> is turned to the nearest way there is room to go on: snow 10 and 20 m on, as wide as his
        /// turns, and fresh if he looks for that and there is any near his way. Where nothing is wide enough he goes straight on
        /// through what gap there is.
        /// </summary>
        void FindRoom(double x, double y, bool fresh, ref double way)
        {
            if (fresh)
                foreach (double off in FreshWays)
                    if (Clear(x, y, way + off, true)) { way += off; return; }
            foreach (double off in Ways)
                if (Clear(x, y, way + off, false)) { way += off; return; }
        }

        bool Clear(double x, double y, double way, bool fresh)
        {
            const double wide = 4;
            double c = Math.Cos(way), s = Math.Sin(way);
            for (int k = 1; k <= 2; k++)
            {
                double fx = x + 10 * k * c, fy = y + 10 * k * s;
                for (int side = -1; side <= 1; side++)
                {
                    double px = fx - side * wide * s, py = fy + side * wide * c;
                    if (!_ground.Rideable(px, py) || fresh && _through[Cell(px, py)] != 0) return false;
                }
            }
            return true;
        }

        static double Turn(double from, double to) => Math.IEEERemainder(to - from, 2 * Math.PI);

        /// <summary>the last line's point k is at (x, y), or the next one after it</summary>
        void Mark(double x, double y, int k)
        {
            int at = Cell(x, y);
            if (_through[at] != 0) return;
            _through[at] = _lines.Count;
            _point[at] = k;
        }

        int Cell(double x, double y) =>
            (int)((y - _ground.MinY) / Fresh) * _across + (int)((x - _ground.MinX) / Fresh);
    }
}
