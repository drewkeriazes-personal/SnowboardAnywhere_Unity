using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Where the other riders go in a park (ParkRoutes, WayFinder), how the ordinary runs keep off it (ParkDetour), the flight they
    /// take (JumpFlight) and the bodies they show (ParkBody), on a plane falling to +y. No pack needed.
    /// </summary>
    public sealed class ParkRoutesTests
    {
        const double Deg = 11;

        static (ParkPlane plane, List<JumpShape> jumps) Lay(double x, params JumpSize[] sizes)
        {
            var plane = ParkPlane.Falling(Deg);
            var jumps = JumpLine.Along(plane, new[] { new[] { x, 0.0 }, new[] { x, 700.0 } }, sizes);
            Build(plane, jumps);
            return (plane, jumps);
        }

        static void Build(ParkPlane plane, IEnumerable<JumpShape> jumps)
        {
            plane.Edits ??= new TerrainEdits();
            foreach (var j in jumps) plane.Edits.Add(j);
        }

        static ParkGround Ground(ParkPlane plane, IReadOnlyList<JumpShape> jumps, IReadOnlyList<ParkPost> posts = null,
            IReadOnlyList<EdgeSpan> ropes = null)
        {
            var site = new ParkSite { Name = "Park" };
            site.Lines.Add(new ParkRow("Main", jumps));
            return new ParkGround(plane, new[] { site }, jumps.ToList<ITerrainEdit>(), posts, ropes);
        }

        static ParkRoute Only(ParkGround ground)
        {
            var routes = new ParkRoutes(ground);
            Assert.That(routes.All.Count, Is.EqualTo(1), string.Join("; ", routes.Problems));
            return routes.All[0];
        }

        [Test]
        public void ARouteGoesStraightOverEveryJumpAndRoundEachOne()
        {
            var (plane, jumps) = Lay(0, JumpSize.Small, JumpSize.Medium);
            var ground = Ground(plane, jumps);
            var route = Only(ground);
            Assert.That(route.Stops.SelectMany(s => s.Jumps), Is.EqualTo(jumps));
            foreach (var stop in route.Stops)
            {
                for (int i = 0; i < stop.Jumps.Count; i++)
                    for (double s = 0; s <= stop.Jumps[i].EndS; s++)
                    {
                        route.At(stop.Starts[i] + s, null, 0, out double x, out double y, out _, out _);
                        stop.Jumps[i].Local(x, y, out double along, out double off);
                        Assert.That(off, Is.Zero.Within(0.02));
                        Assert.That(along, Is.EqualTo(s).Within(0.02));
                    }
                for (double s = stop.At; s < stop.RoundEnd; s++)
                {
                    route.At(s, stop, 0, out double x, out double y, out _, out _);
                    Assert.That(ground.OffSnow(x, y, -0.5), Is.True, $"the way round is off the snow at {s:F0} m");
                }
            }
        }

        [Test]
        public void AWayRoundLeavesBeforeTheRunInAndBendsNoTighterThanARiderCan()
        {
            var (plane, jumps) = Lay(0, JumpSize.Large);
            var route = Only(Ground(plane, jumps));
            var stop = route.Stops[0];
            Assert.That(stop.Starts[0] - stop.At, Is.InRange(ParkDraft.Decide - WayFinder.Step, ParkDraft.Decide));
            double sharpest = 0;
            for (double s = stop.At; s < stop.RoundEnd; s++)
            {
                route.At(s - 2, stop, 0, out _, out _, out double ax, out double ay);
                route.At(s + 2, stop, 0, out _, out _, out double bx, out double by);
                sharpest = Math.Max(sharpest, Math.Abs(Math.Atan2(ax * by - ay * bx, ax * bx + ay * by)) / 4);
            }
            Assert.That(1 / sharpest, Is.GreaterThan(20), "metres of radius");
        }

        [Test]
        public void ATrunkInTheWayIsPassed()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            var clear = Only(Ground(plane, jumps)).Stops[0];
            var route = Only(Ground(plane, jumps));
            route.At((clear.At + clear.RoundEnd) / 2, clear, 0, out double tx, out double ty, out _, out _);
            var moved = Only(Ground(plane, jumps, new[] { new ParkPost(tx, ty, 0.3) }));
            var stop = moved.Stops[0];
            for (double s = stop.At; s < stop.RoundEnd; s += 0.5)
            {
                moved.At(s, stop, 0, out double x, out double y, out _, out _);
                Assert.That(Geom2D.Length(x - tx, y - ty), Is.GreaterThan(0.6));
            }
        }

        [Test]
        public void AJumpWithNoWayRoundIsOnNoRoute()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            double y = jumps[0].Y + 5;
            // ropes from its sides out past anything a rider would look at
            var walls = new[] { -33, -27, -21, -15, -9, 3, 9, 15, 21, 27 }.Select(x => new EdgeSpan(x, y, x + 6, y, true)).ToList();
            var routes = new ParkRoutes(Ground(plane, jumps, null, walls));
            Assert.That(routes.All, Is.Empty);
            Assert.That(string.Join(";", routes.Problems), Does.Contain("no way round it"));
        }

        [Test]
        public void SomethingAcrossTheTopStartsTheRouteBelowIt()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            double y = jumps[0].Y - 35;
            var free = Only(Ground(plane, jumps));
            var rope = Enumerable.Range(-5, 10).Select(i => new EdgeSpan(i * 5, y, i * 5 + 5, y, true)).ToList();
            var route = Only(Ground(plane, jumps, null, rope));
            route.At(route.Top, null, 0, out _, out double top, out _, out _);
            Assert.That(top, Is.GreaterThan(y));
            Assert.That(route.Start, Is.GreaterThan(free.Start));
        }

        /// <summary>a jump under a pipe is built for the speed out of it: ridden from a stand below the pipe it is too slow</summary>
        [Test]
        public void APipeAboveTheJumpIsRiddenThrough()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            const double length = 90;
            double top = jumps[0].Y - 40 - length;
            var shape = PipeShape.Build(PipeSpec.Sized(5, 18, length), 0, top, plane.groundHeight(0, top), 0, Deg);
            var pipe = new PipeSnow(shape, (x, y) => plane.groundHeight(x, y));
            var site = new ParkSite { Name = "Park" };
            site.Lines.Add(new ParkRow("Main", jumps));
            var route = Only(new ParkGround(plane, new[] { site }, new ITerrainEdit[] { jumps[0], pipe }));
            route.At(route.Start, null, 0, out _, out double from, out _, out _);
            Assert.That(from, Is.LessThan(top), "they wait above it");
            for (double s = route.Start; s < route.Stops[0].At; s++)
            {
                route.At(s, null, 0, out double x, out double y, out _, out _);
                if (y > top && y < top + length) Assert.That(Math.Abs(x), Is.LessThan(shape.Spec.Flat / 2), $"down its flat at {y:F0}");
            }
        }

        /// <summary>
        /// Real parks stand their jumps closer than a test line does: 3 Kings' under 30 m apart, Vail's Small Features 5 m. Each is on
        /// the route, alone where there is room to leave the line between them
        /// </summary>
        [TestCase(5)]
        [TestCase(28)]
        [TestCase(45)]
        public void JumpsCloseTogetherAreAllOnTheRoute(double gap)
        {
            var plane = ParkPlane.Falling(Deg);
            var jumps = new List<JumpShape>();
            double y = 100;
            for (int i = 0; i < 3; i++)
            {
                var jump = JumpLine.At(plane, 0, y, 0, JumpSize.Small, out _, i > 0 ? jumps[i - 1] : null);
                Assert.That(jump, Is.Not.Null);
                jumps.Add(jump);
                y += jump.EndS + gap;
            }
            Build(plane, jumps);
            var routes = new ParkRoutes(Ground(plane, jumps));
            Assert.That(routes.All.Count, Is.EqualTo(1), string.Join("; ", routes.Problems));
            Assert.That(routes.All[0].Stops.SelectMany(s => s.Jumps), Is.EqualTo(jumps));
            Assert.That(routes.All[0].Stops.All(s => s.Rideable), Is.True);
            Assert.That(routes.Problems, Is.Empty);
        }

        [Test]
        public void GroundThatIsNotInIsNotRidden()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            var holed = new Holed(plane, jumps[0].Y - 30);
            var site = new ParkSite { Name = "Park" };
            site.Lines.Add(new ParkRow("Main", jumps));
            var route = Only(new ParkGround(holed, new[] { site }, jumps.ToList<ITerrainEdit>()));
            for (double s = route.Top; s <= route.End; s++)
            {
                route.At(s, null, 0, out double x, out double y, out _, out _);
                Assert.That(holed.groundHeight(x, y), Is.Not.NaN);
            }
        }

        /// <summary>the plane with no ground above `from`</summary>
        sealed class Holed : IGround
        {
            readonly ParkPlane _g;
            readonly double _from;
            public Holed(ParkPlane g, double from) { _g = g; _from = from; }
            public double groundHeight(double x, double y, double z = double.NaN) => y < _from ? double.NaN : _g.groundHeight(x, y, z);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => _g.groundNormal(x, y, o, z);
            public double mogulAmp(double x, double y, bool render, double[] line) => _g.mogulAmp(x, y, render, line);
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        [Test]
        public void ALineEndsOnAnotherBelowIt()
        {
            var plane = ParkPlane.Falling(Deg);
            var top = JumpLine.Along(plane, new[] { new[] { 0.0, 0 }, new[] { 0.0, 200 } }, JumpSize.Small);
            var low = JumpLine.Along(plane, new[] { new[] { 6.0, 130 }, new[] { 6.0, 500 } }, JumpSize.Small);
            Build(plane, top.Concat(low));
            var site = new ParkSite { Name = "Park" };
            site.Lines.Add(new ParkRow("Top", top));
            site.Lines.Add(new ParkRow("Low", low));
            var route = Only(new ParkGround(plane, new[] { site }, top.Concat(low).ToList<ITerrainEdit>()));
            Assert.That(route.Stops.SelectMany(s => s.Jumps), Is.EqualTo(top.Concat(low)));
        }

        [Test]
        public void AParkWithOnlyRailsHasNobody()
        {
            Assert.That(ParkGround.Of(new Features(), PackParks(), Array.Empty<IReadOnlyList<JumpShape>>(), ParkPlane.Falling(Deg),
                Array.Empty<ParkSign>(), Array.Empty<ParkEdge>(), null), Is.Null);
        }

        static Game.Ride.PackParks PackParks() => Game.Ride.PackParks.Lay(new Features(), ParkPlane.Falling(Deg));

        // ---- the flight

        [TestCase(JumpSize.Small)]
        [TestCase(JumpSize.Medium)]
        [TestCase(JumpSize.Large)]
        public void AFlightAgreesWithTheJumpsOwnNumbers(JumpSize size)
        {
            var (plane, jumps) = Lay(0, size);
            var jump = jumps[0];
            var fly = jump.Fly(jump.ClearSpeed);
            Assert.That(fly.Lands(jump, 0), Is.True);
            // the jump's own band is for the flight as it is stepped, a hand's width under the arc
            Assert.That(jump.Fly(jump.LeastSpeed).DownS, Is.InRange(jump.LandingS - 0.5, jump.LandingS + 3));
            Assert.That(jump.Fly(jump.MostSpeed).DownS, Is.InRange(jump.RunOutS - 1.5, jump.RunOutS + 3));
            Assert.That(fly.After, Is.InRange(0.6 * fly.Speed, 1.2 * fly.Speed));
            jump.PointAt(fly.DownS, out double x, out double y);
            jump.PointAt(jump.LipS, out double lx, out double ly);
            Assert.That(plane.groundHeight(lx, ly) + fly.Rise(fly.Time), Is.EqualTo(plane.groundHeight(x, y)).Within(0.15),
                "he meets the snow");
            Assert.That(jump.Fly(0).Time, Is.Zero);
        }

        [Test]
        public void TheSpeedAboveGlidesToTheLipSpeed()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            double above = jumps[0].SpeedAbove(jumps[0].ClearSpeed, 25, plane);
            Assert.That(above, Is.GreaterThan(0));
            Assert.That(jumps[0].LipFrom(-25, above, plane), Is.EqualTo(jumps[0].ClearSpeed).Within(0.1));
        }

        // ---- the runs' own riders

        static RunFeature Run(ParkPlane plane, double x, double y0, double y1) => new RunFeature
        {
            Name = "Eldorado", Difficulty = "easy",
            Points = Enumerable.Range(0, 21).Select(i => y0 + (y1 - y0) * i / 20)
                .Select(y => new[] { x, y, plane.groundHeight(x, y) }).ToArray(),
        };

        static void StaysOff(ParkPlane plane, CrowdLines lines, ParkGround ground)
        {
            foreach (var line in lines.Lines)
                for (double s = 0; s <= line.Length; s += 2)
                    foreach (double turn in new[] { -10.0, 0, 10 })
                    {
                        line.Bend(s, out double x, out double y, out double tx, out double ty);
                        double off = line.Held(s, turn);
                        Assert.That(ground.OffSnow(x + ty * off, y - tx * off), Is.True, $"at {s:F0} m, {off:F1} m off its line");
                    }
        }

        [Test]
        public void ARunOverAJumpGoesRoundIt()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium, JumpSize.Medium);
            var ground = Ground(plane, jumps);
            var features = new Features();
            features.Runs.Add(Run(plane, 2, -300, 700));
            var lines = new CrowdLines(features, ground);
            Assert.That(lines.Lines.Count, Is.EqualTo(1), "in one piece");
            Assert.That(lines.Lines[0].Length, Is.GreaterThan(980));
            StaysOff(plane, lines, ground);
        }

        [Test]
        public void ARunWithNoWayPastIsCutAboveThePark()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            double y = jumps[0].Y;
            var posts = Enumerable.Range(-60, 121).Select(i => new ParkPost(i * 0.5, y + 4, 0.3)).ToList();
            var ground = Ground(plane, jumps, posts);
            var features = new Features();
            features.Runs.Add(Run(plane, 0, -300, 700));
            var lines = new CrowdLines(features, ground);
            Assert.That(lines.Lines.Count, Is.EqualTo(2), "above it and below it");
            StaysOff(plane, lines, ground);
        }

        [Test]
        public void ARunAwayFromAParkIsLeftAlone()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium);
            var features = new Features();
            features.Runs.Add(Run(plane, 200, -300, 700));
            var with = new CrowdLines(features, Ground(plane, jumps)).Lines[0];
            var without = new CrowdLines(features).Lines[0];
            for (double s = 0; s < without.Length; s += 25)
            {
                with.At(s, out double x, out double y, out _, out _);
                without.At(s, out double ox, out double oy, out _, out _);
                Assert.That((x, y, with.Held(s, 12)), Is.EqualTo((ox, oy, 12.0)));
            }
        }

        [Test]
        public void OrdinaryRidersNeverRideAJump()
        {
            var (plane, jumps) = Lay(0, JumpSize.Medium, JumpSize.Medium);
            var features = new Features();
            features.Runs.Add(Run(plane, 0, -300, 700));
            var crowd = new Crowd(features, plane, null, 5, Ground(plane, jumps)) { Enabled = true };
            var player = new Rider(plane, null) { X = 60, Y = jumps[0].Y };
            int seen = 0;
            for (int i = 0; i < 30 * 600; i++)
            {
                crowd.Step(1.0 / 30, player, 0, 1, true);
                foreach (var g in crowd.Riders)
                {
                    if (g.Park != null) continue;
                    seen++;
                    Assert.That(plane.Edits.At(g.X, g.Y), Is.LessThan(0.4), $"{g.State} at ({g.X:F1}, {g.Y:F1})");
                }
            }
            Assert.That(seen, Is.GreaterThan(1000));
        }

        // ---- the body

        [Test]
        public void TheBodyFoldsOpensGrabsAndLands()
        {
            const double none = double.PositiveInfinity, whole = 1.6;
            static ParkBody In(double t, ParkTrickKind kind, ParkAir air, int spin = 0, int flip = 0) =>
                ParkBody.InAir(t, whole, new ParkTrick(kind, air, spin, flip));
            Assert.That(ParkBody.OnSnow(none, 100).ToString(), Is.EqualTo("Ride"));
            Assert.That(ParkBody.OnSnow(0, 100).ToString(), Is.EqualTo("Crouch"));
            Assert.That(In(0, ParkTrickKind.Straight, ParkAir.Open).ToString(), Is.EqualTo("Crouch"), "off the lip as he was on it");
            Assert.That(In(0.7, ParkTrickKind.Straight, ParkAir.Open).ToString(), Is.EqualTo("Air"));
            Assert.That(In(0.8, ParkTrickKind.Grab, ParkAir.Melon).ToString(), Is.EqualTo("Melon"));
            Assert.That(In(whole, ParkTrickKind.Grab, ParkAir.Melon).ToString(), Is.EqualTo("Land"));
            Assert.That(In(0.7, ParkTrickKind.Straight, ParkAir.Tucked).ToString(), Is.Not.EqualTo("Air"), "still half folded");
            Assert.That(In(0.7, ParkTrickKind.Flip, ParkAir.Balled, 0, -360).ToString(), Is.EqualTo("Crouch"), "folded right up, upside down");
            Assert.That(In(0.7, ParkTrickKind.Full, ParkAir.Left, -360).ToString(), Is.EqualTo("Left"));
            Assert.That(ParkBody.OnSnow(0, 100, -360).ToString(), Is.EqualTo("WindLeft"), "wound up for it on the lip");
            Assert.That(In(0, ParkTrickKind.Full, ParkAir.Melon, -360).ToString(), Is.EqualTo("WindLeft"));
            Assert.That(ParkBody.OnSnow(none, 0).ToString(), Is.EqualTo("Land"), "down as he came down");
        }

        [Test]
        public void EveryBodyIsBakedAhead()
        {
            const double none = double.PositiveInfinity;
            var all = ParkBody.All().ToHashSet();
            var rng = new Rng(4);
            for (int i = 0; i < 3000; i++)
            {
                double whole = 0.6 + 1.6 * rng.next();
                var trick = ParkTrick.Pick(ParkFlair.Draw(rng), 1, whole, JumpSize.Large, 1, default, default, rng);
                var ready = ParkBody.Through(trick.Air, trick.Spin);
                Assert.That(all.IsSupersetOf(ready), Is.True);
                for (double t = 0; t <= whole; t += 0.02)
                {
                    var on = new[] { ParkBody.InAir(t, whole, trick), ParkBody.OnSnow(t, 100, trick.Spin), ParkBody.OnSnow(none, t) };
                    foreach (var body in on)
                        if (body.ToString() != "Ride") Assert.That(ready, Does.Contain(body), $"{trick.Kind} {trick.Air} {trick.Spin}");
                }
            }
        }
    }
}
