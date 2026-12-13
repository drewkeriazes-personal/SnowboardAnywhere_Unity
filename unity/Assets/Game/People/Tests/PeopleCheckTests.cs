using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People.Tests
{
    /// <summary>
    /// The rules of TS peoplecheck.mjs on Vail, with its labels and limits: the plan's per-run counts, nobody on a lift or at
    /// a station, on a park run or at the start, about 1 in 10 pairs dead centre, the same plan twice; slowsigncheck's last
    /// rule (no person within SIGN_CLEAR of a sign); and a settled person stopping a rider riding straight at it while one
    /// 15 m to the side rides on, on peoplecheck's 15 degree slope laid through the spot. Not here: the ?people= modes and
    /// hiding people (not in the Unity game: StaticPeople's summary), and the fall line on a test plane (every Vail spot's
    /// fall line and slope match TS in PeoplePlanTests). Edit mode, needs packs/vail (SBA_PACKS).
    /// </summary>
    public sealed class PeopleCheckTests
    {
        static readonly System.Text.RegularExpressions.Regex Park = new System.Text.RegularExpressions.Regex(
            @"terrain park|half ?pipe|superpipe|\bjumps?\b|kicker|\bjibs?\b|\brails?\b|boarder ?cross|skier ?cross",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.ECMAScript);

        static PackReader Vail()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack in {dir} (set SBA_PACKS)");
            return PackReader.Load(dir);
        }

        static double RunLength(RunFeature r)
        {
            double s = 0;
            for (int i = 1; i < r.Points.Length; i++) s += Geom2D.Length(r.Points[i][0] - r.Points[i - 1][0],
                r.Points[i][1] - r.Points[i - 1][1]);
            return s;
        }

        static string Key(PlannedPerson p)
            => $"{p.id}:{p.kind}:{p.center}:{p.side}:{p.x:R},{p.y:R},{p.z:R},{p.dx:R},{p.dy:R},{p.frac:R},{p.seed:R}";

        [Test]
        public void ThePlan()
        {
            var pack = Vail();
            var f = pack.Features;
            var avoid = new List<double[]> { new[] { pack.Meta.StartX, pack.Meta.StartY } };
            var plan = PeoplePlan.Plan(f, "vail", avoid);
            var fails = new List<string>();
            var runs = f.Runs.Select((r, i) => (r, len: RunLength(r), n: plan.Count(p => p.run == i))).ToList();
            var typical = runs.Where(q => !q.r.Area && q.len >= PeoplePlan.LONG_RUN).ToList();
            int none = typical.Count(q => q.n == 0);
            double mean = typical.Sum(q => q.n) / (double)Math.Max(1, typical.Count);
            TestContext.WriteLine($"vail: {plan.Count} people on {f.Runs.Count} runs, {typical.Count} runs of " +
                $"{PeoplePlan.LONG_RUN} m or more");
            if (!runs.All(q => q.n <= 2)) fails.Add($"0 to 2 per run: most on one run {runs.Max(q => q.n)}");
            if (!(none / (double)Math.Max(1, typical.Count) >= 0.35 && mean >= 0.3 && mean <= 1.2))
                fails.Add($"a typical run shows 0 to 2 and many none: {100.0 * none / Math.Max(1, typical.Count):F0}% none, " +
                    $"{mean:F2} a run");
            if (!(runs.All(q => q.len >= PeoplePlan.LONG_RUN || q.n <= 1) && runs.All(q => q.len >= PeoplePlan.MIN_RUN || q.n == 0)))
                fails.Add("short runs at most one, the shortest none");

            // an independent distance from every lift line and station
            double liftMin = double.PositiveInfinity, stationMin = double.PositiveInfinity;
            foreach (var p in plan)
                foreach (var l in f.Lifts)
                {
                    for (int i = 1; i < l.Stations.Length; i++)
                        liftMin = Math.Min(liftMin, Geom2D.SegDist(p.x, p.y, l.Stations[i - 1][0], l.Stations[i - 1][1], l.Stations[i][0],
                            l.Stations[i][1]));
                    foreach (var s in l.Stations) stationMin = Math.Min(stationMin, Geom2D.Length(p.x - s[0], p.y - s[1]));
                }
            if (!(liftMin >= PeoplePlan.LIFT_CLEAR - 1e-6 && stationMin >= PeoplePlan.TOP_CLEAR - 1e-6))
                fails.Add($"nobody on a lift line or at a station: nearest lift line {liftMin:F0} m, station {stationMin:F0} m");
            int parks = plan.Count(p => Park.IsMatch(p.runName ?? ""));
            if (parks > 0) fails.Add($"nobody on a terrain park run: {parks} on them");
            double startMin = plan.Min(p => Geom2D.Length(p.x - pack.Meta.StartX, p.y - pack.Meta.StartY));
            if (!(startMin >= PeoplePlan.AVOID_CLEAR)) fails.Add($"clear of the Free ride start: nearest {startMin:F0} m");
            var pairs = plan.Where(p => p.kind == PersonKind.pair).ToList();
            double centre = pairs.Count(p => p.center) / (double)Math.Max(1, pairs.Count);
            if (!(pairs.Count < 20 || (centre > 0.03
                && centre < 0.2))) fails.Add($"about 1 in 10 pairs dead centre: {100 * centre:F0}% of {pairs.Count}");
            if (!PeoplePlan.Plan(f, "vail", avoid).Select(Key).SequenceEqual(plan.Select(Key))) fails.Add("the same plan twice");

            // slowsigncheck: the people planned with the signs passed keep clear of them
            var at = SlowSignSites.Sites(f, "vail").Select(s => new[] { s.cx, s.cy }).ToList();
            int Near(List<PlannedPerson> q) => q.Count(p => at.Any(s => Geom2D.Length(p.x - s[0], p.y - s[1]) < PeoplePlan.SIGN_CLEAR));
            int before = Near(plan), close = Near(PeoplePlan.Plan(f, "vail", null, at));
            if (close > 0) fails.Add($"people clear of the signs: {close} within {PeoplePlan.SIGN_CLEAR} m of a sign");
            TestContext.WriteLine($"{at.Count} signs; {before} people would be near one without the signs passed, {close} with them");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>
        /// peoplecheck's rides: the first spot that settles, a rider at 12 m/s straight down its fall line from 30 m above it,
        /// and one 15 m to the side; the collider holds the people's posts only, as the TS plane does
        /// </summary>
        /// <summary>a settled person's first mesh waits for the drawn terrain round its spot; once built it stays</summary>
        [Test]
        public void APersonWaitsForTheGroundUnderIt()
        {
            var pack = Vail();
            var ground = new DemGround(pack);
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            bool ready = false;
            var asked = new List<string>();
            var people = new StaticPeople(pack, ground, new ColliderFeed())
            {
                GroundReady = (x0, y0, x1, y1) => { asked.Add($"{x0:R} {y0:R} {x1:R} {y1:R}"); return ready; },
            };
            try
            {
                StaticPeople.Spot spot = null;
                foreach (var s in people.spots)
                {
                    LoadTiles(pack, s.plan.x, s.plan.y, 160);
                    people.Settle(s);
                    if (s.state == StaticPeople.State.placed) { spot = s; break; }
                }
                Assert.NotNull(spot, "a person settled");
                people.Maintain(spot.x, spot.y);
                Assert.IsNull(spot.mesh, "no mesh while the ground under it is still coming");
                string box = $"{spot.x - 4:R} {spot.y - 4:R} {spot.x + 4:R} {spot.y + 4:R}";
                Assert.Contains(box, asked, "asked about a 4 m box round it (TS)");
                ready = true;
                people.Maintain(spot.x, spot.y);
                Assert.NotNull(spot.mesh, "built once it is real");
                ready = false;
                people.Maintain(spot.x, spot.y);
                Assert.NotNull(spot.mesh, "a built person stays");
            }
            finally { people.Destroy(); }
        }

        [Test]
        public void RidingIntoAPersonStops()
        {
            var pack = Vail();
            var ground = new DemGround(pack);
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            var feed = new ColliderFeed();
            var people = new StaticPeople(pack, ground, feed);
            try
            {
                StaticPeople.Spot spot = null;
                foreach (var s in people.spots)
                {
                    LoadTiles(pack, s.plan.x, s.plan.y, 160);
                    people.Settle(s);
                    if (s.state == StaticPeople.State.placed) { spot = s; break; }
                }
                Assert.NotNull(spot, "a person settled");
                people.Maintain(spot.x, spot.y);
                int verts = spot.mesh != null ? spot.mesh.GetComponent<UnityEngine.MeshFilter>().sharedMesh.vertexCount : 0;
                TestContext.WriteLine($"{spot.plan.id} ({spot.plan.kind}) at ({spot.x:F1}, {spot.y:F1}), " +
                    $"{spot.slope * 180 / Math.PI:F1} deg, {verts} vertices");
                var fails = new List<string>();
                if (!(spot.mesh != null && verts > 1000)) fails.Add($"settled and baked: {verts} vertices in one mesh");
                var hit = Ride(feed.Collider, spot, 0);
                if (!(hit.crashed > 0 && hit.past < 0))
                    fails.Add($"riding into it stops the rider like any obstacle: crashed {hit.crashed:F2}, stopped " +
                        $"{hit.past:F2} m from it");
                var clear = Ride(feed.Collider, spot, 15);
                if (!(clear.crashed == 0 && clear.past >= 10))
                    fails.Add($"15 m to the side rides on by: crashed {clear.crashed:F2}, reached {clear.past:F1} m past it");
                TestContext.WriteLine($"straight at it: crashed {hit.crashed:F2} at {hit.past:F2} m; 15 m aside: {clear.past:F1} " +
                    $"m past it");
                Assert.IsEmpty(fails, string.Join("\n", fails));
            }
            finally { people.Destroy(); }
        }

        /// <summary>
        /// peoplecheck's 15 degree test slope, laid through the settled spot along its fall line: the person's posts stand on
        /// it as they stand on the snow there, and nothing else is in the way
        /// </summary>
        sealed class FallPlane : IGround
        {
            const double Deg = 15;
            readonly double x0, y0, z0, fx, fy, t = Math.Tan(Deg * Math.PI / 180);
            public FallPlane(StaticPeople.Spot s) { x0 = s.x; y0 = s.y; z0 = s.z; fx = s.fx; fy = s.fy; }
            public double Tan => t;
            public double groundHeight(double x, double y, double z = double.NaN) => z0 - t * ((x - x0) * fx + (y - y0) * fy);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                double k = 1 / Math.Sqrt(1 + t * t);
                o[0] = t * fx * k; o[1] = t * fy * k; o[2] = k;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) { line[0] = 0; return 0; }
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        /// <summary>ride at 12 m/s down the spot's fall line from 30 m above it, `side` m across; how far past it the rider got</summary>
        static (double crashed, double past) Ride(Collider collider, StaticPeople.Spot s, double side)
        {
            var g = new FallPlane(s);
            double fx = s.fx, fy = s.fy, x0 = s.x - fx * 30 + fy * side, y0 = s.y - fy * 30 - fx * side;
            var r = new Rider(g, collider);
            r.Surface.Groomed = 1;
            r.Reset(x0, y0, Math.Atan2(fx, fy));
            r.Vx = fx * 12; r.Vy = fy * 12; r.Vz = -g.Tan * 12;
            r.Z = g.groundHeight(x0, y0);
            var input = new Sim.Input();
            double crashed = 0, t = 0;
            double Past() => (r.X - s.x) * fx + (r.Y - s.y) * fy;
            while (Past() < 10 && t < 6) { r.Update(1 / 120.0, input); crashed = Math.Max(crashed, r.Crashed); t += 1 / 120.0; }
            return (crashed, Past());
        }

        /// <summary>the fine heights, mask and mogul tiles under a square, read now (as PeoplePlanTests loads them)</summary>
        static void LoadTiles(PackReader pack, double x, double y, double r)
        {
            void Grid(GridMeta g, double size, Func<int, int, bool> load)
            {
                int tx0 = Math.Max(0, (int)Math.Floor((x - r - g.MinX) / size)), tx1 = Math.Min(g.TilesX - 1,
                    (int)Math.Floor((x + r - g.MinX) / size));
                int ty0 = Math.Max(0, (int)Math.Floor((y - r - g.MinY) / size)), ty1 = Math.Min(g.TilesY - 1,
                    (int)Math.Floor((y + r - g.MinY) / size));
                for (int ty = ty0; ty <= ty1; ty++) for (int tx = tx0; tx <= tx1; tx++) load(tx, ty);
            }
            var f = pack.Fine;
            Grid(f.Meta, f.Size, (tx, ty) => f.IsLoaded(tx, ty) || f.LoadTile(tx, ty));
            foreach (var m in new[] { pack.Mask, pack.Moguls })
                if (m != null) Grid(m.Meta, m.Size, (tx, ty) => m.Has(m.Meta.MinX + (tx + 0.5) * m.Size,
                    m.Meta.MinY + (ty + 0.5) * m.Size) || m.LoadTile(tx, ty));
        }
    }
}
