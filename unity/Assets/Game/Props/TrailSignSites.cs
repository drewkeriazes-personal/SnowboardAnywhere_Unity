using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>the trail symbols of North America; none on a lift, or on a run the map does not grade</summary>
    public enum TrailSymbol { None, Circle, Square, Diamond, Diamonds, Extreme }

    /// <summary>one run (or lift) on a sign</summary>
    public sealed class TrailPanel
    {
        public string Name;
        public TrailPanelKind Kind = TrailPanelKind.Run;
        /// <summary>the pack's word for how hard it is; null on a lift, or a run with none</summary>
        public string Difficulty;
        public bool Groomed;
        /// <summary>the way it really goes from here (radians clockwise from north)</summary>
        public double Leaves;

        public TrailSymbol Symbol => Difficulty switch
        {
            "novice" => TrailSymbol.Circle, "easy" => TrailSymbol.Circle, "intermediate" => TrailSymbol.Square,
            "advanced" => TrailSymbol.Diamond, "expert" => TrailSymbol.Diamonds, "extreme" => TrailSymbol.Extreme,
            "freeride" => TrailSymbol.Diamonds, _ => TrailSymbol.None,
        };
    }

    /// <summary>one place along the way down a sign may stand beside: a point on the line, the way riders go there, and where a
    /// rider is when he should be reading it, and at the latest (pack metres, radians clockwise from north)</summary>
    public readonly struct TrailStation
    {
        public readonly double X, Y, Heading;
        public readonly (double x, double y) Eye, LastEye;
        /// <summary>the way he comes at it over the last metres, round a bend not the way the run goes just there</summary>
        public double Comes => Math.Atan2(X - LastEye.x, Y - LastEye.y);

        public TrailStation(double x, double y, double heading, (double x, double y) eye, (double x, double y) lastEye)
        {
            X = x; Y = y; Heading = heading; Eye = eye; LastEye = lastEye;
        }
    }

    /// <summary>how a sign that is no stack of panels stands: how far from the middle of the way out it may be, and over the snow the
    /// top of its face and its middle (m)</summary>
    public sealed class TrailSignStand
    {
        public double Furthest, Top, Middle;
        /// <summary>the way someone reading it faces when it stands at (x, y)</summary>
        public Func<double, double, double> Facing;
    }

    /// <summary>a sign the rule asks for: what it says, and where it may stand, the best place first</summary>
    public sealed class TrailSignSite
    {
        /// <summary>stable from load to load, for the hand file: "split Born Free, Cub's Way"</summary>
        public string Id;
        public TrailSignReason Reason;
        public IReadOnlyList<TrailStation> Stations;
        /// <summary>places closer together and further down, for when none of Stations has room</summary>
        public IReadOnlyList<TrailStation> Else = Array.Empty<TrailStation>();
        /// <summary>the side to try first: 1 right of the way down, -1 left</summary>
        public int Side = 1;
        public List<TrailPanel> Panels = new List<TrailPanel>();
        /// <summary>bowls for the rows it has left, the nearest first: on it only where it stands with them
        /// (<see cref="TrailSignPlace.WithBowls"/>)</summary>
        public IReadOnlyList<TrailPanel> Bowls = Array.Empty<TrailPanel>();
        /// <summary>null: posts and panels, read by someone coming down the way</summary>
        public TrailSignStand Stand;
        /// <summary>the top of its face over the snow (m)</summary>
        public double Top => Stand?.Top ?? TrailSignKit.TopOf(Panels.Count);
        public double X => Stations[0].X;
        public double Y => Stations[0].Y;

        /// <summary>the same sign with these panels, left arrows at the top, as a rider's eye goes</summary>
        public TrailSignSite With(IEnumerable<TrailPanel> panels) => new TrailSignSite
        {
            Id = Id, Reason = Reason, Stations = Stations, Else = Else, Side = Side, Stand = Stand,
            Panels = panels.OrderBy(p => TrailSignSites.Turn(p.Leaves - Stations[0].Comes)).ToList(),
        };
    }

    /// <summary>
    /// Which signs a resort needs, from its run lines and lifts, and the ways into its bowls where they are known: the packs hold
    /// no real sign positions, so every place is an estimate. A sign stands at a lift's top for the runs that start there, above a split while there is time to choose, and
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
        /// <summary>no place up there: then on down, but this far above the split (m). He has read it by the time he is at it</summary>
        const double Before = 10;
        /// <summary>still no place: every Closer metres. Where both runs start at the split he stands at the top and reads it
        /// ahead of him, so there it may be this far past; a run's own name may be this far down it (m; estimates)</summary>
        const double Closer = 5, PastStart = 20, DownRun = 60;
        /// <summary>where he reads it from (m up the hill): arrow and colour from here, the name from half of it</summary>
        public const double ReadFrom = 40;
        /// <summary>round a bend or in a tight place, where he must see it from at the latest (m): 2 s at 40 km/h, and a cat track
        /// is slower</summary>
        public const double ReadLast = 25;
        /// <summary>a run starts at a lift's top within this of it and this little above it (m)</summary>
        public const double AtLift = 90, OverLift = 8;
        /// <summary>lift tops this near share a sign, splits this near do, and a run's end this near a lift's bottom reaches it
        /// (m)</summary>
        public const double LiftsShare = 60;
        const double SplitsShare = 30, SameJunction = 60, Reaches = 80;
        /// <summary>a lift top's sign is past the unloading ramp: from this far on (m)</summary>
        const double PastLift = 22;
        const double DownFromTop = 10;
        /// <summary>the run's next metres, which the arrow shows</summary>
        public const double Shows = 50;
        /// <summary>the tallest stack in the photos (Winter Park)</summary>
        public const int MostPanels = 7;
        const double Step = 5;

        /// <param name="bowls">null: not known, so none is named</param>
        public static List<TrailSignSite> Of(Features features, BowlWays bowls = null)
        {
            var sites = Of(features, RunLines.Of(features));
            if (bowls != null) AddBowls(sites, bowls.Ways);
            return sites;
        }

        public static List<TrailSignSite> Of(Features features, IReadOnlyList<RunLine> lines)
        {
            var sites = LiftTops(features, lines);
            foreach (var split in Splits(lines).OrderByDescending(s => s.Down))
            {
                // a lift top that already names both is the same choice
                if (sites.Any(o => o.Reason == TrailSignReason.LiftTop && Away(o, split.Site) < AtLift && Names(o, split.Site))) continue;
                var near = sites.FirstOrDefault(o => Away(o, split.Site) < SplitsShare
                    && (o.Reason == TrailSignReason.Split || More(o, split.Site).Count() + o.Panels.Count <= MostPanels));
                if (near == null) sites.Add(split.Site);
                else near.Panels.AddRange(More(near, split.Site).ToList());
            }
            // two at one junction: the one that says it all is enough
            sites.RemoveAll(s => s.Reason == TrailSignReason.Split
                && sites.Any(o => o.Panels.Count > s.Panels.Count && Away(o, s) < SameJunction && Names(o, s)));
            foreach (var line in lines.Where(l => l.Highest))
                if (!sites.Any(o => o.Panels.Any(p => p.Name == line.Name)
                    && Geom2D.Length(o.X - line.Top[0], o.Y - line.Top[1]) < AtLift + PastLift)) sites.Add(RunTop(lines, line));
            return Named(sites.SelectMany(Halved).ToList());
        }

        static double Away(TrailSignSite a, TrailSignSite b) => Geom2D.Length(a.X - b.X, a.Y - b.Y);

        /// <summary>what `other` says that `sign` does not</summary>
        static IEnumerable<TrailPanel> More(TrailSignSite sign, TrailSignSite other) =>
            other.Panels.Where(p => sign.Panels.All(q => q.Name != p.Name));

        static bool Names(TrailSignSite sign, TrailSignSite other) => !More(sign, other).Any();

        /// <summary>more than a sign can hold goes on a second one, which finds its own place beside the first</summary>
        static IEnumerable<TrailSignSite> Halved(TrailSignSite s)
        {
            var panels = s.With(s.Panels).Panels;
            for (int i = 0; i < panels.Count; i += MostPanels) yield return s.With(panels.Skip(i).Take(MostPanels));
        }

        /// <summary>
        /// the bowls a rider can drop into, on the rows the signs at their lifts' tops have left. One with a row on none gets a
        /// board at its nearest lift, last of all, so it takes no other sign's place
        /// </summary>
        /// <param name="ways">the shortest first</param>
        static void AddBowls(List<TrailSignSite> sites, IReadOnlyList<BowlWay> ways)
        {
            // by where he gets off, not by the sign: that is a way past it
            double Off(TrailSignSite s, BowlWay way) => s.Stations.Min(at => Geom2D.Length(at.Eye.x - way.Top[0], at.Eye.y - way.Top[1]));
            var tops = sites.Where(s => s.Reason == TrailSignReason.LiftTop).ToDictionary(s => s, s => new List<TrailPanel>());
            var named = new HashSet<string>();
            foreach (var way in ways)
            {
                var here = tops.Where(t => Off(t.Key, way) < LiftsShare).OrderBy(t => Off(t.Key, way)).ToList();
                if (here.Any(t => t.Value.Any(p => p.Name == way.Bowl.Name))) continue;
                var room = here.FirstOrDefault(t => t.Key.Panels.Count + t.Value.Count < MostPanels);
                if (room.Key == null) continue;
                room.Value.Add(Panel(way));
                named.Add(way.Bowl.Name);
            }
            foreach (var (site, bowls) in tops) site.Bowls = bowls;
            var own = new List<TrailSignSite>();
            foreach (var way in ways)
            {
                if (!named.Add(way.Bowl.Name)) continue;
                var board = own.FirstOrDefault(s => s.Panels.Count < MostPanels && Off(s, way) < LiftsShare);
                if (board == null)
                    own.Add(board = new TrailSignSite { Reason = TrailSignReason.LiftTop, Stations = Past(way.Bottom, way.Top) });
                board.Panels.Add(Panel(way));
            }
            sites.AddRange(Named(own.Select(s => s.With(s.Panels)).ToList()));
        }

        static TrailPanel Panel(BowlWay way) => new TrailPanel
        {
            Name = way.Bowl.Name, Difficulty = way.Bowl.Difficulty, Groomed = way.Bowl.Groomed, Leaves = way.Leaves,
        };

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

        /// <summary>the run as it goes on from `s` metres down its line</summary>
        static TrailPanel Panel(RunLine line, double s)
        {
            var piece = line.PieceAt(s + 1);
            return new TrailPanel
            {
                Name = line.Name, Difficulty = piece.Difficulty, Groomed = piece.Groomed, Leaves = line.Heading(s, Shows),
            };
        }

        /// <summary>places up `line` from `s` metres down it, then on down it to `last`</summary>
        static List<TrailStation> Along(RunLine line, double s, double last)
        {
            var places = new List<double> { s };
            for (double at = s - Back; at > 0 && places.Count <= Backs; at -= Back) places.Add(at);
            for (double at = s + Back; at <= last && at <= s + Backs * Back; at += Back) places.Add(at);
            return places.Select(at => Station(line, at)).ToList();
        }

        /// <summary>every place down `line` between two distances</summary>
        static List<TrailStation> Every(RunLine line, double from, double to)
        {
            var places = new List<TrailStation>();
            for (double at = Math.Max(0, from); at <= to; at += Closer) places.Add(Station(line, at));
            return places;
        }

        static TrailStation Station(RunLine line, double at)
        {
            var (x, y) = line.At(at);
            double heading = line.Heading(at, Ahead / 2);
            (double, double) From(double back)
            {
                // above the run's top he comes straight at it
                double over = Math.Max(0, back - at);
                var (ex, ey) = line.At(at - back);
                return (ex - Math.Sin(heading) * over, ey - Math.Cos(heading) * over);
            }
            return new TrailStation(x, y, heading, From(ReadFrom), From(ReadLast));
        }

        /// <summary>where the run starts off another, before riders reach it there; else, or if that has no room, at its top</summary>
        static TrailSignSite RunTop(IReadOnlyList<RunLine> lines, RunLine line)
        {
            var own = Along(line, Math.Min(DownFromTop, line.Length / 2), line.Length / 2);
            var (way, down) = Feeder(lines, line, 0);
            return new TrailSignSite
            {
                Reason = TrailSignReason.RunTop, Panels = { Panel(line, 0) },
                Stations = way == line ? own : Along(way, Math.Max(0, down - Ahead), down - Before).Concat(own).ToList(),
                Else = Every(line, 0, Math.Min(DownRun, line.Length / 2)),
            };
        }

        sealed class Split { public TrailSignSite Site; public double Down; }

        static IEnumerable<Split> Splits(IReadOnlyList<RunLine> lines)
        {
            for (int i = 0; i < lines.Count; i++)
                for (int j = i + 1; j < lines.Count; j++)
                    if (lines[i].Name != lines[j].Name && lines[i].Near(lines[j], Shares))
                        foreach (var (a, b) in Partings(lines[i], lines[j])) yield return At(lines, lines[i], a, lines[j], b);
        }

        /// <summary>the sign above where `a` and `b` part, `sa` and `sb` metres down them</summary>
        static Split At(IReadOnlyList<RunLine> lines, RunLine a, double sa, RunLine b, double sb)
        {
            // riders come down the one with more run above; the other is the one that leaves
            var (stem, s, leaving, from) = sa >= sb ? (a, sa, b, sb) : (b, sb, a, sa);
            var (way, down) = s >= Ahead ? (stem, s) : Feeder(lines, stem, s);
            var site = new TrailSignSite
            {
                Reason = TrailSignReason.Split, Stations = Along(way, Math.Max(0, down - Ahead), down - Before),
                Else = Every(way, down - Ahead - Backs * Back, down < Before ? down + PastStart : down - Before),
                Panels = { Panel(stem, s), Panel(leaving, from) },
            };
            // away from the run that leaves, so the sign is not in its mouth
            site.Side = Turn(site.Panels[1].Leaves - site.Panels[0].Leaves) > 0 ? -1 : 1;
            return new Split { Site = site, Down = s };
        }

        /// <summary>`stem` starts just above, so riders come to it on another run: the one with the most hill above, if any</summary>
        static (RunLine way, double down) Feeder(IReadOnlyList<RunLine> lines, RunLine stem, double s)
        {
            var (x, y) = stem.At(s);
            var best = (way: stem, down: s);
            foreach (var line in lines)
            {
                var (away, down) = line.Nearest(x, y);
                if (away < Parted && down > best.down) best = (line, down);
            }
            return best;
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

        /// <summary>every lift with its lower and its upper end</summary>
        internal static List<(LiftFeature lift, double[] bottom, double[] top)> LiftEnds(Features features) =>
            features.Lifts.Where(l => l.Stations != null && l.Stations.Length >= 2).Select(l =>
            {
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1];
                return (lift: l, bottom: a[2] <= b[2] ? a : b, top: a[2] <= b[2] ? b : a);
            }).ToList();

        static List<TrailSignSite> LiftTops(Features features, IReadOnlyList<RunLine> lines)
        {
            var lifts = LiftEnds(features);
            var signs = new List<(double[] top, List<RunLine> runs, TrailSignSite site)>();
            foreach (var (lift, bottom, top) in lifts)
            {
                var runs = lines.Where(l => l.Highest && Geom2D.Length(l.Top[0] - top[0], l.Top[1] - top[1]) < AtLift
                    && l.Top[2] < top[2] + OverLift).ToList();
                if (runs.Count == 0) continue;
                var near = signs.FirstOrDefault(s => Geom2D.Length(s.top[0] - top[0], s.top[1] - top[1]) < LiftsShare);
                if (near.runs != null)
                {
                    near.runs.AddRange(runs.Except(near.runs));
                    near.site.Stations = near.site.Stations.Concat(Past(bottom, top)).ToList();
                }
                else signs.Add((top, runs, new TrailSignSite { Reason = TrailSignReason.LiftTop, Stations = Past(bottom, top) }));
            }
            // on a crowded summit, a sign whose runs all stand on a bigger one close by only adds to the clutter
            var kept = new List<(double[] top, List<RunLine> runs, TrailSignSite site)>();
            foreach (var s in signs.OrderByDescending(s => s.runs.Count))
                if (!kept.Any(o => Away(o.site, s.site) < LiftsShare && !s.runs.Except(o.runs).Any())) kept.Add(s);
            foreach (var (top, runs, site) in kept)
            {
                site.Panels.AddRange(runs.Select(r => Panel(r, 0)));
                foreach (var (lift, bottom, _) in lifts)
                {
                    var to = runs.FirstOrDefault(r => Geom2D.Length(r.End[0] - bottom[0], r.End[1] - bottom[1]) < Reaches);
                    if (to == null || string.IsNullOrWhiteSpace(lift.Name) || lifts.Any(l => l.lift == lift && l.top == top)) continue;
                    site.Panels.Add(new TrailPanel { Name = lift.Name, Kind = TrailPanelKind.Lift, Leaves = to.Heading(0, Shows) });
                }
            }
            return kept.Select(s => s.site).ToList();
        }

        /// <summary>places on past a lift's top, the way riders come off it</summary>
        static List<TrailStation> Past(double[] bottom, double[] top)
        {
            double heading = Math.Atan2(top[0] - bottom[0], top[1] - bottom[1]), ux = Math.Sin(heading), uy = Math.Cos(heading);
            return Enumerable.Range(0, Backs + 1).Select(i => PastLift + i * Back)
                .Select(d => new TrailStation(top[0] + ux * d, top[1] + uy * d, heading, (top[0], top[1]), (top[0], top[1]))).ToList();
        }
    }
}
