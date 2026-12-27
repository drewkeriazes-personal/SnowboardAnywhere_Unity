using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The rules of TS peoplecheck.mjs on Vail, with its labels and limits: the plan's per-run counts, nobody on a lift or at
    /// a station, on a park run or at the start, about 1 in 10 pairs dead centre, the same plan twice; slowsigncheck's last
    /// rule (no person within SIGN_CLEAR of a sign); a settled person stopping a rider riding straight at it while one 15 m
    /// to the side rides on, on peoplecheck's 15 degree slope laid through the spot; and when a settled person is shown,
    /// re-seated and dropped. Not here: the ?people= modes and hiding people (not in the Unity game: StaticPeople's
    /// summary), and the bake itself (Unity's PeopleCheckTests). Needs packs/vail (SBA_PACKS).
    /// </summary>
    public sealed class PeopleCheckTests
    {
        static readonly System.Text.RegularExpressions.Regex Park = new System.Text.RegularExpressions.Regex(
            @"terrain park|half ?pipe|superpipe|\bjumps?\b|kicker|\bjibs?\b|\brails?\b|boarder ?cross|skier ?cross",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.ECMAScript);

        static PackReader Vail() => PackReader.Load(Repo.PackDir("vail"));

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

        /// <summary>Vail with every set but the fine heights loaded, and its people planned on `feed`</summary>
        static StaticPeople People(out PackReader pack, ColliderFeed feed)
        {
            pack = Vail();
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            return new StaticPeople(pack, new DemGround(pack), feed, PeopleMode.Planned);
        }

        /// <summary>the first spot in plan order that settles on the tiles round it</summary>
        static StaticPeople.Spot FirstPlaced(StaticPeople people, PackReader pack)
        {
            foreach (var s in people.spots)
            {
                PeoplePlanTests.LoadTiles(pack, s.plan.x, s.plan.y, 160);
                people.Settle(s);
                if (s.state == StaticPeople.State.placed) return s;
            }
            Assert.Fail("no person settled");
            return null;
        }

        /// <summary>
        /// a settled person's first mesh waits for the drawn terrain round its spot; once built it stays; Destroy takes it
        /// all out
        /// </summary>
        [Test]
        public void APersonWaitsForTheGroundUnderIt()
        {
            var feed = new ColliderFeed();
            var people = People(out var pack, feed);
            bool ready = false;
            var asked = new List<string>();
            people.GroundReady = (x0, y0, x1, y1) => { asked.Add($"{x0:R} {y0:R} {x1:R} {y1:R}"); return ready; };
            var spot = FirstPlaced(people, pack);
            people.Maintain(spot.x, spot.y);
            Assert.IsFalse(spot.built, "not shown while the ground under it is still coming");
            string box = $"{spot.x - 4:R} {spot.y - 4:R} {spot.x + 4:R} {spot.y + 4:R}";
            Assert.Contains(box, asked, "asked about a 4 m box round it (TS)");
            ready = true;
            people.Maintain(spot.x, spot.y);
            Assert.IsTrue(spot.built, "built once it is real");
            ready = false;
            people.Maintain(spot.x, spot.y);
            Assert.IsTrue(spot.built, "a built person stays");
            Assert.That(feed.Collider.cylinderCount, Is.GreaterThan(0), "its posts are in the collider");
            people.Destroy();
            Assert.That((people.Shown, feed.Collider.cylinderCount), Is.EqualTo((0, 0)),
                "Destroy hides everyone and takes their posts out");
        }

        /// <summary>a person waits while the signs near are not placed yet, and gives up a spot where there is no room by one</summary>
        [Test]
        public void APersonKeepsClearOfTheSigns()
        {
            var people = People(out var pack, new ColliderFeed());
            bool? room = null;
            var asked = new List<(double x, double y)>();
            people.RoomAt = (x, y) => { asked.Add((x, y)); return room; };
            var spot = people.spots[0];
            PeoplePlanTests.LoadTiles(pack, spot.plan.x, spot.plan.y, 160);
            Assert.That((people.Settle(spot), spot.state), Is.EqualTo((false, StaticPeople.State.planned)), "not known yet: asks again");
            room = false;
            Assert.That((people.Settle(spot), spot.state), Is.EqualTo((true, StaticPeople.State.dropped)), "no room at any of its places");
            Assert.That(asked.Count, Is.GreaterThan(1), "every place is asked about");
        }

        /// <summary>a shown person stays out to DROP_R (650 m) and is dropped past it, and re-seats when finer terrain arrives</summary>
        [Test]
        public void APersonIsDroppedPastDropRange()
        {
            var people = People(out var pack, new ColliderFeed());
            var spot = FirstPlaced(people, pack);
            for (int i = 0; i < 5 && !spot.built; i++) people.Maintain(spot.x, spot.y);
            Assert.IsTrue(spot.built, "shown at its spot");
            spot.res = double.PositiveInfinity;
            people.Maintain(spot.x, spot.y);
            Assert.That((spot.built, spot.res), Is.EqualTo((true, pack.FinestRes(spot.x, spot.y))),
                "finer terrain re-seats and rebuilds it");
            people.Maintain(spot.x + 550, spot.y);
            Assert.IsTrue(spot.built, "kept between SHOW_R and DROP_R");
            people.Maintain(spot.x + 700, spot.y);
            Assert.IsFalse(spot.built, "dropped past DROP_R");
        }

        /// <summary>
        /// peoplecheck's rides: the first spot that settles, a rider at 12 m/s straight down its fall line from 30 m above it,
        /// and one 15 m to the side; the collider holds the people's posts only, as the TS plane does
        /// </summary>
        [Test]
        public void RidingIntoAPersonStops()
        {
            var feed = new ColliderFeed();
            var people = People(out var pack, feed);
            var spot = FirstPlaced(people, pack);
            TestContext.WriteLine($"{spot.plan.id} ({spot.plan.kind}) at ({spot.x:F1}, {spot.y:F1}), {spot.slope * 180 / Math.PI:F1} deg");
            var fails = new List<string>();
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
    }
}
