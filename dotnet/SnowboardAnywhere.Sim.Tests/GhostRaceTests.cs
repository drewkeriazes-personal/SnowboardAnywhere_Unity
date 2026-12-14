using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The live race against the time trial's ghost, through the trial itself: a best saved for a 400 m straight course
    /// rides as the ghost at 10 m/s from the start gate's edge, and a scripted rider leaves the gate and rides at the
    /// speeds each test sets. GhostRace reads the running trial after each update, as TrialWorld does.
    /// </summary>
    public class GhostRaceTests
    {
        const double Fps = 60, GateEdge = 15;

        static Course Straight()
        {
            var g = new PlaneGround(15);
            double[] a = { 0, 0, g.groundHeight(0, 0) }, b = { 0, 400, g.groundHeight(0, 400) };
            return new Course
            {
                id = "straight", name = "Straight", points = new[] { a, b }, cum = new double[] { 0, 400 }, length = 400,
                    drop = a[2] - b[2],
                checkpoints = new double[] { 150, 300 }, start = a, finish = b, dir = new double[] { 0, 1 },
            };
        }

        /// <summary>a best whose ghost rides from the gate's edge at `speed` for `seconds`, sampled every `dt` s</summary>
        static string BestJson(double speed, double seconds, double dt = 0.1, Func<int, double, double> y = null)
        {
            string N(double v) => JsonOut.num(v);
            int n = (int)Math.Round(seconds / dt);
            var samples = Enumerable.Range(0, n + 1).Select(k =>
            {
                double t = k * dt, py = y?.Invoke(k, t) ?? GateEdge + speed * t;
                return JsonOut.obj(("t", N(t)), ("x", "0"), ("y", N(py)), ("z", "0"),
                    ("h", "0"), ("lg", "0"), ("e", "0"), ("f", "1"));
            });
            return JsonOut.obj(("time", N(seconds)), ("splits", "[]"), ("samples", JsonOut.arr(samples)),
                ("date", JsonOut.str("2026-12-14T00:00:00.000Z")), ("jumpMode", JsonOut.str("real")));
        }

        sealed class Race
        {
            public readonly TimeTrial Trial;
            public readonly GhostRace Ghost = new GhostRace();
            public readonly Rider Rider = new Rider(new PlaneGround(15), null);
            public readonly List<GhostPass> Passes = new List<GhostPass>();
            public readonly MemorySaveStore Store = new MemorySaveStore();

            public Race(string best)
            {
                if (best != null) Store.setItem("ghost:plane:straight:real", best);
                Trial = new TimeTrial("plane", new List<Course> { Straight() }, Store);
                Start();
            }

            /// <summary>into the start gate and out of it</summary>
            public void Start()
            {
                Rider.OnGround = true;
                Rider.X = 0;
                Rider.Y = -5;
                Frame(1 / Fps);
                Assert.AreEqual(TrialState.armed, Trial.state, "armed in the start gate");
                // out of the 14 m gate: the run starts at the gate's edge
                Rider.Y = GateEdge;
                Frame(1 / Fps);
                Assert.AreEqual(TrialState.running, Trial.state, "out of the gate the run starts");
            }

            public void Frame(double dt)
            {
                Trial.update(Rider, dt, false);
                Ghost.Update(Trial, dt);
                if (Ghost.Pass != GhostPass.None) Passes.Add(Ghost.Pass);
            }

            /// <summary>ride `seconds` at `speed` m/s down the course</summary>
            public void Ride(double seconds, double speed)
            {
                for (int i = 0; i < Math.Round(seconds * Fps); i++)
                {
                    Rider.Y += speed / Fps;
                    Frame(1 / Fps);
                }
            }
        }

        [Test]
        public void AheadAndBehind()
        {
            var slow = new Race(BestJson(10, 30));
            slow.Ride(5, 8);
            Assert.True(slow.Ghost.Live);
            Assert.That(slow.Ghost.DistanceGap, Is.EqualTo(10).Within(0.3), "the ghost 10 m up the course");
            Assert.That(slow.Ghost.TimeGap, Is.EqualTo(1).Within(0.05), "the ghost passed this point 1 s ago");
            Assert.That(slow.Ghost.GhostSpeed, Is.EqualTo(10).Within(1e-6), "its speed");
            Assert.AreEqual(GapTrend.Opening, slow.Ghost.Trend, "slower than the ghost: the gap opens");

            var fast = new Race(BestJson(10, 30));
            fast.Ride(5, 12);
            Assert.That(fast.Ghost.DistanceGap, Is.EqualTo(-10).Within(0.3), "the ghost 10 m behind");
            Assert.That(fast.Ghost.TimeGap, Is.LessThan(-0.7), "ahead on time");
            Assert.AreEqual(GapTrend.Opening, fast.Ghost.Trend, "a growing lead opens too");
        }

        [Test]
        public void ClosingWhileCatchingUp()
        {
            var race = new Race(BestJson(10, 30));
            race.Ride(5, 6);
            race.Ride(2, 14);
            Assert.That(race.Ghost.TimeGap, Is.GreaterThan(0), "still behind");
            Assert.AreEqual(GapTrend.Closing, race.Ghost.Trend, "faster than the ghost: the gap closes");
        }

        [Test]
        public void GhostFinished()
        {
            var race = new Race(BestJson(10, 20));
            race.Ride(25, 6);
            Assert.True(race.Ghost.Live && race.Ghost.GhostFinished, "the ghost stands at its end");
            Assert.AreEqual(0, race.Ghost.GhostSpeed, "and has no speed");
            Assert.That(race.Ghost.DistanceGap, Is.EqualTo(GateEdge + 200 - race.Trial.along).Within(0.3), "the gap to where it stopped");
            Assert.That(race.Ghost.TimeGap, Is.EqualTo(25 - (race.Trial.along - GateEdge) / 10).Within(0.1), "time gap at your distance");
        }

        [Test]
        public void NoGhost()
        {
            var none = new Race(null);
            none.Ride(1, 10);
            Assert.False(none.Ghost.Live, "no best: no race");
            var one = new Race(BestJson(10, 0));
            one.Ride(1, 10);
            Assert.False(one.Ghost.Live, "one sample does not ride as a ghost");
        }

        [Test]
        public void PassesOnceEachWay()
        {
            var race = new Race(BestJson(10, 40));
            race.Ride(4, 8);
            Assert.IsEmpty(race.Passes, "behind from the start: no pass");
            race.Ride(4, 16);
            Assert.AreEqual(new[] { GhostPass.YouPassed }, race.Passes.ToArray(), "you go past once");
            race.Ride(6, 4);
            Assert.AreEqual(new[] { GhostPass.YouPassed, GhostPass.GhostPassed }, race.Passes.ToArray(), "then it goes past once");
        }

        [Test]
        public void LevelRidingNeverFlickers()
        {
            var race = new Race(BestJson(10, 30));
            for (int i = 0; i < 10; i++) { race.Ride(0.5, 11.5); race.Ride(0.5, 8.5); }
            Assert.That(Math.Abs(race.Ghost.DistanceGap), Is.LessThan(GhostRace.PassMargin), "within the margin all along");
            Assert.IsEmpty(race.Passes, "no pass while level");
        }

        [Test]
        public void OldGhostSpacing()
        {
            var race = new Race(BestJson(10, 30, 0.117));
            race.Ride(5, 10);
            Assert.That(race.Ghost.DistanceGap, Is.EqualTo(0).Within(0.3), "interpolated on each sample's own time");
            Assert.That(race.Ghost.TimeGap, Is.EqualTo(0).Within(0.05));
        }

        [Test]
        public void ProjectionNeverRunsBack()
        {
            // the ghost's samples 40 to 45 project 30 m back up the course (a hairpin's other leg)
            var race = new Race(BestJson(10, 30, 0.1, (k, t) => GateEdge + 10 * t - (k >= 40 && k < 45 ? 30 : 0)));
            race.Ride(4.2, 10);
            Assert.That(race.Ghost.DistanceGap, Is.GreaterThan(-3.5), "held at its furthest, not 30 m back");
            race.Ride(1, 10);
            Assert.That(race.Ghost.DistanceGap, Is.EqualTo(0).Within(0.5), "back on its line after the jump");
            Assert.IsEmpty(race.Passes, "the jump is no pass");
        }

        [Test]
        public void RiderProjectionJumpNoPass()
        {
            var race = new Race(BestJson(10, 30));
            race.Ride(4, 9);
            double gap = race.Ghost.DistanceGap;
            race.Rider.Y -= 30; // the rider's nearest point jumps back up the course
            race.Frame(1 / Fps);
            Assert.That(race.Ghost.DistanceGap, Is.EqualTo(gap).Within(0.5), "the jump frame keeps the furthest point reached");
            race.Rider.Y += 30;
            race.Frame(1 / Fps);
            Assert.IsEmpty(race.Passes, "no pass");
            Assert.That(race.Ghost.DistanceGap, Is.EqualTo(gap).Within(0.5), "the gap held");
            Assert.AreEqual(GapTrend.Opening, race.Ghost.Trend, "no trend flip");
        }

        [Test]
        public void NaNSampleIsNotLive()
        {
            var race = new Race(BestJson(10, 30));
            race.Trial.best.samples[30].x = double.NaN; // no save holds a NaN (JSON has none), but a bad pose must not draw
            race.Ride(3.05, 10);
            Assert.False(race.Ghost.Live, "a pose with no position: no numbers this frame");
            race.Ride(0.5, 10);
            Assert.True(race.Ghost.Live, "past it the race goes on");
        }

        [Test]
        public void FrozenTimeNoPass()
        {
            var race = new Race(BestJson(10, 30));
            race.Ride(4, 8);
            double gap = race.Ghost.TimeGap;
            for (int i = 0; i < 120; i++) race.Ghost.Update(race.Trial, 1 / Fps); // a replay holds the trial
            Assert.AreEqual(gap, race.Ghost.TimeGap, "the same gap");
            Assert.IsEmpty(race.Passes);
        }

        [Test]
        public void CancelledRunAndTheNextBest()
        {
            var race = new Race(BestJson(10, 30));
            race.Ride(2, 10);
            race.Trial.cancel("Moved");
            race.Frame(1 / Fps);
            Assert.False(race.Ghost.Live, "a cancelled run ends the race");

            // a new best saved for the course: the next run races it, from a fresh start
            race.Store.setItem("ghost:plane:straight:real", BestJson(20, 15));
            race.Start();
            race.Ride(2, 10);
            Assert.True(race.Ghost.Live);
            Assert.That(race.Ghost.DistanceGap, Is.EqualTo(20).Within(0.5), "the new ghost's line, from the new run's start");
        }
    }
}
