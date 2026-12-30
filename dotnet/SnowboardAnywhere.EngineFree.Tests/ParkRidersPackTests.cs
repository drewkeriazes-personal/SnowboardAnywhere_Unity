using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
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
        /// <summary>nobody loses more speed than this from one frame to the next but at a landing (m/s)</summary>
        const double MostLost = 3;

        sealed class Tally
        {
            public readonly Dictionary<ParkChoice, int> Did = new Dictionary<ParkChoice, int>();
            public readonly HashSet<JumpShape> Ridden = new HashSet<JumpShape>();
            public readonly Dictionary<JumpShape, List<double>> Speeds = new Dictionary<JumpShape, List<double>>();
            /// <summary>how far past the knuckle each comes down (m)</summary>
            public readonly List<double> Depths = new List<double>();
            /// <summary>the least room between a flipping rider's head and the snow (m)</summary>
            public double Head = double.PositiveInfinity;
            public readonly List<(JumpSize size, double time, ParkTrickKind kind)> Tricks =
                new List<(JumpSize size, double time, ParkTrickKind kind)>();
            /// <summary>what went wrong, who did it and where</summary>
            public readonly List<string> Notes = new List<string>();
            public int In, Out, Stops, Built, Seen, Halts, Overlaps, Appeared;
            public int Of(ParkChoice c) => Did.TryGetValue(c, out int n) ? n : 0;
            public double Share => 100.0 * Of(ParkChoice.Ride) / Math.Max(1, Did.Values.Sum());
            /// <summary>how far apart the riders' speeds off a lip are: the mean over the jumps of each one's standard deviation</summary>
            public double Spread => Speeds.Count == 0 ? 0 : Speeds.Values.Average(Deviation);
            public static double Deviation(List<double> v)
            {
                if (v.Count == 0) return 0;
                double mean = v.Average();
                return Math.Sqrt(v.Average(x => (x - mean) * (x - mean)));
            }
            public void Note(string what, CrowdRider g, bool parked) => Notes.Add(string.Format(CultureInfo.InvariantCulture,
                "{0}: rider {1}, {2}, {3} at ({4:F0}, {5:F0}), {6:F0} m down line {7}", what, g.Id,
                g.Park != null ? "in the park" : parked ? "out of the park" : "of the runs", g.State, g.X, g.Y, g.S, g.Line.Run));
        }

        /// <summary>where the player stands to watch, and which way he looks</summary>
        enum Spot { Beside, Below }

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
            var clock = Stopwatch.StartNew();
            var routes = new ParkRoutes(parks);
            double planned = clock.Elapsed.TotalMilliseconds;

            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}: {1} routes, planned in {2:F0} ms", slug,
                routes.All.Count, planned));
            TestContext.WriteLine("route | jumps | taken | choice | slow | fast | blocked | no speed | landed in | landed out"
                + " | stops | on built snow | from | seen a minute | ridden % | lip spread m/s | halts | overlaps | appeared"
                + " | past the knuckle m | its spread");
            var all = new List<Tally>();
            for (int r = 0; r < routes.All.Count; r++)
            {
                var route = routes.All[r];
                foreach (Spot spot in Enum.GetValues(typeof(Spot)))
                {
                    var tally = Watch(pack.Features, session, parks, r, spot);
                    all.Add(tally);
                    TestContext.WriteLine(string.Join(" | ", new object[]
                    {
                        route.Name, route.Stops.Sum(s => s.Jumps.Count), tally.Of(ParkChoice.Ride), tally.Of(ParkChoice.Choice),
                        tally.Of(ParkChoice.Slow), tally.Of(ParkChoice.Fast), tally.Of(ParkChoice.Blocked), tally.Of(ParkChoice.NoSpeed),
                        tally.In, tally.Out, tally.Stops, tally.Built, spot, Math.Round(tally.Seen / Minutes, 1), Math.Round(tally.Share),
                        Math.Round(tally.Spread, 2), tally.Halts, tally.Overlaps, tally.Appeared,
                        Math.Round(tally.Depths.DefaultIfEmpty().Average(), 1), Math.Round(Tally.Deviation(tally.Depths), 1),
                    }.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
                    foreach (var note in tally.Notes.Take(10)) TestContext.WriteLine("    " + note);
                }
                foreach (var s in route.Stops)
                    TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "    jump {0}{1}: {2:F0} m from the start, decides {3:F0} m above, {4:F1} to {5:F1} m/s there, "
                        + "{6:F1} to {7:F1} at the lip, lands from {8:F1} m past the knuckle",
                        s.First + 1, s.Jumps.Count > 1 ? $" to {s.First + s.Jumps.Count}" : "",
                        s.Starts[0] - route.Start, s.Starts[0] - s.At,
                        s.Least, s.Most, s.LeastLip, s.MostLip, s.Jumps[0].LandingS - s.Jumps[0].KnuckleS));
            }
            var ridden = all.SelectMany(t => t.Ridden).ToHashSet();
            var never = (from site in parks.Sites from line in site.Lines from i in Enumerable.Range(0, line.Jumps.Count)
                where !ridden.Contains(line.Jumps[i]) select $"{slug}: {site.Name} / {line.Name} {i + 1}").ToList();
            foreach (var n in never)
                TestContext.WriteLine("ridden by nobody: " + n);
            foreach (var p in routes.Problems) TestContext.WriteLine("left out: " + p);
            foreach (var size in all.SelectMany(t => t.Tricks).GroupBy(t => t.size).OrderBy(g => g.Key))
                TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture, "tricks, {0}: {1} jumps of {2:F2} to {3:F2} s | {4}", size.Key,
                    size.Count(), size.Min(t => t.time), size.Max(t => t.time),
                    string.Join(" | ", size.GroupBy(t => t.kind).OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Count()}"))));

            double head = all.Min(t => t.Head);
            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture, "flips: heads {0:F2} m or more off the snow",
                head));

            Assert.That(routes.All, Is.Not.Empty, "a pack with jumps has routes");
            Assert.Multiple(() =>
            {
                Assert.That(never, Is.Empty, "every jump is ridden by somebody");
                Assert.That(all.Sum(t => t.Out), Is.Zero, "everybody lands on a landing");
                Assert.That(head, Is.GreaterThan(0.3), "nobody flips on to his head");
                Assert.That(all.Sum(t => t.Stops), Is.Zero, "nobody stops on a run-in, a jump or a landing");
                Assert.That(all.Sum(t => t.Built), Is.Zero, "the runs' own riders keep off what is built");
                Assert.That(all.Sum(t => t.Halts), Is.Zero, "nobody stops dead");
                Assert.That(all.Sum(t => t.Overlaps), Is.Zero, "nobody stands in another at a line's end");
                Assert.That(all.Sum(t => t.Appeared), Is.Zero, "nobody appears in sight");
            });
        }

        /// <summary>
        /// one route watched with nobody in the way: from beside its first jump looking across at it, or from beside its landing
        /// looking up at the queue
        /// </summary>
        static Tally Watch(Features features, RideSession session, ParkGround parks, int which, Spot spot)
        {
            const double clear = 15; // from the landing's edge: out of the way of those who go round as well
            var tally = new Tally();
            var crowd = new Crowd(features, session.Ground, session.Colliders.Collider, 5, parks)
            { Enabled = true, Density = CrowdDensity.Busy };
            var route = crowd.Park.Routes.All[which];
            crowd.Park.Passed += p =>
            {
                if (p.Route != route) return;
                tally.Did[p.Choice] = tally.Of(p.Choice) + 1;
                if (p.Choice != ParkChoice.Ride) return;
                var jump = p.Stop.Jumps[p.Jump];
                tally.Ridden.Add(jump);
                if (!tally.Speeds.TryGetValue(jump, out var speeds)) tally.Speeds[jump] = speeds = new List<double>();
                speeds.Add(p.Who.Park.Flight.Speed);
                tally.Depths.Add(p.DownS - jump.KnuckleS);
                tally.Tricks.Add((jump.Size, p.Who.Park.Flight.Time, p.Trick.Kind));
                if (p.DownS >= jump.LandingS && p.DownS <= jump.RunOutS) tally.In++; else tally.Out++;
            };
            var first = route.Stops[0].Jumps[0];
            double aside = first.Spec.LandingWidth / 2 + clear;
            first.Point(spot == Spot.Beside ? 0 : first.RunOutS, spot == Spot.Beside ? 40 : aside, out double x, out double y);
            session.Surround(x, y);
            var player = new Rider(session.Ground, null) { X = x, Y = y, Z = session.Ground.groundHeight(x, y) };
            first.PointAt(0, out double tx, out double ty);
            if (spot == Spot.Below) route.At(route.Start, null, 0, out tx, out ty, out _, out _);
            double fx = tx - x, fy = ty - y, l = Geom2D.Length(fx, fy);
            fx /= l; fy /= l;

            var still = new HashSet<int>();
            var parked = new HashSet<int>();
            var over = new HashSet<int>();
            var seen = new HashSet<int>();
            var known = new HashSet<int>();
            var was = new Dictionary<int, (double v, bool air)>();
            var pairs = new HashSet<(int, int)>();
            for (int i = 0; i < Minutes * 60 * Fps; i++)
            {
                crowd.Step(1 / Fps, player, fx, fy, true);
                foreach (var g in crowd.Riders)
                {
                    if (g.Speed < 0.5 && !parks.Quiet(g.X, g.Y) && g.State != CrowdState.Wait && still.Add(g.Id))
                    {
                        tally.Stops++;
                        tally.Note("stops", g, parked.Contains(g.Id));
                    }
                    if (g.Park != null) parked.Add(g.Id);
                    else if (!parks.OffSnow(g.X, g.Y, -0.8) && over.Add(g.Id))
                    {
                        tally.Built++;
                        tally.Note("on built snow", g, parked.Contains(g.Id));
                    }
                    bool fresh = known.Add(g.Id);
                    if ((fresh || i % 10 == 0) && !seen.Contains(g.Id) && Sees(session.Ground, player, fx, fy, g))
                    {
                        seen.Add(g.Id);
                        if (fresh && i > 0) { tally.Appeared++; tally.Note("appears", g, false); }
                    }
                    if (g.Flipped != 0) tally.Head = Math.Min(tally.Head, HeadRoom(session.Ground, g));
                    double v = Geom2D.Length(g.Vx, g.Vy);
                    bool air = g.State == CrowdState.Air;
                    if (was.TryGetValue(g.Id, out var before) && !before.air && !air && before.v - v > MostLost)
                    {
                        // Crowd.Bump has always halved the speed of anybody who rides into the player: that much, there, is no stop
                        double away = Geom2D.Length(g.X - player.X, g.Y - player.Y);
                        bool bumped = away < Crowd.ContactM + 0.5 && v > before.v / 2 - 0.5;
                        if (!bumped) tally.Halts++;
                        string what = bumped ? "rides into the player" : "stops dead";
                        tally.Note($"{what}, {away:F2} m from him, {before.v:F1} to {v:F1} m/s", g, parked.Contains(g.Id));
                    }
                    was[g.Id] = (v, air);
                    if (g.State != CrowdState.Stand) continue;
                    foreach (var o in crowd.Riders)
                        if (o.Id < g.Id && o.State == CrowdState.Stand && Geom2D.Length(o.X - g.X, o.Y - g.Y) < 0.8
                            && pairs.Add((o.Id, g.Id))) { tally.Overlaps++; tally.Note("stands in another", g, parked.Contains(g.Id)); }
                }
            }
            tally.Seen = seen.Count;
            return tally;
        }

        /// <summary>from a flipping rider's helmet to the snow: folded he is 1.3 m tall and turns about 0.6 m up (CrowdView)</summary>
        static double HeadRoom(IGround ground, CrowdRider g)
        {
            const double middle = 0.6, tall = 1.3;
            double a = g.Flipped * Math.PI / 180, up = middle + (tall - middle) * Math.Cos(a), on = (tall - middle) * Math.Sin(a);
            // the way he goes, along his own snow's slope
            double fall = -(g.Nx * g.Hx + g.Ny * g.Hy) / g.Nz, l = Math.Sqrt(1 + fall * fall);
            double x = g.X + g.Nx * up + g.Hx * on / l, y = g.Y + g.Ny * up + g.Hy * on / l, z = g.Z + g.Nz * up + fall * on / l;
            return z - ground.groundHeight(x, y);
        }

        /// <summary>the player looking along (fx, fy) has the rider in his view, with no hill between them</summary>
        static bool Sees(IGround ground, Rider player, double fx, double fy, CrowdRider g)
        {
            const double eye = 2, head = 1.7, turn = 10; // his turns swing him this far off the place he was put at
            double dx = g.X - player.X, dy = g.Y - player.Y, d = Geom2D.Length(dx, dy);
            double cone = Crowd.ViewHalfDeg * Math.PI / 180 - Math.Atan2(turn, d);
            if (d > Crowd.HideR - turn || (d > 1 && (dx * fx + dy * fy) / d < Math.Cos(cone))) return false;
            double from = player.Z + eye, to = ground.groundHeight(g.X, g.Y) + head;
            for (double s = 3; s < d - 3; s += 3)
                if (ground.groundHeight(player.X + dx * s / d, player.Y + dy * s / d) > from + (to - from) * s / d) return false;
            return true;
        }
    }
}
