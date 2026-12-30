using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// One try at a route over some jumps: its guide, what is open round it, and the ways <see cref="WayFinder"/> finds there: the line
    /// over the jumps, and one round each from where he decides.
    /// </summary>
    sealed class ParkDraft
    {
        /// <summary>he decides this far above a run-in (m), or as soon as he is off the landing before it</summary>
        public const double Decide = 25;
        /// <summary>that much sooner at most, for a jump so wide that the way round needs it (m)</summary>
        const double Sooner = 20;
        /// <summary>room above where they wait for a rider to come in, and to spare over the drop-in (m)</summary>
        const double Above = 45, Spare = 5, MostDrop = 110;
        /// <summary>the way out past the last landing: the longest of these with room (m)</summary>
        static readonly double[] WaysOut = { 200, 150, 90, 60, 40, 25, 12 };
        /// <summary>back from a way round, he is on the line this far above the next run-in at least (m)</summary>
        const double LineUp = 6;
        /// <summary>
        /// riders' turns between jumps: the widest, how fast they may widen away from a jump (m a metre), and what they keep free beside
        /// them (m)
        /// </summary>
        public const double MostSway = 3;
        const double SwayGrows = 0.08, SwaySpare = 0.6;
        const int Side = WayFinder.Side;
        const double Step = WayFinder.Step;

        readonly ParkGround _ground;
        readonly ParkSite _site;
        readonly List<JumpShape> _jumps;
        /// <summary>m along the guide: each jump's run-in, where he decides, where everybody is down, and its end</summary>
        readonly double[] _starts, _decide, _down, _end;
        CrowdLine _guide;
        WayFinder _find;
        /// <summary>the last step of the route, and where they wait above a pipe (m along; NaN: no pipe)</summary>
        int _last;
        double _pipeTop = double.NaN;

        /// <summary>the jump that could not be planned, and why</summary>
        public int Stuck { get; private set; } = -1;
        public string Why { get; private set; } = "";
        /// <summary>it is the way from that jump to the next that is closed</summary>
        public bool NoWayOn { get; private set; }

        public ParkDraft(ParkGround ground, ParkSite site, List<JumpShape> jumps)
        {
            _ground = ground; _site = site; _jumps = jumps;
            _starts = new double[jumps.Count]; _decide = new double[jumps.Count];
            _down = new double[jumps.Count]; _end = new double[jumps.Count];
        }

        /// <summary>the route, or null: then <see cref="Stuck"/> says where it ends</summary>
        public ParkRoute Make(string name, List<string> problems)
        {
            var first = _jumps[0];
            double mark = double.IsNaN(first.DropMark) ? 0 : first.DropMark;
            double drop = Math.Min(MostDrop, Math.Max(JumpLine.DropIn(first.Size), mark) + Spare);
            Lay(drop + Above);
            Look();
            foreach (double way in WaysOut)
            {
                _last = Math.Min(_find.Count - 1, (int)((_end[_end.Length - 1] + way) / Step));
                var main = Main(out int top);
                var stops = main == null ? null : Rounds(main, top);
                if (stops != null) return Route(name, main, top, stops, drop, problems);
                if (Stuck < _jumps.Count - 1) break; // a shorter way out changes nothing up there
            }
            return null;
        }

        ParkRoute Route(string name, int[] main, int top, List<ParkStop> stops, double drop, List<string> problems)
        {
            var route = new ParkRoute
            {
                Name = name, Guide = _guide, Top = top * Step, End = _last * Step,
                Line = main.Select(o => o * WayFinder.Across).ToArray(), Sway = Sways(main),
            };
            route.Stops.AddRange(stops);
            foreach (var stop in stops)
            {
                ParkSpeeds.Band(stop, _ground.Ground);
                if (stop.After != null) ParkSpeeds.Band(stop.After, _ground.Ground);
            }
            double start = _starts[0] - FromStanding(stops[0], drop);
            route.Start = Math.Max(route.Top, double.IsNaN(_pipeTop) ? start : Math.Min(start, _pipeTop));
            new ParkSpeeds(route, _ground.Ground).Work(problems);
            return route;
        }

        /// <summary>
        /// The guide: up from the first run-in (through the pipe there, when the jump was built for a rider out of it), down each jump,
        /// and between them a smooth curve; a long way between is bent along the park's own line
        /// </summary>
        void Lay(double above)
        {
            var points = new List<double[]>();
            double length = 0;
            void To(double x, double y)
            {
                if (points.Count > 0)
                {
                    double step = Geom2D.Length(x - points[points.Count - 1][0], y - points[points.Count - 1][1]);
                    if (step < 1e-6) return;
                    length += step;
                }
                points.Add(new[] { x, y });
            }
            for (int i = 0; i < _jumps.Count; i++)
            {
                var jump = _jumps[i];
                double lead = above;
                if (i > 0)
                {
                    ParkRoutes.Ahead(_jumps[i - 1], jump, out double gap, out _);
                    lead = Math.Min(Decide, Math.Max(0, gap) / 2);
                    Join(_jumps[i - 1], _jumps[i - 1].EndS + Math.Min(2, Math.Max(0, gap) / 4), jump, -lead, To);
                }
                else if (_ground.PipeAbove(jump, above) is PipeSnow snow)
                {
                    const double clear = 4; // the slots stand this far above its snow
                    var pipe = snow.Pipe;
                    double end = pipe.Length * pipe.CosPitch + snow.Run;
                    double x = 0, y = 0;
                    for (double s = -snow.Run - clear - Above; s <= end; s++)
                    {
                        pipe.FromPlan(s, 0, out double dx, out double dy);
                        To(x = pipe.X + dx, y = pipe.Y + dy);
                        if (s <= -snow.Run - clear) _pipeTop = length;
                    }
                    jump.Local(x, y, out double at, out _);
                    lead = Math.Min(Decide, Math.Max(0, -at) / 2);
                    jump.PointAt(-lead, out double jx, out double jy);
                    Curve(new List<double[]> { Knot(x, y, pipe.Heading), Knot(jx, jy, jump.Heading) }, To);
                }
                for (double s = -lead; s < 0; s++) Axis(jump, s, To);
                Axis(jump, 0, To);
                _starts[i] = length;
                _end[i] = length + jump.EndS;
                _down[i] = length + ParkSpeeds.Furthest(jump) + Step / 2;
                for (double s = 1; s < jump.EndS; s++) Axis(jump, s, To);
                Axis(jump, jump.EndS, To);
                _decide[i] = _starts[i] - Decide;
                if (i > 0) _decide[i] = Math.Max(_decide[i], _starts[i - 1] + _jumps[i - 1].RunOutS);
                _decide[i] = Math.Min(_decide[i], _starts[i]);
            }
            WayOut(To);
            _guide = new CrowdLine(-1, Grade.Blue, points.ToArray());
        }

        static double[] Knot(double x, double y, double heading) => new[] { x, y, Math.Sin(heading), Math.Cos(heading) };

        static void Axis(JumpShape jump, double s, Action<double, double> to)
        {
            jump.PointAt(s, out double x, out double y);
            to(x, y);
        }

        /// <summary>past the last landing: down the park's line at the side he is on, or straight on where the pack has none</summary>
        void WayOut(Action<double, double> to)
        {
            const double every = 30;
            var last = _jumps[_jumps.Count - 1];
            last.PointAt(last.EndS, out double x, out double y);
            var knots = new List<double[]> { Knot(x, y, last.Heading) };
            var line = ParkLine(x, y, out double s, out double off);
            for (double on = every; on <= WaysOut[0]; on += every)
                if (line != null && s + on < line.Length) knots.Add(Beside(line, s + on, off));
            var from = knots[knots.Count - 1];
            double rest = WaysOut[0] - every * (knots.Count - 1);
            if (rest > 0) knots.Add(new[] { from[0] + from[2] * rest, from[1] + from[3] * rest, from[2], from[3] });
            Curve(knots, to);
        }

        /// <summary>from `s` m down `a` to `t` m down `b` (negative: above its run-in)</summary>
        void Join(JumpShape a, double s, JumpShape b, double t, Action<double, double> to)
        {
            const double every = 40;
            a.PointAt(s, out double ax, out double ay);
            b.PointAt(t, out double bx, out double by);
            var knots = new List<double[]> { new[] { ax, ay, Math.Sin(a.Heading), Math.Cos(a.Heading) } };
            double gap = Geom2D.Length(bx - ax, by - ay);
            double from = 0, off = 0;
            var line = gap > 2 * every ? ParkLine(ax, ay, out from, out off) : null;
            if (line != null)
            {
                ParkLine(bx, by, out double until, out double offTo);
                int n = (int)((until - from) / every);
                for (int i = 1; i < n; i++)
                {
                    double u = (double)i / n;
                    knots.Add(Beside(line, from + (until - from) * u, off + (offTo - off) * Geom2D.SmoothStep(u, 0, 1)));
                }
            }
            knots.Add(new[] { bx, by, Math.Sin(b.Heading), Math.Cos(b.Heading) });
            Curve(knots, to);
        }

        /// <summary>
        /// the park's line, how far down it (x, y) is and how far to its right; null when the pack has none or it is far off
        /// </summary>
        CrowdLine ParkLine(double x, double y, out double s, out double off)
        {
            s = off = 0;
            if (_site.Line == null || _site.Line.Length < 2) return null;
            var line = new CrowdLine(-1, Grade.Blue, _site.Line);
            s = line.Nearest(x, y, out double dist);
            line.At(s, out double lx, out double ly, out double tx, out double ty);
            off = (x - lx) * ty - (y - ly) * tx;
            return dist < Side * WayFinder.Across * 2 ? line : null;
        }

        /// <summary>a point `off` m right of the line and the way it runs</summary>
        static double[] Beside(CrowdLine line, double s, double off)
        {
            line.Bend(s, out double x, out double y, out double tx, out double ty);
            return new[] { x + ty * off, y - tx * off, tx, ty };
        }

        /// <summary>a smooth curve through knots of a point and a direction (a cubic Hermite), about a metre a step</summary>
        public static void Curve(List<double[]> knots, Action<double, double> to)
        {
            for (int k = 1; k < knots.Count; k++)
            {
                double[] a = knots[k - 1], b = knots[k];
                double l = Geom2D.Length(b[0] - a[0], b[1] - a[1]);
                int n = Math.Max(1, (int)Math.Round(l));
                for (int i = 1; i <= n; i++)
                {
                    double u = (double)i / n, u2 = u * u, u3 = u2 * u;
                    double h1 = u3 - 2 * u2 + u, h2 = 3 * u2 - 2 * u3, h3 = u3 - u2;
                    to(a[0] + (b[0] - a[0]) * h2 + l * (a[2] * h1 + b[2] * h3),
                        a[1] + (b[1] - a[1]) * h2 + l * (a[3] * h1 + b[3] * h3));
                }
            }
        }

        void Look()
        {
            const int patch = 5; // whether the ground is in is asked for this many places at once: it is the dear question
            double at = double.NaN;
            double[] from = null;
            bool known = false;
            bool Open(double i, int o)
            {
                double s = i * Step;
                if (s != at) (at, from) = (s, Beside(_guide, s, 0));
                double off = o * WayFinder.Across, x = from[0] + from[3] * off, y = from[1] - from[2] * off;
                if (o == -Side || o % patch == 0) known = _ground.Known(x, y);
                return known && Room(s, o, x, y);
            }
            // another line's run-in or landing is crossed only where there is nothing better
            const double others = 0.5;
            double Price(int i, int o)
            {
                var p = Beside(_guide, i * Step, o * WayFinder.Across);
                return _ground.InTheWay(p[0], p[1], _jumps) ? others : 0;
            }
            for (int j = 0; j < _jumps.Count; j++)
                // where a sign, a rope or the entrance stands across a run-in, he decides below it: as late as that leaves him
                for (double i = Math.Ceiling(_decide[j] / Step); i * Step < _starts[j] - 1; i += 0.5)
                    if (!Open(i, 0)) _decide[j] = Math.Min(_starts[j], Math.Ceiling(i + 0.5) * Step);
            _find = new WayFinder((int)(_guide.Length / Step) + 1, Open, Price);
        }

        /// <summary>
        /// whether he can be at (x, y): clear of everything, or on a jump of his own, down its middle until he has landed and anywhere
        /// across
        /// its landing after that; on the way in, a pipe's flat too
        /// </summary>
        bool Room(double s, int o, double x, double y)
        {
            if (_ground.Open(x, y)) return true;
            for (int j = 0; j < _jumps.Count; j++)
            {
                if (s < _starts[j] - 1 || s > _end[j] + 1) continue;
                if (s <= _down[j]) return o == 0;
                _jumps[j].Local(x, y, out _, out double t);
                return Math.Abs(t) < _jumps[j].Spec.LandingWidth / 2 - 1 && _ground.Open(x, y, _jumps[j]);
            }
            return s < _decide[0] && _ground.InPipe(x, y) && _ground.Stands(x, y) && !_ground.Roped(x, y);
        }

        /// <summary>
        /// how far above the first run-in a rider sets off to glide to the fastest that lands him; `most` at most
        /// </summary>
        double FromStanding(ParkStop first, double most)
        {
            if (!first.Rideable) return most;
            double back = first.Starts[0] - first.At;
            while (back < most + Above / 3 && !(first.Jumps[0].SpeedAbove(first.MostLip, back, _ground.Ground) < 1)) back++;
            return back;
        }

        /// <summary>the step he decides jump `j` at, and the last step before it that is off the jump above</summary>
        int DecideStep(int j) => (int)Math.Ceiling(_decide[j] / Step);
        int EndStep(int j) => (int)Math.Ceiling(_end[j] / Step);

        /// <summary>which jump's run-in, snow or landing step `i` is on; -1: none</summary>
        int On(int i)
        {
            for (int j = 0; j < _jumps.Count; j++) if (i >= DecideStep(j) && i <= EndStep(j)) return j;
            return -1;
        }

        /// <summary>from where he decides until he is down he keeps to the middle of the line</summary>
        bool OffMiddle(int i, int o)
        {
            if (o == 0) return false;
            int j = On(i);
            return j >= 0 && i * Step <= _down[j];
        }

        /// <summary>going round, he is not on a jump's middle</summary>
        bool OnJump(int i, int o)
        {
            for (int j = 0; j < _jumps.Count && o == 0; j++) if (i * Step >= _starts[j] - 1 && i * Step <= _down[j]) return true;
            return false;
        }

        /// <summary>the line itself: over every jump and past everything else; from the highest step it reaches</summary>
        int[] Main(out int top)
        {
            _find.Solve(_ => false, true, 0, _last, null, OffMiddle);
            top = 0;
            int last = DecideStep(0);
            while (top <= last && double.IsPositiveInfinity(_find.Cost(top, 0))) top++;
            if (top > last)
            {
                // the lowest jumps have a way on down; the one above them is where it stops
                Stuck = _jumps.Count - 1;
                for (int j = _jumps.Count - 1; j > 0 && !double.IsPositiveInfinity(_find.Cost(DecideStep(j), 0)); j--) Stuck = j - 1;
                NoWayOn = Stuck < _jumps.Count - 1;
                Why = "no clear way on from it";
                return null;
            }
            var way = _find.Way(top, 0);
            var main = new int[_last + 1];
            for (int i = 0; i < way.Count; i++) main[top + i] = way[i];
            return main;
        }

        /// <summary>
        /// Where he decides, and the way round from there. A jump with none from its own place is decided sooner, or with the one above it.
        /// </summary>
        List<ParkStop> Rounds(int[] main, int top)
        {
            var with = new bool[_jumps.Count]; // decided with the jump above it
            while (true)
            {
                _find.Solve(i => Back(i, with), true, top, _last, main, OnJump);
                int none = _jumps.Count - 1;
                while (none >= 0 && (with[none] || !double.IsPositiveInfinity(_find.Cost(DecideStep(none), 0)))) none--;
                if (none < 0) break;
                double soonest = Math.Max(_starts[none] - Decide - Sooner,
                    none > 0 ? _starts[none - 1] + _jumps[none - 1].RunOutS : top * Step);
                int at = DecideStep(none) - 1;
                while (at * Step >= soonest && double.IsPositiveInfinity(_find.Cost(at, 0))) at--;
                if (at * Step >= soonest) _decide[none] = at * Step;
                else if (none > 0 && _starts[none] - _end[none - 1] <= 2 * Decide) with[none] = true;
                else
                {
                    Stuck = none;
                    NoWayOn = false;
                    Why = "no way round it";
                    return null;
                }
            }
            var stops = new List<ParkStop>();
            for (int j = 0; j < _jumps.Count; j++)
            {
                if (!with[j]) stops.Add(Stop(DecideStep(j), _find.Way(DecideStep(j), 0), main, j, stops.Count));
                var stop = stops[stops.Count - 1];
                stop.Jumps.Add(_jumps[j]);
                stop.Starts.Add(_starts[j]);
                stop.Tops.Add(ParkSpeeds.Top(_jumps[j]));
                stop.End = _end[j];
            }
            var near = new WayFinder(_find);
            for (int k = 0; k + 1 < stops.Count; k++) BackSooner(stops, k, main, near);
            return stops;
        }

        /// <summary>a stop decided at step `from`, `way` round it; `before`: his place a step above, when he is not on the line</summary>
        ParkStop Stop(int from, List<int> way, int[] main, int first, int index, int? before = null)
        {
            int back = from + way.Count - 1;
            // a step more at each end, so the curve goes over from the one way to the other without a jog
            way.Insert(0, before ?? main[Math.Max(0, from - 1)]);
            if (back < _last) way.Add(main[back + 1]);
            return new ParkStop
            {
                First = first, Index = index, At = from * Step, RoundFrom = from - 1,
                Round = way.Select(o => o * WayFinder.Across).ToArray(), RoundEnd = back * Step,
            };
        }

        /// <summary>
        /// The cheapest way round often passes jumps he could ride. This one is back above the first later jump it can be: in time to
        /// decide as everybody does, or just above its run-in, and then he decides on his way there
        /// </summary>
        void BackSooner(List<ParkStop> stops, int k, int[] main, WayFinder near)
        {
            var stop = stops[k];
            int from = (int)Math.Round(stop.At / Step);
            for (int m = k + 1; m < stops.Count && stop.RoundEnd > stops[m].At; m++)
            {
                var next = stops[m];
                int off = (int)Math.Ceiling(stops[m - 1].End / Step);
                foreach (double until in new[] { next.At, next.Starts[0] - LineUp })
                {
                    int last = (int)(until / Step);
                    if (last <= off) continue;
                    near.Solve(i => i > off, false, from, last, main, OnJump);
                    var way = near.Way(from, 0);
                    if (way == null) continue;
                    ParkStop after = null;
                    if ((from + way.Count - 1) * Step > next.At && (after = After(next, from, way, main)) == null) continue;
                    var sooner = Stop(from, way, main, stop.First, k);
                    (stop.Round, stop.RoundFrom, stop.RoundEnd, stop.After) = (sooner.Round, sooner.RoundFrom, sooner.RoundEnd, after);
                    return;
                }
            }
        }

        /// <summary>`next` met on a way back to the line: decided at the last step from which it can be passed too; null: none</summary>
        ParkStop After(ParkStop next, int from, List<int> way, int[] main)
        {
            const double glide = 10; // above the run-in, to line up on it
            for (int i = way.Count - 1; i > 0; i--)
            {
                int slope = way[i] - way[i - 1];
                if ((from + i) * Step > next.Starts[0] - glide || double.IsPositiveInfinity(_find.Cost(from + i, way[i], slope))) continue;
                var after = Stop(from + i, _find.Way(from + i, way[i], slope), main, next.First, next.Index, way[i - 1]);
                after.End = next.End;
                after.Jumps.AddRange(next.Jumps);
                after.Starts.AddRange(next.Starts);
                after.Tops.AddRange(next.Tops);
                return after;
            }
            return null;
        }

        /// <summary>
        /// whether a way round can be back on the line at step `i`: off every jump, with the next decision still to come
        /// </summary>
        bool Back(int i, bool[] with)
        {
            if (On(i) >= 0) return false;
            for (int j = 1; j < _jumps.Count; j++) if (with[j] && i > EndStep(j - 1) && i < DecideStep(j)) return false;
            return true;
        }

        /// <summary>
        /// how wide his turns can be at each step: none where he has a jump to line up or land, wider the further he is from one
        /// </summary>
        double[] Sways(int[] main)
        {
            var sway = new double[_last + 1];
            for (int i = 0; i <= _last; i++)
            {
                double far = double.PositiveInfinity;
                for (int j = 0; j < _jumps.Count; j++)
                    far = Math.Min(far, Math.Max(_decide[j] - i * Step, i * Step - _end[j])); // less than 0: on it
                int room = 0;
                while (room < Side && Free(i, main[i] - room - 1) && Free(i, main[i] + room + 1)) room++;
                sway[i] = Math.Max(0, Math.Min(Math.Min(MostSway, SwayGrows * (far - 2 * Step)), room * WayFinder.Across - SwaySpare));
            }
            return sway;
        }

        bool Free(int i, int o) => Math.Abs(o) <= Side && _find.IsOpen(i, o);
    }
}
