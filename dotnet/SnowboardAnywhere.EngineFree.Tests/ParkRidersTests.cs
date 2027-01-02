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
    /// The park's riders (ParkRiders) on a made-up line of jumps down an 11 degree plane falling to +y: one at a time, landing where
    /// the jumps say at any frame rate, round what they can't ride, and never in your way by surprise. No pack needed.
    /// </summary>
    public sealed partial class ParkRidersTests
    {
        const double Deg = 11;

        ParkPlane _plane;
        List<JumpShape> _jumps;
        ParkGround _parks;

        [SetUp]
        public void Lay() => Build(null, JumpSize.Medium, JumpSize.Medium);

        void Build(IReadOnlyList<ParkPost> posts, params JumpSize[] sizes)
        {
            _plane = ParkPlane.Falling(Deg);
            _jumps = JumpLine.Along(_plane, new[] { new[] { 0.0, 0 }, new[] { 0.0, 600 } }, sizes);
            Assert.That(_jumps.Count, Is.EqualTo(sizes.Length), "the plane takes them");
            var edits = new TerrainEdits();
            foreach (var j in _jumps) edits.Add(j);
            _plane.Edits = edits;
            _parks = new ParkGround(_plane, new[] { Site(_jumps) }, _jumps.ToList<ITerrainEdit>(), posts);
        }

        static ParkSite Site(IReadOnlyList<JumpShape> jumps)
        {
            var site = new ParkSite { Name = "Test park" };
            site.Lines.Add(new ParkRow("Main", jumps));
            return site;
        }

        Crowd On(uint seed = 7, params double[] runs)
        {
            var features = new Features();
            foreach (double x in runs)
                features.Runs.Add(new RunFeature
                {
                    Name = "Run " + x, Difficulty = "intermediate",
                    Points = Enumerable.Range(0, 41).Select(i => -350 + 30.0 * i)
                        .Select(y => new[] { x, y, _plane.groundHeight(x, y) }).ToArray(),
                });
            return new Crowd(features, _plane, null, seed, _parks) { Enabled = true };
        }

        Rider PlayerAt(double x, double y, double vx = 0, double vy = 0) =>
            new Rider(_plane, null) { X = x, Y = y, Z = _plane.groundHeight(x, y), Vx = vx, Vy = vy };

        /// <summary>somebody watching from the side, too far off to be in anyone's way</summary>
        Rider Watcher() => PlayerAt(40, _jumps[0].Y);

        /// <summary>`seconds` of it at `fps`; what every rider did at every jump</summary>
        static List<ParkPass> Run(Crowd crowd, Rider player, double seconds, double fps = 30, Action<double> each = null)
        {
            var passes = new List<ParkPass>();
            void Note(ParkPass p) => passes.Add(p);
            crowd.Park.Passed += Note;
            for (int i = 0; i < seconds * fps; i++)
            {
                crowd.Step(1 / fps, player, 1, 0, true);
                each?.Invoke(i / fps);
            }
            crowd.Park.Passed -= Note;
            return passes;
        }

        static bool OnJump(JumpShape j, double x, double y, double above = 20)
        {
            j.Local(x, y, out double s, out double t);
            return s > -above && s < j.EndS && Math.Abs(t) < j.Spec.LandingWidth / 2;
        }

        static CrowdRider[] Going(Crowd crowd) => crowd.Riders.Where(g => g.Park != null && g.Park.Phase > ParkPhase.Wait).ToArray();

        [Test]
        public void TheyRideTheJumpsAndLandOnTheLandings()
        {
            var passes = Run(On(), Watcher(), 240);
            var rode = passes.Where(p => p.Choice == ParkChoice.Ride).ToList();
            Assert.That(rode.Count, Is.GreaterThan(20), "a park with riders on its jumps");
            foreach (var p in rode)
            {
                var jump = p.Stop.Jumps[p.Jump];
                Assert.That(p.DownS, Is.InRange(jump.LandingS, jump.RunOutS), "down on the straight landing");
            }
            Assert.That(rode.Select(p => p.Stop.Jumps[p.Jump]).Distinct().Count(), Is.EqualTo(_jumps.Count), "every jump is ridden");
            Assert.That(rode.Count, Is.GreaterThan(passes.Count / 2), "going round is the exception");
        }

        /// <summary>dressed for it, those sent down a run to it too; and nobody made for the park matches another in it</summary>
        [Test]
        public void TheyDressForThePark()
        {
            var crowd = On();
            crowd.Density = CrowdDensity.Busy;
            int most = 0;
            Run(crowd, Watcher(), 240, 30, t =>
            {
                var there = crowd.Riders.Where(g => g.Park != null).Select(g => g.Outfit).ToList();
                Assert.That(there, Is.Unique.And.All.LessThan(Wardrobe.Park), $"{t} s");
                most = Math.Max(most, there.Count);
            });
            Assert.That(most, Is.GreaterThan(5));
            // somebody looking up at the top: nobody can appear there, so they are sent down the run past it
            int sent = 0;
            crowd = On(7, 40);
            _jumps[0].Point(_jumps[0].RunOutS, 16, out double x, out double y);
            for (int i = 0; i < 30 * 300; i++)
            {
                crowd.Step(1.0 / 30, PlayerAt(x, y), 0, -1, true);
                foreach (var g in crowd.Riders)
                {
                    if (g.Bound != null) sent++;
                    if (g.Bound != null || g.Park != null) Assert.That(g.Outfit, Is.LessThan(Wardrobe.Park), $"step {i}");
                }
            }
            Assert.That(sent, Is.GreaterThan(0), "some came down a run to it");
        }

        /// <summary>of those riding past its top, only one dressed for it turns in, in what he has on</summary>
        [Test]
        public void OnlyTheParksHalfTurnIn()
        {
            int turned = 0;
            for (uint seed = 1; seed <= 30; seed++)
            {
                var crowd = On(seed, 40);
                crowd.Density = CrowdDensity.Busy;
                _jumps[0].Point(_jumps[0].RunOutS, 16, out double x, out double y);
                var passing = new Dictionary<int, int>();
                for (int i = 0; i < 30 * 120; i++)
                {
                    foreach (var g in crowd.Riders)
                        if (g.Park == null && g.Bound == null) passing[g.Id] = g.Outfit;
                        else if (g.Bound != null) passing.Remove(g.Id);
                    crowd.Step(1.0 / 30, PlayerAt(x, y), 0, -1, true);
                    foreach (var g in crowd.Riders)
                        if (g.Park != null && passing.Remove(g.Id, out int wore))
                        {
                            turned++;
                            Assert.That(g.Outfit, Is.EqualTo(wore).And.LessThan(Wardrobe.Park), $"seed {seed}, step {i}");
                        }
                }
            }
            Assert.That(turned, Is.GreaterThan(3), "enough of them");
        }

        [Test]
        public void NobodyStopsOnARunInAJumpOrALanding()
        {
            var crowd = On();
            Run(crowd, Watcher(), 240, 30, t =>
            {
                foreach (var g in crowd.Riders)
                    if (_jumps.Any(j => OnJump(j, g.X, g.Y)))
                        Assert.That(g.Speed, Is.GreaterThan(2), $"{g.State} at {g.S:F0} m, {t:F1} s");
            });
        }

        [Test]
        public void OneAtATimeDropsIn()
        {
            var crowd = On();
            var first = _jumps[0];
            Run(crowd, Watcher(), 240, 30, _ =>
                Assert.That(Going(crowd).Count(g => OnJump(first, g.X, g.Y)), Is.LessThan(2)));
        }

        [Test]
        public void NobodyDropsInOnYou()
        {
            var crowd = On();
            var route = crowd.Park.Routes.All[0];
            route.At(route.Start + 10, null, 0, out double x, out double y, out _, out _);
            Run(crowd, PlayerAt(x, y), 60);
            Assert.That(crowd.Riders.Count(g => g.Park != null), Is.GreaterThan(0), "they are there");
            Assert.That(Going(crowd), Is.Empty, "you stand on the line");
            Assert.That(Run(crowd, PlayerAt(x + 8, y), 60).Count, Is.GreaterThan(0), "beside it you hold nobody up");
        }

        [Test]
        public void NobodyDropsInWhenYouAreAboutTo()
        {
            var crowd = On();
            var route = crowd.Park.Routes.All[0];
            route.At(route.Start, null, 0, out double x, out double y, out _, out _);
            Run(crowd, PlayerAt(x, y - 20, 0, 9), 60, 30, t =>
                Assert.That(Going(crowd).Where(g => g.S > route.Start + 3), Is.Empty, $"you come in from above, {t:F1} s"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithYouOrARiderOnTheLandingTheyGoRound(bool you)
        {
            var crowd = On(7, 90);
            _jumps[0].PointAt((_jumps[0].LandingS + _jumps[0].RunOutS) / 2, out double x, out double y);
            // on his way already when somebody stops there, which also keeps the next from dropping in; and not one who skips it anyway
            var player = Watcher();
            CrowdRider comes = null;
            for (int i = 0; i < 30 * 240 && comes == null; i++)
            {
                crowd.Step(1.0 / 30, player, 1, 0, true);
                comes = Going(crowd).FirstOrDefault(g => g.Park.Phase == ParkPhase.Snow && g.Park.Next == 0 && g.Park.Skips != 0
                    && g.S > g.Park.Route.Start + 5);
            }
            if (you) player = PlayerAt(x, y);
            else
            {
                var stands = Put(crowd, crowd.Lines.Lines[0], 300, 0);
                (stands.X, stands.Y, stands.State, stands.StandLeft) = (x, y, CrowdState.Stand, 100);
            }
            var passes = Run(crowd, player, 12).Where(p => p.Who == comes && p.Stop.Jumps.Contains(_jumps[0])).ToList();
            Assert.That(passes.Select(p => p.Choice), Is.EqualTo(new[] { ParkChoice.Blocked }));
        }

        [Test]
        public void StoppingUnderHimIsAGrazeAndNotAStop()
        {
            var crowd = On();
            var watcher = Watcher();
            CrowdRider up = null;
            for (int i = 0; i < 30 * 240 && up == null; i++)
            {
                crowd.Step(1.0 / 30, watcher, 1, 0, true);
                up = crowd.Riders.FirstOrDefault(g => g.Park?.Phase == ParkPhase.Air);
            }
            Assert.That(up, Is.Not.Null);
            var ride = up.Park;
            ride.Over.Jumps[ride.Jump].PointAt(ride.Flight.DownS + 1, out double x, out double y);
            var player = PlayerAt(x, y);
            var passes = Run(crowd, player, 3, 60, _ => { player.Vx = player.Vy = 0; });
            Assert.That(player.Crashed, Is.Zero);
            Assert.That(passes.Any(p => p.Who == up && p.Choice == ParkChoice.Ride), Is.True, "he lands all the same");
        }

        [Test]
        public void ATouchOnTheRunInDoesNotSlowHim()
        {
            var crowd = On();
            CrowdRider g = null;
            while (g == null)
            {
                crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
                g = crowd.Riders.FirstOrDefault(r => r.Park != null && r.Park.Committed && r.Park.Phase == ParkPhase.Snow);
            }
            double speed = g.Speed;
            Assert.That(Crowd.Bump(g, PlayerAt(g.X + 0.4, g.Y)), Is.True);
            Assert.That(g.Speed, Is.EqualTo(speed), "slowed there he would come down on the knuckle");
        }

        [Test]
        public void RiddenIntoHardNobodyInTheParkLiesOnALanding()
        {
            var crowd = On();
            crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
            var g = crowd.Riders.First(r => r.Park != null);
            var player = PlayerAt(g.X + 0.4, g.Y);
            (player.Vx, player.Vy) = (g.Vx - 12, g.Vy);
            Assert.That(Crowd.Bump(g, player), Is.True);
            Assert.That((g.State == CrowdState.Down, player.Crashed), Is.EqualTo((false, 0.0)), "neither, so it is fair");
            Assert.That(player.LandingShock, Is.GreaterThan(0), "but felt");
        }

        [Test]
        public void TwoLinesThatMeetOnOneJumpNeverMeetInTheAir()
        {
            _plane = ParkPlane.Falling(Deg);
            List<JumpShape> Line(double x, double y, double length) =>
                JumpLine.Along(_plane, new[] { new[] { x, y }, new[] { x, y + length } }, JumpSize.Small);
            var lines = new[] { Line(-9, 0, 200), Line(9, 0, 200), Line(0, 130, 400) };
            _jumps = lines.SelectMany(l => l).ToList();
            Assert.That(_jumps.Count, Is.EqualTo(3));
            _plane.Edits = new TerrainEdits();
            foreach (var j in _jumps) _plane.Edits.Add(j);
            var site = new ParkSite { Name = "Test park" };
            foreach (var line in lines) site.Lines.Add(new ParkRow("Line " + site.Lines.Count, line));
            _parks = new ParkGround(_plane, new[] { site }, _jumps.ToList<ITerrainEdit>());
            var crowd = On();
            crowd.Density = CrowdDensity.Busy;
            Assert.That(crowd.Park.Routes.All.Count, Is.EqualTo(2), "one down each, both onto the last");
            Run(crowd, Watcher(), 300, 30, t =>
            {
                var over = Going(crowd).Where(g => g.Park.Committed).ToList();
                for (int i = 0; i < over.Count; i++)
                    for (int k = 0; k < i; k++)
                        Assert.That(Geom2D.Length(over[i].X - over[k].X, over[i].Y - over[k].Y), Is.GreaterThan(1), $"{t:F1} s");
            });
        }

        [Test]
        public void TooSlowForItHeGoesRound()
        {
            var crowd = On();
            var passes = Run(crowd, Watcher(), 60, 30, _ =>
            {
                foreach (var g in Going(crowd)) if (!g.Park.Committed && g.Park.Phase == ParkPhase.Snow && g.Park.Next == 0) g.Speed = 3;
            });
            var first = passes.Where(p => p.Stop.First == 0).ToList();
            Assert.That(first, Is.Not.Empty);
            Assert.That(first.Select(p => p.Choice), Is.All.EqualTo(ParkChoice.Slow).Or.EqualTo(ParkChoice.Choice));
        }

        [Test]
        public void GoingRoundHeTouchesNoBuiltSnow()
        {
            var crowd = On();
            int round = 0;
            Run(crowd, Watcher(), 400, 30, _ =>
            {
                foreach (var g in Going(crowd))
                {
                    if (g.Park.Round == null) continue;
                    round++;
                    Assert.That(_plane.Edits.At(g.X, g.Y), Is.LessThan(0.4), $"at {g.S:F0} m");
                }
            });
            Assert.That(round, Is.GreaterThan(0), "one in eight goes round by choice");
        }

        /// <summary>one ride from the decision on: the same landing however often it is drawn, through a hitch at any point</summary>
        [Test]
        public void TheLandingIsTheSameAtAnyFrameRate()
        {
            double Land(double fps, double hitchAt)
            {
                var crowd = On(11);
                var watcher = Watcher();
                CrowdRider g = null;
                while (g == null)
                {
                    crowd.Step(1.0 / 30, watcher, 1, 0, true);
                    g = crowd.Riders.FirstOrDefault(r => r.Park != null && r.Park.Committed);
                }
                double down = double.NaN, t = 0;
                crowd.Park.Passed += p => { if (p.Who == g && double.IsNaN(down)) down = p.DownS; };
                while (double.IsNaN(down) && t < 20)
                {
                    double dt = hitchAt >= 0 && t >= hitchAt && t < hitchAt + 0.01 ? 0.5 : 1 / fps;
                    crowd.Step(dt, watcher, 1, 0, true);
                    t += dt;
                }
                return down;
            }
            double at = Land(30, -1);
            Assert.That(at, Is.Not.NaN);
            foreach (double fps in new[] { 60.0, 144, 500 }) Assert.That(Land(fps, -1), Is.EqualTo(at).Within(1e-6), $"{fps} fps");
            foreach (double hitch in new[] { 0, 0.5, 1, 1.5, 2, 2.5 })
                Assert.That(Land(144, hitch), Is.EqualTo(at).Within(1e-6), $"hitch at {hitch} s");
        }

        [Test]
        public void HeMovesWithoutAJump()
        {
            var crowd = On();
            var was = new Dictionary<int, (double x, double y, double z)>();
            Run(crowd, Watcher(), 180, 60, t =>
            {
                foreach (var g in crowd.Riders)
                {
                    if (was.TryGetValue(g.Id, out var p) && g.Park != null)
                        Assert.That(Geom2D.Length(g.X - p.x, g.Y - p.y, g.Z - p.z), Is.LessThan((g.Speed + 6) / 60 + 0.12),
                            $"{g.Park.Phase} at {g.S:F1} m, {t:F2} s");
                    was[g.Id] = (g.X, g.Y, g.Z);
                }
            });
        }

        [Test]
        public void InTheAirHeIsOffTheSnowInAnAirPoseAndLaysNoTrack()
        {
            var crowd = On();
            bool high = false, grab = false;
            Run(crowd, Watcher(), 240, 60, _ =>
            {
                foreach (var g in crowd.Riders)
                {
                    if (g.Park?.Phase != ParkPhase.Air) continue;
                    Assert.That(g.OnSnow, Is.False);
                    Assert.That(g.Park.Body.From, Is.Not.EqualTo(ParkPose.Ride));
                    high |= g.Z - _plane.groundHeight(g.X, g.Y) > 1;
                    g.Park.Body.Grabs(out double held);
                    grab |= held == 1;
                }
            });
            Assert.That(high, Is.True);
            if (_jumps.Any(j => j.Fly(j.ClearSpeed).Time > ParkBody.GrabS)) Assert.That(grab, Is.True, "there is time for a grab");
        }

        [Test]
        public void WaitingHeIsQuietAndLeavesNoTrack()
        {
            var crowd = On();
            crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
            var waits = crowd.Riders.Where(g => g.State == CrowdState.Wait).ToList();
            Assert.That(waits, Is.Not.Empty, "a park you have just come to has them at the top");
            foreach (var g in waits)
            {
                Assert.That(g.OnSnow, Is.False);
                Assert.That(g.Speed, Is.Zero);
                Assert.That(_parks.OffSnow(g.X, g.Y), Is.True);
            }
        }

        [Test]
        public void OffAndOnAgainInMidAirStartsAfresh()
        {
            var crowd = On();
            while (!crowd.Riders.Any(g => g.Park?.Phase == ParkPhase.Air)) crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
            crowd.Enabled = false;
            Assert.That(crowd.Riders, Is.Empty);
            crowd.Enabled = true;
            crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
            Assert.That(crowd.Riders.Count(g => g.Park != null), Is.GreaterThan(0));
            Assert.That(Run(crowd, Watcher(), 60), Is.Not.Empty);
        }

        [Test]
        public void ATeleportLeavesThemBehind()
        {
            var crowd = On();
            Run(crowd, Watcher(), 20);
            crowd.Step(1.0 / 30, PlayerAt(3000, 3000), 1, 0, true);
            Assert.That(crowd.Riders, Is.Empty);
            crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
            Assert.That(crowd.Riders.Count(g => g.Park != null), Is.GreaterThan(0), "back again, the park is full at once");
        }

        [Test]
        public void ThereAreAsManyAsTheDensitySays()
        {
            int Most(CrowdDensity density)
            {
                var crowd = On();
                crowd.Density = density;
                int most = 0;
                Run(crowd, Watcher(), 120, 10, _ => most = Math.Max(most, crowd.Riders.Count(g => g.Park != null)));
                return most;
            }
            Assert.That(Most(CrowdDensity.Few), Is.InRange(1, ParkRiders.Few));
            Assert.That(Most(CrowdDensity.Normal), Is.InRange(ParkRiders.Few + 1, ParkRiders.Normal));
            Assert.That(Most(CrowdDensity.Busy), Is.LessThanOrEqualTo(ParkRiders.Busy));
        }

        [Test]
        public void NobodyAppearsInFrontOfYou()
        {
            var crowd = On();
            var route = crowd.Park.Routes.All[0];
            route.At(route.Start - 1, null, 6, out double x, out double y, out _, out _);
            var player = PlayerAt(x, y);
            crowd.Step(1.0 / 30, player, 0, 1, true);
            var seen = crowd.Riders.Select(g => g.Id).ToHashSet();
            for (int i = 0; i < 30 * 120; i++)
            {
                crowd.Step(1.0 / 30, player, 0, 1, true);
                foreach (var g in crowd.Riders)
                    if (seen.Add(g.Id)) Assert.That(g.Y, Is.LessThan(y), "looking down the line, they come in from behind you");
            }
        }

        // ---- the queue

        /// <summary>looking up at the top all the while: nobody appears there, and there is always somebody on the way</summary>
        [Test]
        public void WatchedFromBelowTheyKeepComing()
        {
            var crowd = On(7, 40);
            _jumps[0].Point(_jumps[0].RunOutS, 16, out double x, out double y);
            var player = PlayerAt(x, y);
            crowd.Step(1.0 / 30, player, 0, -1, true);
            var known = crowd.Riders.Select(g => g.Id).ToHashSet();
            int late = 0;
            crowd.Park.Passed += _ => late++;
            for (int i = 0; i < 30 * 600; i++)
            {
                if (i == 30 * 300) late = 0;
                crowd.Step(1.0 / 30, player, 0, -1, true);
                foreach (var g in crowd.Riders)
                    if (known.Add(g.Id))
                        Assert.That(g.Y > y || Geom2D.Length(g.X - x, g.Y - y) > 290
                            || Math.Abs(g.X - x) > 2.7 * (y - g.Y), Is.True, $"{g.State} at ({g.X:F0}, {g.Y:F0})");
            }
            Assert.That(late, Is.GreaterThan(10), "in the last five minutes");
        }

        [Test]
        public void AFullCrowdLeavesTheParkItsShare()
        {
            var crowd = On(7, -90, -60, 60, 90);
            crowd.Cap = 8;
            crowd.Step(1.0 / 30, PlayerAt(0, 3000), 0, 1, true);
            for (int i = 0; i < 8; i++) crowd.Add(crowd.Lines.Lines[i % 4], 60 + 15 * i); // the hill above is full of them
            crowd.Step(1.0 / 30, Watcher(), 0, 1, true);
            int most = 0;
            Run(crowd, Watcher(), 10, 30, _ => // before any of them is down the hill and gone by himself
            {
                Assert.That(crowd.Riders.Count, Is.LessThanOrEqualTo(8));
                most = Math.Max(most, crowd.Riders.Count(g => g.Park != null));
            });
            Assert.That(most, Is.GreaterThan(3));
        }

        [Test]
        public void NobodyDropsInAheadOfSomebodyFastFromFarAbove()
        {
            var crowd = On();
            var route = crowd.Park.Routes.All[0];
            route.At(route.Start, null, 0, out double x, out double y, out _, out _);
            Run(crowd, PlayerAt(x, y - 120, 0, 22), 60);
            Assert.That(Going(crowd), Is.Empty, "he would be on the first landing with them");
            Assert.That(Run(crowd, PlayerAt(x + 60, y - 120, 0, 22), 60), Is.Not.Empty, "past the side of it he is in nobody's way");
        }

        // ---- no two alike

        [Test]
        public void EachRidesItHisOwnWay()
        {
            var crowd = On();
            var lips = new List<double>();
            var airs = new HashSet<ParkAir>();
            bool sat = false;
            crowd.Park.Passed += p => { if (p.Choice == ParkChoice.Ride && p.Stop.First == 1) lips.Add(p.Who.Park.Flight.Speed); };
            for (int i = 0; i < 30 * 600; i++)
            {
                crowd.Step(1.0 / 30, Watcher(), 1, 0, true);
                foreach (var g in crowd.Riders)
                {
                    if (g.Park?.Phase == ParkPhase.Air) airs.Add(g.Park.Trick.Air);
                    sat |= g.Park != null && g.Park.Sits;
                }
            }
            Assert.That(lips.Max() - lips.Min(), Is.GreaterThan(0.8), "m/s between the slowest and the fastest");
            Assert.That(airs.Count, Is.GreaterThan(1));
            Assert.That(sat, Is.True, "some sit down to wait");
        }
    }
}
