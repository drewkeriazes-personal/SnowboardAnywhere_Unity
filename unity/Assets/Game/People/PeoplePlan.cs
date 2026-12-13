using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    public enum PersonKind { pair, sitter }

    /// <summary>-people (TS PeopleMode): as planned, every spot a centred pair, every spot a sitter, or none (FEAT-307)</summary>
    public enum PeopleMode { Planned, Center, Sitters, Off }

    /// <summary>a planned spot (TS world/people/plan.ts PlannedPerson)</summary>
    public sealed class PlannedPerson
    {
        /// <summary>stable id: run index and slot</summary>
        public string id;
        public int run;
        public string runName;
        public PersonKind kind;
        /// <summary>the pair stands across the middle of the run</summary>
        public bool center;
        /// <summary>which side of the run (+1 right of its direction, -1 left) and how far out, 0..1 of the half width</summary>
        public int side;
        public double frac;
        /// <summary>the point on the run's line (pack metres) and the line's direction there (unit)</summary>
        public double x, y, z, dx, dy;
        /// <summary>0..1, for the outfits and the small variations</summary>
        public double seed;
    }

    /// <summary>
    /// FEAT-307 (U-63): where the static people stand on the runs, a direct port of TS world/people/plan.ts: planned once
    /// per pack from features.json alone, seeded per run (the pack's slug and the run's OSM id, through mulberry32), so a
    /// run always gets the same people. <see cref="StaticPeople"/> then settles each spot on the mask and the terrain.
    /// </summary>
    public static class PeoplePlan
    {
        /// <summary>runs shorter than this get nobody (m); a short one (to LONG_RUN) at most one</summary>
        public const double MIN_RUN = 150, LONG_RUN = 300;
        /// <summary>keep clear of a lift's line, its bottom (the maze) and its top (the unload) (m)</summary>
        public const double LIFT_CLEAR = 18, BOTTOM_CLEAR = 70, TOP_CLEAR = 40;
        /// <summary>keep clear of the start and the landmarks, and of another planned person (m)</summary>
        public const double AVOID_CLEAR = 80, PEOPLE_GAP = 60;
        /// <summary>keep clear of a SLOW sign's site (m)</summary>
        public const double SIGN_CLEAR = 40;
        public const int CENTER_ONE_IN = 10;
        /// <summary>terrain parks and features: runs whose name says so get nobody (ECMAScript, so \b is JS's)</summary>
        static readonly Regex PARK_RE = new Regex(@"terrain park|half ?pipe|superpipe|\bjumps?\b|kicker|\bjibs?\b|\brails?\b|boarder ?cross|skier ?cross",
            RegexOptions.IgnoreCase | RegexOptions.ECMAScript);

        /// <summary>
        /// What TS session/World.ts keeps the people clear of: the pack's start and its gateway landmarks (FEAT-243's
        /// `meta.landmarks`, the well-formed ones), and the SLOW signs' sites (FEAT-306).
        /// </summary>
        public static (List<double[]> avoid, List<double[]> signs) Clearances(PackReader pack)
        {
            var avoid = new List<double[]> { new[] { pack.Meta.StartX, pack.Meta.StartY } };
            if (pack.Meta.Raw != null && pack.Meta.Raw.TryGetValue("landmarks", out var lv) && lv is List<object> list)
                foreach (var o in list)
                {
                    if (!(o is Dictionary<string, object> l) || !(l.TryGetValue("kind", out var k) && (k as string) == "gateway")
                        || !(l.TryGetValue("name", out var n) && n is string) || !(l.TryGetValue("text", out var t) && t is string)) continue;
                    bool fin = true;
                    foreach (var f in new[] { "x", "y", "heading", "span", "clearance" })
                        fin &= l.TryGetValue(f, out var v) && v is double d && !double.IsNaN(d) && !double.IsInfinity(d);
                    if (fin) avoid.Add(new[] { (double)l["x"], (double)l["y"] });
                }
            var signs = new List<double[]>();
            foreach (var s in SlowSignSites.Sites(pack.Features, pack.Meta.Slug)) signs.Add(new[] { s.cx, s.cy });
            return (avoid, signs);
        }

        /// <summary>true when (x, y) is on a lift's line or at its stations</summary>
        public static bool NearLift(Features f, double x, double y)
        {
            foreach (var l in f.Lifts)
            {
                var s = l.Stations;
                if (s == null || s.Length < 2) continue;
                var lo = s[0][2] <= s[s.Length - 1][2] ? s[0] : s[s.Length - 1];
                var hi = lo == s[0] ? s[s.Length - 1] : s[0];
                // DetMath in the clearances: a seeded spot near a threshold is kept or dropped as TS does
                if (DetMath.hypot(x - lo[0], y - lo[1]) < BOTTOM_CLEAR || DetMath.hypot(x - hi[0], y - hi[1]) < TOP_CLEAR) return true;
                var line = l.Cable != null && l.Cable.Length >= 2 ? l.Cable : s;
                for (int i = 1; i < line.Length; i++)
                    if (Geom2D.SegDist(x, y, line[i - 1][0], line[i - 1][1], line[i][0], line[i][1]) < LIFT_CLEAR) return true;
                for (int i = 1; i < s.Length; i++)
                    if (Geom2D.SegDist(x, y, s[i - 1][0], s[i - 1][1], s[i][0], s[i][1]) < LIFT_CLEAR) return true;
            }
            return false;
        }

        /// <summary>how many people a run of this length gets (0..2), from its own random stream</summary>
        public static int CountFor(double length, double r)
        {
            if (length < MIN_RUN) return 0;
            if (length < LONG_RUN) return r < 0.7 ? 0 : 1;
            return r < 0.45 ? 0 : r < 0.85 ? 1 : 2;
        }

        /// <summary>
        /// The people for a pack: per run (not areas, not parks, at least MIN_RUN long), 0 to 2 spots in the middle 70% of
        /// its length, each a chatting pair of skiers (55%) or a snowboarder sitting (45%), away from the lifts, the
        /// clearances and each other. Same features and slug, same plan, draw for draw with TS.
        /// </summary>
        public static List<PlannedPerson> Plan(Features features, string slug, List<double[]> avoid = null, List<double[]> signs = null,
            PeopleMode mode = PeopleMode.Planned)
        {
            var output = new List<PlannedPerson>();
            if (mode == PeopleMode.Off) return output;
            for (int ri = 0; ri < features.Runs.Count; ri++)
            {
                var run = features.Runs[ri];
                var p = run.Points;
                if (run.Area || p == null || p.Length < 2 || PARK_RE.IsMatch(run.Name ?? "")) continue;
                var cum = new double[p.Length];
                // DetMath here and below: the seeded spots land on TS's, bit for bit
                for (int i = 1; i < p.Length; i++) cum[i] = cum[i - 1] + DetMath.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]);
                double len = cum[p.Length - 1];
                string key = run.OsmId ?? $"{ri}:{run.Name ?? ""}";
                var rand = new Rng(Hash.fnv1a($"{slug}:{key}"));
                int n = CountFor(len, rand.next());
                for (int k = 0; k < n; k++)
                {
                    // the slots split the middle of the run, so two on one run stand well apart
                    double lo = n == 1 ? 0.15 : k == 0 ? 0.15 : 0.55, hi = n == 1 ? 0.85 : k == 0 ? 0.45 : 0.85;
                    double t = lo + (hi - lo) * rand.next();
                    var kind = rand.next() < 0.55 ? PersonKind.pair : PersonKind.sitter;
                    double cr = rand.next(); // drawn every time, so -people center keeps the same spots
                    bool center = kind == PersonKind.pair && cr < 1.0 / CENTER_ONE_IN;
                    if (mode != PeopleMode.Planned) (kind, center) = mode == PeopleMode.Center ? (PersonKind.pair, true) : (PersonKind.sitter, false);
                    int side = rand.next() < 0.5 ? -1 : 1;
                    double frac = 0.6 + 0.25 * rand.next();
                    double seed = rand.next();
                    // the point and direction t * len along the line
                    double d = t * len;
                    int s = 1;
                    while (s < p.Length - 1 && cum[s] < d) s++;
                    double[] a = p[s - 1], b = p[s];
                    double seg = cum[s] - cum[s - 1];
                    if (seg == 0) seg = 1e-9;
                    double u = Math.Max(0, Math.Min(1, (d - cum[s - 1]) / seg));
                    double ex = b[0] - a[0], ey = b[1] - a[1], el = DetMath.hypot(ex, ey);
                    if (el == 0) el = 1;
                    double x = a[0] + ex * u, y = a[1] + ey * u;
                    if (NearLift(features, x, y) || Within(avoid, x, y, AVOID_CLEAR) || Within(signs, x, y, SIGN_CLEAR)) continue;
                    bool crowded = false;
                    foreach (var o in output) if (DetMath.hypot(o.x - x, o.y - y) < PEOPLE_GAP) { crowded = true; break; }
                    if (crowded) continue;
                    output.Add(new PlannedPerson
                    {
                        id = $"{ri}.{k}", run = ri, runName = run.Name, kind = kind, center = center, side = side, frac = frac,
                        x = x, y = y, z = a[2] + (b[2] - a[2]) * u, dx = ex / el, dy = ey / el, seed = seed,
                    });
                }
            }
            return output;
        }

        /// <summary>TS parsePeopleMode: the -people word (null: as planned; 0 is off too)</summary>
        public static PeopleMode ModeOf(string word) =>
            word == "center" ? PeopleMode.Center : word == "sitters" ? PeopleMode.Sitters : word == "off" || word == "0" ? PeopleMode.Off : PeopleMode.Planned;

        static bool Within(List<double[]> pts, double x, double y, double r)
        {
            // DetMath: as NearLift, a clearance on the seeded spots
            if (pts != null) foreach (var q in pts) if (DetMath.hypot(x - q[0], y - q[1]) < r) return true;
            return false;
        }
    }
}
