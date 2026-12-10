using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The rider's quality events (turn end, landing, fall) on exact planes, and the run summary's falls, mean speed and
    /// carve share built from them.
    /// </summary>
    public class RiderEventsTests
    {
        sealed class Log
        {
            public readonly List<TurnEnd> Turns = new List<TurnEnd>();
            public readonly List<Landing> Landings = new List<Landing>();
            public readonly List<FallCause> Falls = new List<FallCause>();
            /// <summary>edge sign changes seen step by step (a zero edge keeps the last sign)</summary>
            public int EdgeChanges;
            double _sign;

            public Log(Rider r)
            {
                r.TurnEnded += Turns.Add; r.Landed += Landings.Add; r.Fell += Falls.Add;
            }

            public void Watch(Rider r)
            {
                double s = Math.Sign(r.Edge);
                if (s == 0) return;
                if (_sign != 0 && s != _sign) EdgeChanges++;
                _sign = s;
            }
        }

        /// <summary>Linked turns: the steer swaps side every `half` s for `secs` s, one Update per physics step.</summary>
        static Log Slalom(Rider r, double steer, double half, double secs, Action<Rider> eachStep = null)
        {
            var log = new Log(r);
            var inp = input();
            double side = 1;
            int steps = (int)Math.Round(secs / DT), every = (int)Math.Round(half / DT);
            for (int i = 0; i < steps; i++)
            {
                if (i > 0 && i % every == 0) side = -side;
                inp.Steer = side * steer;
                r.Update(DT, inp);
                log.Watch(r);
                eachStep?.Invoke(r);
            }
            return log;
        }

        static string Describe(IEnumerable<TurnEnd> turns) =>
            string.Join("; ", turns.Select(t => $"{f(t.Duration)} s carve {f(t.Carve)} edge {f(t.EdgePeak, 0)} deg {f(t.Speed, 1)} m/s"));

        [Test]
        public void CarvedTurnsEndOncePerEdgeChangeWithCarveNearOne()
        {
            var log = Slalom(carveStart(15, 15), 0.4, 1.0, 6);
            TestContext.WriteLine(Describe(log.Turns));
            check("one turn end per edge sign change", log.Turns.Count == log.EdgeChanges && log.EdgeChanges >= 5,
                $"{log.Turns.Count} turns, {log.EdgeChanges} edge changes");
            check("each carved turn is carve near 1", log.Turns.All(t => t.Carve > 0.95), Describe(log.Turns));
            check("each turn is about a second at speed, on its edge",
                log.Turns.All(t => t.Duration > 0.9 && t.Duration < 1.2 && t.Speed > 14 && t.EdgePeak > 20), "");
            check("no falls, no landings, regular stance, no powder or moguls",
                log.Falls.Count == 0 && log.Landings.Count == 0 && log.Turns.All(t => !t.Switch && t.Powder == 0 && t.Moguls == 0), "");
        }

        [Test]
        public void SkiddedTurnsHaveCarveNearZero()
        {
            // morning ice high on the mountain: full steer asks the edge for more than it holds
            var r = carveStart(30, 20);
            r.Surface.Groomed = 0;
            r.SnowWorld.hour = 7; r.SnowWorld.day = SnowDay.spring; r.SnowWorld.zLow = -3000; r.SnowWorld.zHigh = -2000;
            var log = Slalom(r, 1, 0.6, 3);
            TestContext.WriteLine(Describe(log.Turns));
            check("one turn end per edge sign change", log.Turns.Count == log.EdgeChanges && log.EdgeChanges >= 4,
                $"{log.Turns.Count} turns, {log.EdgeChanges} edge changes");
            check("each skidded turn is carve near 0", log.Turns.All(t => t.Carve < 0.15), Describe(log.Turns));
        }

        [Test]
        public void ATurnCutShortByACrashIsDropped()
        {
            var r = carveStart(15, 15);
            var log = Slalom(r, 0.4, 1.0, 2.5);
            int before = log.Turns.Count;
            r.Crash(1.3);
            var inp = input();
            for (int i = 0; i < 600 && r.Crashed > 0; i++) r.Update(DT, inp);
            inp.Steer = -inp.Steer;
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            check("the turn under way at the crash never ends", log.Turns.Count == before, $"{before} then {log.Turns.Count}");
            check("the crash is one fall", log.Falls.SequenceEqual(new[] { FallCause.Crash }), string.Join(", ", log.Falls));
        }

        [Test]
        public void SlamLandingLogsACrashFallAndLanding()
        {
            var r = carveStart(0, 8);
            var log = new Log(r);
            r.OnGround = false; r.Z += 2; r.Flip = Math.PI; // landing upside down
            var inp = input();
            for (int i = 0; i < 240 && log.Landings.Count == 0; i++) r.Update(DT, inp);
            check("one landing, judged a crash", log.Landings.Count == 1 && log.Landings[0].Quality == LandingQuality.Crash,
                string.Join(", ", log.Landings.Select(l => l.Quality)));
            check("the landing carries the flip in degrees", Math.Abs(log.Landings[0].Flip - 180) < 1, f(log.Landings[0].Flip));
            check("one fall, a crash", log.Falls.SequenceEqual(new[] { FallCause.Crash }), string.Join(", ", log.Falls));
        }

        [Test]
        public void WashoutLogsAWashoutFall()
        {
            var r = carveStart(25, 20);
            var log = new Log(r);
            var inp = input(); inp.Steer = 1; inp.Squat = true;
            for (int i = 0; i < 360 && r.Crashed <= 0; i++) r.Update(DT, inp);
            check("one fall, a washout", log.Falls.SequenceEqual(new[] { FallCause.Washout }), string.Join(", ", log.Falls));
        }

        [Test]
        public void EdgeCatchLogsACatchFall()
        {
            // side-slipping down 30 deg across the hill, rolled onto the downhill edge (the fall check's slam)
            var r = new Rider(RideGround.Incline(30), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, Math.PI / 2);
            r.Vy = 4; r.Vz = -Math.Tan(30 * D) * r.Vy;
            var log = new Log(r);
            var inp = input(); inp.Steer = -1;
            for (int i = 0; i < 120 && r.Crashed <= 0; i++) r.Update(DT, inp);
            check("one fall, an edge catch", log.Falls.SequenceEqual(new[] { FallCause.Catch }), string.Join(", ", log.Falls));
        }

        [Test]
        public void CleanJumpLogsACleanLanding()
        {
            var r = carveStart(0, 8);
            var log = new Log(r);
            var inp = input();
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            inp.JumpHeld = true;
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            inp.JumpHeld = false; inp.JumpReleased = true;
            r.Update(DT, inp);
            for (int i = 0; i < 240 && !r.OnGround; i++) r.Update(DT, inp);
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            check("one landing, judged clean", log.Landings.Count == 1 && log.Landings[0].Quality == LandingQuality.Clean,
                string.Join(", ", log.Landings.Select(l => l.Quality)));
            var l0 = log.Landings[0];
            check("its air time, no spin, flip or grab", l0.AirTime > 0.2 && l0.Spin == 0 && Math.Abs(l0.Flip) < 5 && !l0.Grab,
                $"{f(l0.AirTime)} s, spin {f(l0.Spin)}, flip {f(l0.Flip)}");
            check("no fall", log.Falls.Count == 0, string.Join(", ", log.Falls));
        }

        [Test]
        public void RunSummaryCountsFallsMeanSpeedAndCarve()
        {
            var stats = new RunStats(new Features(), new MemorySaveStore());
            RunSummary summary = null;
            stats.onRunEnd = s => summary = s;
            var r = carveStart(15, 15);
            r.TurnEnded += stats.addTurn; r.Fell += stats.addFall;
            var counted = new List<TurnEnd>();
            r.TurnEnded += t => { if (stats.active) counted.Add(t); };
            Slalom(r, 0.4, 1.0, 12, rider => stats.update(DT, rider, false));
            r.Crash(1.3);
            var inp = input();
            for (int i = 0; i < 120; i++) { r.Update(DT, inp); stats.update(DT, r, false); }
            Assert.That(stats.active, "the run is still on");
            double time = stats.time, distance = stats.distance;
            stats.end();
            Assert.That(summary, Is.Not.Null, "the run counted (60 m down)");
            double carve = counted.Sum(t => t.Carve * t.Duration) / counted.Sum(t => t.Duration);
            TestContext.WriteLine($"{counted.Count} turns, falls {summary.falls}, {f(summary.avgSpeed, 1)} m/s, carve {f(summary.carve)}");
            Assert.That(summary.falls, Is.EqualTo(1), "falls");
            Assert.That(summary.avgSpeed, Is.EqualTo(distance / time).Within(1e-9), "mean speed");
            Assert.That(counted.Count, Is.GreaterThan(5), "turns");
            Assert.That(summary.carve, Is.EqualTo(carve).Within(1e-9), "time-weighted carve");
            Assert.That(summary.carve, Is.GreaterThan(0.95), "a carved run");
        }
    }
}
