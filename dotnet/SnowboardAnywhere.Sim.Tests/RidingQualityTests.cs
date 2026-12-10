using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The rider's riding quality events (turn ends, landings, falls) on exact planes, and the run summary's falls,
    /// average speed and carve share built from them.
    /// </summary>
    public class RidingQualityTests
    {
        /// <summary>the edge the tests read as on a side, as the turn tracker does (degrees)</summary>
        const double SideEdge = 3;

        sealed class Log
        {
            public readonly List<TurnEnded> Turns = new List<TurnEnded>();
            public readonly List<Landing> Landings = new List<Landing>();
            public readonly List<FallReason> Falls = new List<FallReason>();
            /// <summary>"turn", "landing" and "fall" in the order raised</summary>
            public readonly List<string> Order = new List<string>();
            public int EdgeChanges;

            public Log(Rider r)
            {
                r.TurnEnded += t => { Turns.Add(t); Order.Add("turn"); };
                r.Landed += l => { Landings.Add(l); Order.Add("landing"); };
                r.Fell += why => { Falls.Add(why); Order.Add("fall"); };
            }
        }

        /// <summary>Alternate full steer every `period` s for `seconds`, counting the edge's sign changes as it goes.</summary>
        static Log Linked(Rider r, double period, double seconds, RunStats stats = null)
        {
            var log = new Log(r);
            var inp = input();
            int side = 0;
            for (double t = 0; t < seconds; t += DT)
            {
                inp.Steer = Math.Floor(t / period) % 2 == 0 ? 1 : -1;
                r.Update(DT, inp);
                stats?.update(DT, r, false);
                int s = Math.Abs(r.Edge) < SideEdge * D ? 0 : Math.Sign(r.Edge);
                if (s != 0 && side != 0 && s != side) log.EdgeChanges++;
                if (s != 0) side = s;
            }
            return log;
        }

        [Test]
        public void CarvedRunEndsOneTurnPerEdgeChange()
        {
            var log = Linked(carveStart(20, 5), 0.8, 8);
            foreach (var t in log.Turns)
                TestContext.WriteLine($"turn {f(t.Time)} s, carve {f(t.Carve)}, edge {f(t.EdgePeak, 0)} deg, {f(t.Speed, 1)} m/s");
            Assert.That(log.EdgeChanges, Is.GreaterThanOrEqualTo(8));
            Assert.That(log.Turns.Count, Is.EqualTo(log.EdgeChanges), "one turn end per edge sign change");
            foreach (var t in log.Turns)
            {
                Assert.That(t.Carve, Is.GreaterThan(0.9), "carved: next to no skidding");
                Assert.That(t.Time, Is.InRange(0.6, 1.0), "a turn lasts about the steer period");
                Assert.That(t.EdgePeak, Is.GreaterThan(25));
                Assert.That(t.Speed, Is.GreaterThan(2));
                Assert.That(t.Switch, Is.False);
                Assert.That(t.Powder, Is.EqualTo(0));
                Assert.That(t.Moguls, Is.EqualTo(0));
            }
            Assert.That(log.Falls, Is.Empty);
        }

        [Test]
        public void SkiddedRunEndsTurnsWithCarveNearZero()
        {
            // a spring morning before the sun softens it: ice, where the edge cannot hold a full steer
            var r = carveStart(15, 10);
            r.Surface.Groomed = 0;
            r.SnowWorld.day = SnowDay.spring; r.SnowWorld.hour = 7;
            var log = Linked(r, 0.6, 8);
            foreach (var t in log.Turns) TestContext.WriteLine($"turn {f(t.Time)} s, carve {f(t.Carve)}");
            Assert.That(log.Turns.Count, Is.EqualTo(log.EdgeChanges).And.GreaterThanOrEqualTo(8));
            foreach (var t in log.Turns) Assert.That(t.Carve, Is.LessThan(0.25), "skidded: the grip let go most of the turn");
        }

        [Test]
        public void StraightRunEndsNoTurn()
        {
            var r = carveStart(10, 8);
            var log = new Log(r);
            for (int i = 0; i < 600; i++) r.Update(DT, input());
            Assert.That(log.Turns, Is.Empty);
        }

        [Test]
        public void TurningRoundIsNotAnEdgeChange()
        {
            var r = carveStart(20, 8);
            var log = new Log(r);
            var inp = input(); inp.Steer = 1;
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            // sliding backwards: the step turns the rider round to ride switch, and the edge in the snow changes sign
            r.Vx = -r.Vx; r.Vy = -r.Vy;
            r.Update(DT, inp);
            Assert.That(r.Switch, Is.True);
            inp.Steer = -1; // the same edge, now on the other side of the heading
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            Assert.That(log.Turns, Is.Empty);
            inp.Steer = 1;
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            Assert.That(log.Turns.Count, Is.EqualTo(1));
            Assert.That(log.Turns[0].Switch, Is.True);
            Assert.That(log.Turns[0].Time, Is.GreaterThan(0.9), "the part ridden before turning round counts");
        }

        [Test]
        public void WashoutLogsAFallWithItsReason()
        {
            // HardCarveCheckTests' overdone hard carve: pressed from flat at 20 m/s (45 mph) on a groomer
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0); r.Vy = 20;
            var log = new Log(r);
            var inp = input(); inp.Steer = 1; inp.Squat = true;
            for (double t = 0; t < 4 && r.Crashed <= 0; t += DT) r.Update(DT, inp);
            Assert.That(log.Falls, Is.EqualTo(new[] { FallReason.Washout }));
            for (int i = 0; i < 240; i++) r.Update(DT, inp);
            Assert.That(log.Falls.Count, Is.EqualTo(1), "one fall per crash, not one per crashed step");
        }

        [Test]
        public void SlamLogsACrashLandingThenAFall()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Reset(0, 0, 0);
            r.Update(DT, input());
            r.Z = 15; r.Vy = 6; r.Vz = -18; r.OnGround = false;
            var log = new Log(r);
            for (int i = 0; i < 240 && log.Landings.Count == 0; i++) r.Update(DT, input());
            Assert.That(log.Landings.Count, Is.EqualTo(1));
            Assert.That(log.Landings[0].Quality, Is.EqualTo(LandingQuality.Crash));
            Assert.That(log.Falls, Is.EqualTo(new[] { FallReason.Crash }));
            Assert.That(log.Order, Is.EqualTo(new[] { "landing", "fall" }));
        }

        [Test]
        public void CleanJumpLogsACleanLanding()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Reset(0, 0, 0); r.Vy = 8;
            for (int i = 0; i < 120; i++) r.Update(DT, input());
            var log = new Log(r);
            for (int i = 0; i < 60; i++) r.Update(DT, new Input { JumpHeld = true });
            r.Update(DT, new Input { JumpReleased = true });
            Assert.That(r.OnGround, Is.False, "popped");
            for (int i = 0; i < 600 && !r.OnGround; i++) r.Update(DT, input());
            Assert.That(log.Landings.Count, Is.EqualTo(1));
            var l = log.Landings[0];
            TestContext.WriteLine($"air {f(l.Air)} s, spin {f(l.Spin, 0)} deg, flip {f(l.Flip, 0)} deg");
            Assert.That(l.Quality, Is.EqualTo(LandingQuality.Clean));
            Assert.That(l.Air, Is.GreaterThan(0.3));
            Assert.That(l.Spin, Is.LessThan(1));
            Assert.That(l.Flip, Is.LessThan(1));
            Assert.That(l.Grab, Is.False);
            Assert.That(log.Falls, Is.Empty);
        }

        [Test]
        public void RunSummaryCountsFallsAverageSpeedAndCarve()
        {
            // short, quick turns down a 25 degree groomer: fast enough for a real run's vertical
            var r = carveStart(25, 15);
            var stats = new RunStats(new Features(), new MemorySaveStore());
            RunSummary run = null;
            stats.onRunEnd = s => run = s;
            var log = Linked(r, 0.4, 10, stats);
            r.Crash(1.3);
            for (int i = 0; i < 60; i++) { r.Update(DT, input()); stats.update(DT, r, false); }
            stats.end();
            Assert.That(run, Is.Not.Null, "a real run: over 60 m of vertical");
            TestContext.WriteLine($"{run.falls} falls, {f(run.avgSpeed, 1)} m/s, carve {f(run.carve)} over {log.Turns.Count} turns");
            Assert.That(run.falls, Is.EqualTo(1));
            Assert.That(run.avgSpeed, Is.EqualTo(run.distance / run.time).Within(1e-9));
            double time = 0, carved = 0;
            foreach (var t in log.Turns) { time += t.Time; carved += t.Carve * t.Time; }
            Assert.That(run.carve, Is.EqualTo(carved / time).Within(1e-9), "time-weighted over the run's turns");
            Assert.That(run.carve, Is.GreaterThan(0.6));
        }
    }
}
