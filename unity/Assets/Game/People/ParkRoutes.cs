using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The ways down the parks for other riders, planned once from what was built: each line of jumps from its drop-in, on into the
    /// next line below it, clear of everything else, with a way round every jump that leaves before its run-in. A jump nobody could
    /// get round is on no route. Engine-free.
    /// </summary>
    public sealed class ParkRoutes
    {
        /// <summary>he decides this far above a run-in (m), or as soon as he is off the landing before it</summary>
        public const double Decide = 25;
        /// <summary>
        /// two jumps of a line are one run of jumps when the second starts within Aside of the first's line, this far on at most
        /// (m)
        /// </summary>
        const double Aside = 10, Apart = 250;
        /// <summary>
        /// a line of jumps goes on into another of its park that starts this far below its end (m), and this far to a side a
        /// metre
        /// </summary>
        const double OnMin = 15, OnMax = 700, OnSide = 0.5;
        /// <summary>a line this close below another is ridden from the one above only (m)</summary>
        const double Shared = 120;
        /// <summary>room above where they wait for a rider to come in, and to spare over the drop-in (m)</summary>
        const double Above = 45, Spare = 5, MostDrop = 110;
        /// <summary>the way out past the last landing: the longest of these with room (m)</summary>
        static readonly double[] WaysOut = { 90, 60, 40, 25, 12 };
        /// <summary>a jump is landed this far inside its straight landing (m), and at most this far down it (share)</summary>
        public const double LandSpare = 0.7, LandShare = 0.75;
        /// <summary>riders' turns between jumps: the widest, and what they keep free beside them (m)</summary>
        const double MostSway = 0.6, SwaySpare = 0.6;

        readonly ParkGround _ground;
        readonly List<ParkRoute> _all = new List<ParkRoute>();
        readonly List<string> _problems = new List<string>();

        public IReadOnlyList<ParkRoute> All => _all;
        /// <summary>the jumps on no route and why, for the log</summary>
        public IReadOnlyList<string> Problems => _problems;

        public ParkRoutes(ParkGround ground)
        {
            _ground = ground;
            foreach (var site in ground.Sites) Plan(site);
        }

        /// <summary>a run of jumps one below another on one line</summary>
        sealed class Thread
        {
            public string Name;
            public readonly List<JumpShape> Jumps = new List<JumpShape>();
            public Thread Next;
            public bool Fed;
            public JumpShape Last => Jumps[Jumps.Count - 1];
        }

        void Plan(ParkSite site)
        {
            var threads = new List<Thread>();
            foreach (var row in site.Lines)
            {
                var own = new List<Thread>();
                foreach (var jump in row.Jumps)
                {
                    var on = own.Find(t => Ahead(t.Last, jump, out double gap, out double side) && gap < Apart && Math.Abs(side) < Aside);
                    if (on == null) own.Add(on = new Thread { Name = $"{site.Name} / {row.Name}" });
                    on.Jumps.Add(jump);
                }
                threads.AddRange(own);
            }
            foreach (var t in threads)
            {
                double least = OnMax;
                foreach (var o in threads)
                    if (o != t && Ahead(t.Last, o.Jumps[0], out double gap, out double side) && gap > OnMin && gap < least
                        && Math.Abs(side) < Aside + OnSide * gap)
                    {
                        least = gap;
                        t.Next = o;
                    }
                if (t.Next != null && least < Shared) t.Next.Fed = true;
            }
            var tried = new HashSet<JumpShape>();
            foreach (var t in threads.Where(t => !t.Fed)) Add(site, t, 0, tried);
            // what was to be ridden from above, where there is no way down to it from there, starts a route of its own
            foreach (var t in threads)
                for (int i; (i = t.Jumps.FindIndex(j => !tried.Contains(j))) >= 0;) Add(site, t, i, tried);
        }

        /// <summary>whether `next` starts past the end of `jump`: how far on, and how far to the right of its line</summary>
        static bool Ahead(JumpShape jump, JumpShape next, out double gap, out double side)
        {
            jump.Local(next.X, next.Y, out double s, out side);
            gap = s - jump.EndS;
            return gap > -1;
        }

        /// <summary>
        /// The route down a line from its jump `from` and on: a jump with no way round is left out and the rest are planned
        /// without it, and with no way on
        /// to the next jump the route is over there
        /// </summary>
        void Add(ParkSite site, Thread first, int from, HashSet<JumpShape> tried)
        {
            string name = first.Name;
            if (from > 0) name += string.Format(CultureInfo.InvariantCulture, " from jump {0}", from + 1);
            var jumps = first.Jumps.GetRange(from, first.Jumps.Count - from);
            for (var on = first.Next; on != null; on = on.Next) jumps.AddRange(on.Jumps);
            var left = new List<JumpShape>(jumps);
            while (left.Count > 0)
            {
                int stuck = -1;
                bool cut = false;
                string why = "";
                foreach (double way in WaysOut)
                {
                    var plan = new Draft(_ground, site, left, way);
                    if (plan.Make(name) is ParkRoute route)
                    {
                        _all.Add(route);
                        tried.UnionWith(left);
                        return;
                    }
                    if (plan.Stuck > stuck) (stuck, why, cut) = (plan.Stuck, plan.Why, plan.NoWayOn);
                }
                if (cut) { left.RemoveRange(stuck + 1, left.Count - stuck - 1); continue; }
                tried.Add(left[stuck]);
                _problems.Add(string.Format(CultureInfo.InvariantCulture, "{0}: jump {1} of {2} is left out, {3}",
                    name, jumps.IndexOf(left[stuck]) + 1, jumps.Count, why));
                left.RemoveAt(stuck);
            }
            _problems.Add(name + ": no route");
        }

        /// <summary>One try at a route: the guide, what is open round it, and the ways the search finds.</summary>
        sealed class Draft
        {
            const int Side = WayFinder.Side, Wide = 2 * Side + 1;
            readonly ParkGround _ground;
            readonly ParkSite _site;
            readonly List<JumpShape> _jumps;
            readonly double _wayOut;
            readonly double[] _starts, _decide, _end;
            CrowdLine _guide;
            int _count;
            bool[] _open;

            /// <summary>the jump that could not be planned, and why</summary>
            public int Stuck { get; private set; } = -1;
            public string Why { get; private set; } = "";
            /// <summary>it is the way from that jump to the next that is closed</summary>
            public bool NoWayOn { get; private set; }

            public Draft(ParkGround ground, ParkSite site, List<JumpShape> jumps, double wayOut)
            {
                _ground = ground; _site = site; _jumps = jumps; _wayOut = wayOut;
                _starts = new double[jumps.Count]; _decide = new double[jumps.Count]; _end = new double[jumps.Count];
            }

            public ParkRoute Make(string name)
            {
                var first = _jumps[0];
                double mark = double.IsNaN(first.DropMark) ? 0 : first.DropMark;
                double drop = Math.Min(MostDrop, Math.Max(JumpLine.DropIn(first.Size), mark) + Spare);
                Lay(drop + Above);
                Look();
                Shorten();
                var main = Main(out int top);
                if (main == null) return null;
                var stops = Rounds(main);
                if (stops == null) return null;
                var route = new ParkRoute
                {
                    Name = name, Guide = _guide, Top = top * WayFinder.Step, End = (_count - 1) * WayFinder.Step,
                    Line = main.Select(o => o * WayFinder.Across).ToArray(),
                };
                route.Stops.AddRange(stops);
                route.Sway = Sways(main);
                foreach (var stop in stops) Speeds(stop);
                route.Start = Math.Max(route.Top, _starts[0] - FromStanding(stops[0], drop));
                return route;
            }

            /// <summary>
            /// The guide: up from the first run-in, down each jump, and between them a smooth curve; a long way between is bent along
            /// the park's own line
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
                        Ahead(_jumps[i - 1], jump, out double gap, out _);
                        lead = Math.Min(Decide, Math.Max(0, gap) / 2);
                        double tail = Math.Min(2, Math.Max(0, gap) / 4);
                        Join(_jumps[i - 1], _jumps[i - 1].EndS + tail, jump, -lead, To);
                    }
                    for (double s = -lead; s < 0; s++) Axis(jump, s, To);
                    Axis(jump, 0, To);
                    _starts[i] = length;
                    _end[i] = length + jump.EndS;
                    for (double s = 1; s < jump.EndS; s++) Axis(jump, s, To);
                    Axis(jump, jump.EndS, To);
                    _decide[i] = _starts[i] - Decide;
                    if (i > 0) _decide[i] = Math.Max(_decide[i], _starts[i - 1] + _jumps[i - 1].RunOutS);
                    _decide[i] = Math.Min(_decide[i], _starts[i]);
                }
                WayOut(To);
                _guide = new CrowdLine(-1, Grade.Blue, points.ToArray());
                _count = (int)(_guide.Length / WayFinder.Step) + 1;
            }

            static void Axis(JumpShape jump, double s, Action<double, double> to)
            {
                jump.PointAt(s, out double x, out double y);
                to(x, y);
            }

            /// <summary>past the last landing: down the park's line at the side he is on, or straight on where the pack has none</summary>
            void WayOut(Action<double, double> to)
            {
                var last = _jumps[_jumps.Count - 1];
                last.PointAt(last.EndS, out double x, out double y);
                var knots = new List<double[]> { new[] { x, y, Math.Sin(last.Heading), Math.Cos(last.Heading) } };
                var line = ParkLine(x, y, out double s, out double off);
                for (double on = 30; on < _wayOut; on += 30)
                    if (line != null && s + on < line.Length) knots.Add(Beside(line, s + on, off));
                if (line == null || s + _wayOut >= line.Length)
                {
                    var from = knots[knots.Count - 1];
                    double rest = _wayOut - 30 * (knots.Count - 1);
                    knots.Add(new[] { from[0] + from[2] * rest, from[1] + from[3] * rest, from[2], from[3] });
                }
                else knots.Add(Beside(line, s + _wayOut, off));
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

            /// <summary>a point `off` m right of the line and the way it runs, its corners read over 10 m</summary>
            static double[] Beside(CrowdLine line, double s, double off)
            {
                line.At(s, out double x, out double y, out double tx, out double ty);
                line.At(s - Crowd.BendM, out double bx, out double by, out _, out _);
                line.At(s + Crowd.BendM, out double ax, out double ay, out _, out _);
                double l = Geom2D.Length(ax - bx, ay - by);
                if (l > 1e-6) { tx = (ax - bx) / l; ty = (ay - by) / l; }
                return new[] { x + ty * off, y - tx * off, tx, ty };
            }

            /// <summary>a smooth curve through knots of a point and a direction (a cubic Hermite), about a metre a step</summary>
            static void Curve(List<double[]> knots, Action<double, double> to)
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
                _open = new bool[_count * Wide];
                for (int i = 0; i < _count; i++)
                    for (int o = -Side; o <= Side; o++)
                    {
                        Point(i, o, out double x, out double y);
                        _open[i * Wide + o + Side] = _ground.Open(x, y) && !(i == _count - 1 && _ground.InTheWay(x, y));
                    }
            }

            bool Open(int i, int o) => _open[i * Wide + o + Side];

            void Point(int i, int o, out double x, out double y)
            {
                var at = Beside(_guide, i * WayFinder.Step, o * WayFinder.Across);
                x = at[0];
                y = at[1];
            }

            /// <summary>
            /// where a sign, a rope or the entrance stands across a run-in, he decides below it: as late as that leaves him
            /// </summary>
            void Shorten()
            {
                for (int j = 0; j < _jumps.Count; j++)
                    for (int i = DecideStep(j); i * WayFinder.Step < _starts[j] - 1; i++)
                        if (!Open(i, 0)) _decide[j] = (i + 1) * WayFinder.Step;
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

            /// <summary>another line's run-in or landing is crossed only where there is nothing better</summary>
            double Price(int i, int o)
            {
                const double others = 0.5;
                Point(i, o, out double x, out double y);
                return _ground.InTheWay(x, y, _jumps) ? others : 0;
            }

            /// <summary>the step he decides jump `j` at, and the last step before it that is off the jump above</summary>
            int DecideStep(int j) => (int)Math.Ceiling(_decide[j] / WayFinder.Step);
            int EndStep(int j) => (int)Math.Ceiling(_end[j] / WayFinder.Step);

            /// <summary>which jump's run-in, snow or landing step `i` is on; -1: none</summary>
            int On(int i)
            {
                for (int j = 0; j < _jumps.Count; j++) if (i >= DecideStep(j) && i <= EndStep(j)) return j;
                return -1;
            }

            /// <summary>
            /// the line itself: over every jump straight down its middle and past everything else; from the highest step it
            /// reaches
            /// </summary>
            int[] Main(out int top)
            {
                var on = Enumerable.Range(0, _count).Select(On).ToArray();
                // over its own jumps the middle is open; the ends of the run-ins keep clear of other things as everywhere else
                bool Mine(int i, int o) => on[i] < 0 ? Open(i, o) : o == 0 && (Open(i, o) || i * WayFinder.Step >= _starts[on[i]] - 1);
                var find = new WayFinder(_count, Mine, Price);
                find.Solve(_ => false, true);
                top = 0;
                int last = DecideStep(0);
                while (top <= last && double.IsPositiveInfinity(find.Cost(top, 0))) top++;
                if (top > last)
                {
                    // the lowest jumps have a way on down; the one above them is where it stops
                    Stuck = _jumps.Count - 1;
                    for (int j = _jumps.Count - 1; j > 0 && !double.IsPositiveInfinity(find.Cost(DecideStep(j), 0)); j--) Stuck = j - 1;
                    NoWayOn = Stuck < _jumps.Count - 1;
                    Why = "no clear way on from it";
                    return null;
                }
                var way = find.Way(top, 0);
                var main = new int[_count];
                for (int i = 0; i < way.Count; i++) main[top + i] = way[i];
                return main;
            }

            /// <summary>
            /// Where he decides, and the way round from there. A jump with none from its own place is decided with the one above it.
            /// </summary>
            List<ParkStop> Rounds(int[] main)
            {
                var find = new WayFinder(_count, Open, Price);
                var with = new bool[_jumps.Count]; // decided with the jump above it
                while (true)
                {
                    find.Solve(i => Back(i, with), true, main);
                    int none = -1;
                    for (int j = _jumps.Count - 1; j >= 0 && none < 0; j--)
                        if (!with[j] && double.IsPositiveInfinity(find.Cost(DecideStep(j), 0))) none = j;
                    if (none < 0) break;
                    if (none == 0 || _starts[none] - _end[none - 1] > 2 * Decide)
                    {
                        Stuck = none;
                        Why = "no way round it";
                        return null;
                    }
                    with[none] = true;
                }
                var stops = new List<ParkStop>();
                for (int j = 0; j < _jumps.Count; j++)
                {
                    if (!with[j])
                    {
                        int from = DecideStep(j);
                        var way = find.Way(from, 0);
                        int back = from + way.Count - 1;
                        // a step of the line at each end, so the curve goes over from the one to the other without a jog
                        way.Insert(0, main[Math.Max(0, from - 1)]);
                        if (back + 1 < _count) way.Add(main[back + 1]);
                        stops.Add(new ParkStop
                        {
                            First = j, At = from * WayFinder.Step, RoundFrom = from - 1,
                            Round = way.Select(o => o * WayFinder.Across).ToArray(), RoundEnd = back * WayFinder.Step,
                        });
                    }
                    var stop = stops[stops.Count - 1];
                    stop.Jumps.Add(_jumps[j]);
                    stop.Starts.Add(_starts[j]);
                    stop.End = _end[j];
                }
                return stops;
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

            /// <summary>how wide his turns can be at each step: none where he has a jump to line up or land</summary>
            double[] Sways(int[] main)
            {
                var sway = new double[_count];
                for (int i = 0; i < _count; i++)
                {
                    bool busy = On(i) >= 0;
                    for (int near = 1; near <= 3 && !busy; near++) busy = On(i + near) >= 0 || On(i - near) >= 0;
                    if (busy) continue;
                    int room = 0;
                    while (room < Side && Free(i, main[i] - room - 1) && Free(i, main[i] + room + 1)) room++;
                    sway[i] = Math.Max(0, Math.Min(MostSway, room * WayFinder.Across - SwaySpare));
                }
                return sway;
            }

            bool Free(int i, int o) => Math.Abs(o) <= Side && Open(i, o);

            /// <summary>
            /// The lip speeds that put him on every landing of `stop` with room, each jump's speed the one the landing before leaves him;
            /// the widest run of them that does
            /// </summary>
            void Speeds(ParkStop stop)
            {
                const int tries = 40;
                var jump = stop.Jumps[0];
                double least = jump.LeastSpeed, step = (jump.MostSpeed - least) / tries, from = double.NaN;
                for (int i = 0; i <= tries + 1; i++)
                {
                    double lip = least + i * step;
                    bool lands = i <= tries && Lands(stop, lip, _ground.Ground);
                    if (lands && double.IsNaN(from)) from = lip;
                    if (lands || double.IsNaN(from)) continue;
                    if (lip - step - from > stop.MostLip - stop.LeastLip) { stop.LeastLip = from; stop.MostLip = lip - step; }
                    from = double.NaN;
                }
                if (!stop.Rideable) return;
                double back = stop.Starts[0] - stop.At;
                stop.Least = jump.SpeedAbove(stop.LeastLip, back, _ground.Ground);
                stop.Most = jump.SpeedAbove(stop.MostLip, back, _ground.Ground);
            }
        }

        /// <summary>
        /// whether `lip` m/s at the first lip of `stop` lands him well on each of its jumps, gliding from one to the next
        /// </summary>
        public static bool Lands(ParkStop stop, double lip, IGround ground)
        {
            for (int i = 0; i < stop.Jumps.Count; i++)
            {
                var jump = stop.Jumps[i];
                var fly = jump.Fly(lip);
                if (!fly.Lands(jump, LandSpare) || fly.DownS > jump.LandingS + LandShare * jump.LandingLength) return false;
                if (i + 1 < stop.Jumps.Count) lip = LipAfter(stop, i, fly, ground);
            }
            return true;
        }

        /// <summary>the speed at the next lip after landing `fly` off jump `i` of `stop`</summary>
        public static double LipAfter(ParkStop stop, int i, JumpFlight fly, IGround ground) =>
            stop.Jumps[i + 1].LipFrom(stop.Starts[i] + fly.DownS - stop.Starts[i + 1], fly.After, ground);

        /// <summary>one line for the log</summary>
        public string Text()
        {
            var routes = _all.Select(r => string.Format(CultureInfo.InvariantCulture, "{0} ({1} jumps, {2:F0} m)",
                r.Name, r.Stops.Sum(s => s.Jumps.Count), r.End - r.Start));
            return $"[park riders] {_all.Count} routes: {string.Join("; ", routes)}";
        }
    }
}
