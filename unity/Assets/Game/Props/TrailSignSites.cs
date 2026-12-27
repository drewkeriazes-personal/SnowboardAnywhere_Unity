using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    public enum TrailSignReason { LiftTop, Split, RunTop }

    /// <summary>the trail symbols of North America; none on a lift, or on a run the map does not grade</summary>
    public enum TrailSymbol { None, Circle, Square, Diamond, Diamonds }

    /// <summary>one run (or lift) on a sign</summary>
    public sealed class TrailPanel
    {
        public string Name;
        public TrailSymbol Symbol;
        public bool Groomed;
        /// <summary>the way it really goes from here (radians clockwise from north)</summary>
        public double Leaves;
    }

    /// <summary>one place along the way down a sign may stand beside: a point on the line, the way riders go there, and where a
    /// rider is when he should be reading it (pack metres, radians clockwise from north)</summary>
    public readonly struct TrailStation
    {
        public readonly double X, Y, Heading, EyeX, EyeY;

        public TrailStation(double x, double y, double heading, double eyeX, double eyeY)
        {
            X = x; Y = y; Heading = heading; EyeX = eyeX; EyeY = eyeY;
        }
    }

    /// <summary>a sign the rule asks for: what it says, and where it may stand, the best place first</summary>
    public sealed class TrailSignSite
    {
        /// <summary>stable from load to load, for the hand file: "split Born Free, Cub's Way"</summary>
        public string Id;
        public TrailSignReason Reason;
        public IReadOnlyList<TrailStation> Stations;
        /// <summary>the side to try first: 1 right of the way down, -1 left</summary>
        public int Side = 1;
        public List<TrailPanel> Panels = new List<TrailPanel>();
        public double X => Stations[0].X;
        public double Y => Stations[0].Y;
    }

    /// <summary>
    /// Which signs a resort needs, from its run lines and lifts alone: the packs hold no real sign positions, so every place is
    /// an estimate. A sign stands at a lift's top for the runs that start there, above a split while there is time to choose, and
    /// at the top of a run no other sign has named. Where it stands across the run is <see cref="TrailSignPlace"/>'s.
    /// </summary>
    public static class TrailSignSites
    {
        /// <summary>two runs this near share the snow, and past Parted they are leaving each other (m)</summary>
        const double Shares = 20, Parted = 8;
        /// <summary>runs that only cross share less than this; both go on this far past a split; a gap this short in the shared
        /// stretch is an island of trees (m)</summary>
        const double RanTogether = 60, GoesOn = 40, Island = 60;
        /// <summary>a sign's distance above the split (m): with the name read from 20 m off, 4.5 s to choose in at 40 km/h</summary>
        public const double Ahead = 30;
        /// <summary>the next place to try is this much further up the hill, this many times (m)</summary>
        const double Back = 10;
        const int Backs = 4;
        /// <summary>where he reads it from (m up the hill): arrow and colour from here, the name from half of it</summary>
        public const double ReadFrom = 40;
        /// <summary>a run starts at a lift's top within this of it and this little above it (m)</summary>
        const double AtLift = 90, OverLift = 8;
        /// <summary>lift tops this near share a sign, splits this near do, and a run's end this near a lift's bottom reaches it
        /// (m)</summary>
        const double LiftsShare = 60, SplitsShare = 30, Reaches = 80;
        /// <summary>a lift top's sign is past the unloading ramp: from this far on (m)</summary>
        const double PastLift = 22;
        const double DownFromTop = 10;
        /// <summary>the run's next metres, which the arrow shows</summary>
        public const double Shows = 50;
        /// <summary>the tallest stack in the photos (Winter Park)</summary>
        public const int MostPanels = 7;
        const double Step = 5;

        public static List<TrailSignSite> Of(Features features) => Of(features, RunLines.Of(features));

        public static List<TrailSignSite> Of(Features features, IReadOnlyList<RunLine> lines)
        {
            var sites = LiftTops(features, lines);
            foreach (var split in Splits(lines).OrderByDescending(s => s.Down))
            {
                // a lift top that already names both is the same choice
                if (sites.Any(o => o.Reason == TrailSignReason.LiftTop && Away(o, split.Site) < AtLift && Names(o, split.Site))) continue;
                var near = sites.FirstOrDefault(o => o.Reason == TrailSignReason.Split && Away(o, split.Site) < SplitsShare);
                if (near == null) sites.Add(split.Site);
                else near.Panels.AddRange(split.Site.Panels.Where(p => near.Panels.All(q => q.Name != p.Name)));
            }
            foreach (var line in lines.Where(l => l.Highest))
                if (!sites.Any(o => o.Panels.Any(p => p.Name == line.Name)
                    && Geom2D.Length(o.X - line.Top[0], o.Y - line.Top[1]) < AtLift + PastLift)) sites.Add(RunTop(line));
            return Named(sites.SelectMany(Halved).ToList());
        }

        static double Away(TrailSignSite a, TrailSignSite b) => Geom2D.Length(a.X - b.X, a.Y - b.Y);

        static bool Names(TrailSignSite sign, TrailSignSite other) =>
            other.Panels.All(p => sign.Panels.Any(q => q.Name == p.Name));

        /// <summary>more than a sign can hold goes on a second one, which finds its own place beside the first</summary>
        static IEnumerable<TrailSignSite> Halved(TrailSignSite s)
        {
            // left arrows at the top, as a rider's eye goes
            var panels = s.Panels.OrderBy(p => Turn(p.Leaves - s.Stations[0].Heading)).ToList();
            for (int i = 0; i < panels.Count; i += MostPanels)
                yield return new TrailSignSite
                {
                    Reason = s.Reason, Stations = s.Stations, Side = s.Side, Panels = panels.Skip(i).Take(MostPanels).ToList(),
                };
        }

        static List<TrailSignSite> Named(List<TrailSignSite> sites)
        {
            var seen = new Dictionary<string, int>();
            foreach (var s in sites)
            {
                string kind = s.Reason == TrailSignReason.LiftTop ? "lift top" : s.Reason == TrailSignReason.Split ? "split" : "top";
                string id = $"{kind} {string.Join(", ", s.Panels.Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal))}";
                seen[id] = seen.TryGetValue(id, out int n) ? n + 1 : 1;
                s.Id = seen[id] == 1 ? id : $"{id} ({seen[id]})";
            }
            return sites;
        }

        /// <summary>an angle as the turn it is, from -pi (left about) to pi</summary>
        public static double Turn(double a) => Math.IEEERemainder(a, 2 * Math.PI);

        /// <summary>the arrow for a run that leaves at `leaves` on a sign read at `heading`: eighths of a turn right of straight
        /// up</summary>
        public static int Arrow(double leaves, double heading) => (int)Math.Round(Turn(leaves - heading) / (Math.PI / 4)) & 7;

        static TrailSymbol Symbol(string difficulty) => difficulty switch
        {
            "novice" => TrailSymbol.Circle, "easy" => TrailSymbol.Circle, "intermediate" => TrailSymbol.Square,
            "advanced" => TrailSymbol.Diamond, "expert" => TrailSymbol.Diamonds, "extreme" => TrailSymbol.Diamonds,
            "freeride" => TrailSymbol.Diamonds, _ => TrailSymbol.None,
        };

        /// <summary>the run as it goes on from `s` metres down its line</summary>
        static TrailPanel Panel(RunLine line, double s)
        {
            var piece = line.PieceAt(s + 1);
            return new TrailPanel
            {
                Name = line.Name, Symbol = Symbol(piece.Difficulty), Groomed = piece.Groomed, Leaves = line.Heading(s, Shows),
            };
        }

        /// <summary>places up `line` from `s` metres down it</summary>
        static List<TrailStation> Up(RunLine line, double s)
        {
            var places = new List<TrailStation>();
            for (int i = 0; i <= Backs; i++)
            {
                double at = Math.Max(0, s - i * Back);
                if (i > 0 && at <= 0) break;
                var (x, y) = line.At(at);
                double heading = line.Heading(at, Ahead / 2);
                // above the run's top he comes straight at it
                double over = Math.Max(0, ReadFrom - at);
                var (ex, ey) = line.At(at - ReadFrom);
                places.Add(new TrailStation(x, y, heading, ex - Math.Sin(heading) * over, ey - Math.Cos(heading) * over));
            }
            return places;
        }

        static TrailSignSite RunTop(RunLine line) => new TrailSignSite
        {
            Reason = TrailSignReason.RunTop, Stations = Up(line, Math.Min(DownFromTop, line.Length / 2)), Panels = { Panel(line, 0) },
        };

        sealed class Split { public TrailSignSite Site; public double Down; }

        static IEnumerable<Split> Splits(IReadOnlyList<RunLine> lines)
        {
            for (int i = 0; i < lines.Count; i++)
                for (int j = i + 1; j < lines.Count; j++)
                    if (lines[i].Name != lines[j].Name && lines[i].Near(lines[j], Shares))
                        foreach (var (a, b) in Partings(lines[i], lines[j])) yield return At(lines[i], a, lines[j], b);
        }

        /// <summary>the sign above where `a` and `b` part, `sa` and `sb` metres down them</summary>
        static Split At(RunLine a, double sa, RunLine b, double sb)
        {
            // riders come down the one with more run above; the other is the one that leaves
            var (stem, s, leaving, from) = sa >= sb ? (a, sa, b, sb) : (b, sb, a, sa);
            var site = new TrailSignSite
            {
                Reason = TrailSignReason.Split, Stations = Up(stem, Math.Max(0, s - Ahead)),
                    Panels = { Panel(stem, s), Panel(leaving, from) },
            };
            // away from the run that leaves, so the sign is not in its mouth
            site.Side = Turn(site.Panels[1].Leaves - site.Panels[0].Leaves) > 0 ? -1 : 1;
            return new Split { Site = site, Down = s };
        }

        /// <summary>
        /// where two runs that share the snow leave each other for good, metres down each. Not where they only cross, and not
        /// where one of them ends there (a merge).
        /// </summary>
        static IEnumerable<(double a, double b)> Partings(RunLine a, RunLine b)
        {
            bool on = false;
            double a0 = 0, b0 = 0, a1 = 0, b1 = 0, pa = 0, pb = 0;
            for (double s = 0; ; s += Step)
            {
                bool past = s > a.Length;
                double away = double.PositiveInfinity, t = 0;
                if (!past)
                {
                    var (x, y) = a.At(s);
                    (away, t) = b.Nearest(x, y);
                }
                if (away < Shares)
                {
                    if (!on) (on, a0, b0, pa, pb) = (true, s, t, s, t);
                    (a1, b1) = (s, t);
                    if (away < Parted) (pa, pb) = (s, t);
                    continue;
                }
                if (on && !past && s - a1 <= Island) continue;
                bool starts = a0 < Step || b0 < Step, together = a1 - a0 >= RanTogether && b1 - b0 >= RanTogether / 2;
                if (on && (starts || together) && a.Length - a1 >= GoesOn && b.Length - b1 >= GoesOn) yield return (pa, pb);
                if (past) yield break;
                on = false;
            }
        }

        static List<TrailSignSite> LiftTops(Features features, IReadOnlyList<RunLine> lines)
        {
            var lifts = features.Lifts.Where(l => l.Stations != null && l.Stations.Length >= 2).Select(l =>
            {
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1];
                return (lift: l, bottom: a[2] <= b[2] ? a : b, top: a[2] <= b[2] ? b : a);
            }).ToList();
            var signs = new List<(double[] top, List<RunLine> runs, TrailSignSite site)>();
            foreach (var (lift, bottom, top) in lifts)
            {
                var runs = lines.Where(l => l.Highest && Geom2D.Length(l.Top[0] - top[0], l.Top[1] - top[1]) < AtLift
                    && l.Top[2] < top[2] + OverLift).ToList();
                if (runs.Count == 0) continue;
                var near = signs.FirstOrDefault(s => Geom2D.Length(s.top[0] - top[0], s.top[1] - top[1]) < LiftsShare);
                if (near.runs != null) near.runs.AddRange(runs.Except(near.runs));
                else signs.Add((top, runs, new TrailSignSite { Reason = TrailSignReason.LiftTop, Stations = Past(bottom, top) }));
            }
            foreach (var (top, runs, site) in signs)
            {
                site.Panels.AddRange(runs.Select(r => Panel(r, 0)));
                foreach (var (lift, bottom, _) in lifts)
                {
                    var to = runs.FirstOrDefault(r => Geom2D.Length(r.End[0] - bottom[0], r.End[1] - bottom[1]) < Reaches);
                    if (to == null || string.IsNullOrWhiteSpace(lift.Name) || lifts.Any(l => l.lift == lift && l.top == top)) continue;
                    site.Panels.Add(new TrailPanel { Name = lift.Name, Leaves = to.Heading(0, Shows) });
                }
            }
            return signs.Select(s => s.site).ToList();
        }

        /// <summary>places on past a lift's top, the way riders come off it</summary>
        static List<TrailStation> Past(double[] bottom, double[] top)
        {
            double heading = Math.Atan2(top[0] - bottom[0], top[1] - bottom[1]), ux = Math.Sin(heading), uy = Math.Cos(heading);
            return Enumerable.Range(0, Backs + 1).Select(i => PastLift + i * Back)
                .Select(d => new TrailStation(top[0] + ux * d, top[1] + uy * d, heading, top[0], top[1])).ToList();
        }
    }
}
