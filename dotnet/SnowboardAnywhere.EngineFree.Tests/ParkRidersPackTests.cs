using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The other riders in the parks as the packs ship them: every route watched for some minutes, one table a pack. The columns stay
    /// as they are, so two builds can be held side by side. A pack that is not here is skipped; one that is and has jumps must
    /// have routes.
    /// </summary>
    public sealed class ParkRidersPackTests
    {
        const double Minutes = 6, Fps = 30;

        sealed class Tally
        {
            public readonly Dictionary<ParkChoice, int> Did = new Dictionary<ParkChoice, int>();
            public int In, Out, Stops;
            public int Of(ParkChoice c) => Did.TryGetValue(c, out int n) ? n : 0;
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("park-city-mountain")]
        [TestCase("keystone")]
        [TestCase("deer-valley")]
        [TestCase("synth")]
        public void TheParksRideWell(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug)); // ignores the test when the pack is not here
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            var laid = PackParks.Lay(pack.Features, session.Ground);
            foreach (var j in laid.Jumps) session.Surround(j.X, j.Y);
            session.Ground.edits = laid.Ridden();
            if (laid.Jumps.Count == 0) Assert.Ignore($"the {slug} pack has no jumps in it");
            var edges = pack.Features.Parks.Parks
                .Select(p => ParkEdge.Plan(p, pack.Features, laid.Jumps, laid.Jibs, laid.PipeSnows)).Where(e => e != null).ToList();
            var signs = ParkSignPlan.Plan(laid.JumpLines, laid.Jibs, laid.PipeSnows, edges, out _);
            var parks = ParkGround.Of(pack.Features, laid, laid.JumpLines, session.Ground, signs, edges, session.Trees);
            var routes = new ParkRoutes(parks);

            TestContext.WriteLine($"{slug}: {routes.All.Count} routes");
            TestContext.WriteLine("route | jumps | taken | choice | slow | fast | blocked | no speed | landed in | landed out"
                + " | stops | on built snow");
            int on = 0, outside = 0, stopped = 0;
            foreach (var route in routes.All)
            {
                var tally = Watch(pack.Features, session, parks, laid, route.Name, out int built);
                on += built; outside += tally.Out; stopped += tally.Stops;
                TestContext.WriteLine(string.Join(" | ", new object[]
                {
                    route.Name, route.Stops.Sum(s => s.Jumps.Count), tally.Of(ParkChoice.Ride), tally.Of(ParkChoice.Choice),
                    tally.Of(ParkChoice.Slow), tally.Of(ParkChoice.Fast), tally.Of(ParkChoice.Blocked), tally.Of(ParkChoice.NoSpeed),
                    tally.In, tally.Out, tally.Stops, built,
                }.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
                foreach (var s in route.Stops)
                    TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "    jump {0}{1}: {2:F0} m from the start, decides {3:F0} m above, {4:F1} to {5:F1} m/s there, "
                        + "{6:F1} to {7:F1} at the lip",
                        s.First + 1, s.Jumps.Count > 1 ? $" to {s.First + s.Jumps.Count}" : "",
                        s.Starts[0] - route.Start, s.Starts[0] - s.At,
                        s.Least, s.Most, s.LeastLip, s.MostLip));
            }
            foreach (var p in routes.Problems) TestContext.WriteLine("left out: " + p);

            Assert.That(routes.All, Is.Not.Empty, "a pack with jumps has routes");
            Assert.That(outside, Is.Zero, "everybody lands on a landing");
            Assert.That(stopped, Is.Zero, "nobody stops on a run-in, a jump or a landing");
            Assert.That(on, Is.Zero, "the runs' own riders keep off what is built");
        }

        /// <summary>one route watched from beside its first jump, with nobody in the way</summary>
        static Tally Watch(Features features, RideSession session, ParkGround parks, PackParks laid, string name, out int built)
        {
            var tally = new Tally();
            built = 0;
            var crowd = new Crowd(features, session.Ground, session.Colliders.Collider, 5, parks)
            { Enabled = true, Density = CrowdDensity.Busy };
            var route = crowd.Park.Routes.All.First(r => r.Name == name);
            crowd.Park.Passed += p =>
            {
                if (p.Route != route) return;
                tally.Did[p.Choice] = tally.Of(p.Choice) + 1;
                if (p.Choice != ParkChoice.Ride) return;
                var jump = p.Stop.Jumps[p.Jump];
                if (p.DownS >= jump.LandingS && p.DownS <= jump.RunOutS) tally.In++; else tally.Out++;
            };
            var first = route.Stops[0].Jumps[0];
            first.Point(0, 40, out double x, out double y);
            session.Surround(x, y);
            var player = new Rider(session.Ground, null) { X = x, Y = y, Z = session.Ground.groundHeight(x, y) };
            var still = new HashSet<int>();
            var over = new HashSet<int>();
            for (int i = 0; i < Minutes * 60 * Fps; i++)
            {
                crowd.Step(1 / Fps, player, 0, 0, true);
                foreach (var g in crowd.Riders)
                {
                    if (g.Speed < 0.5 && !parks.Quiet(g.X, g.Y) && g.State != CrowdState.Wait && still.Add(g.Id)) tally.Stops++;
                    if (g.Park == null && !parks.OffSnow(g.X, g.Y, -0.8) && over.Add(g.Id)) built++;
                }
            }
            return tally;
        }
    }
}
