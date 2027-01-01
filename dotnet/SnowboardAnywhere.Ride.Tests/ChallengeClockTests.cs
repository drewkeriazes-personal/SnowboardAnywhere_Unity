using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>
    /// A Challenge run over its ghost's path through the shipped mode flow and clock: the same steps at any frame rate, its
    /// best ridden again from its inputs, and the path gone the moment the run is.
    /// </summary>
    public class ChallengeClockTests
    {
        static readonly int[] Fps = { 30, 60, 144, 240 };
        static readonly GhostStyle[] Styles = { GhostStyle.Fire, GhostStyle.Ice, GhostStyle.Heavenly };
        static readonly PlaneGround Hill = new PlaneGround(15);

        static readonly Course Straight = new Course
        {
            id = "c1", name = "Run", length = 300, drop = 80, checkpoints = new double[0], cum = new double[] { 0, 300 },
            points = new[] { new[] { 0, 0, Hill.groundHeight(0, 0) }, new[] { 0, 300, Hill.groundHeight(0, 300) } },
            start = new[] { 0, 0, Hill.groundHeight(0, 0) }, finish = new[] { 0, 300, Hill.groundHeight(0, 300) },
            dir = new double[] { 0, 1 },
        };

        sealed class Run
        {
            public readonly FakeHost Host = new FakeHost { Steps = true, Courses = new List<Course> { Straight } };
            public readonly RideModes Modes;
            public readonly List<string> Steps = new List<string>();
            public readonly Replay Path = new Replay();
            public readonly RunLog Log;
            readonly Input _input = new Input();

            public Rider R => Host.FakeRide.Rider;
            public TimeTrial Trial => Modes.Trial;

            /// <summary>8 m/s above the start; a Speed best that winds down the course at 24 m/s rides as the ghost: it starts
            /// some 15 m behind him, passes him in the first seconds and leaves its path ahead of him</summary>
            public Run(GhostStyle? style, bool ghost = true)
            {
                Host.FakeRide = new FakeRide(Host.Log, Hill);
                if (ghost)
                    Host.TrialSaves.setItem("ghost:test:c1:real", GameJson.Write(new Best
                    {
                        time = 25, jumpMode = JumpMode.Real, date = "2026-12-01T00:00:00.000Z",
                        samples = GhostRuns.Winding(24, 25),
                    }));
                Modes = new RideModes(Host);
                Modes.EnsureTrial().Trial.setMode(JumpMode.Real, null, style);
                Modes.Pick(Mode.trial);
                Modes.Place();
                Push();
                Log = Trial.Log = Host.FakeRide.Clock.Log = new RunLog(R);
                R.OnStep += () => Path.step(R, false);
                Host.FakeRide.Clock.Reading = _ => GhostRuns.Hands(_input, R);
                Host.FakeRide.Stepped += () => // after the trial's own handler
                    Steps.Add(string.Join(" ", new[] { (double)Trial.state, Trial.time, Age, R.X, R.Y, R.Z, R.Heading, R.Vx, R.Vy, R.Vz,
                        R.Snow.grip, R.Snow.drag0, R.Crashed }.Select(v => v.ToString("R"))));
            }

            public double Age => R.SnowPatch is GhostPatch p ? p.Steps : -1;

            public void Push()
            {
                R.Surface.Groomed = 1;
                R.Vy = 8; R.Vz = -Math.Tan(15 * Tuning.D2R) * 8;
            }

            public void Frame(double dt) => Modes.Step(dt, _input, false);

            public Run ToTheStart()
            {
                for (int i = 0; i < 600 && Trial.state != TrialState.running; i++) Frame(1.0 / 60);
                Assert.That(Trial.state, Is.EqualTo(TrialState.running), "across the line");
                return this;
            }

            /// <summary>to the finish and a second on</summary>
            public Run ToTheEnd(double fps)
            {
                bool ran = Trial.state == TrialState.running;
                int end = int.MaxValue;
                for (int i = 0; i < fps * 90 && Steps.Count < end; i++)
                {
                    Frame(1 / fps);
                    ran |= Trial.state == TrialState.running;
                    if (ran && Trial.state != TrialState.running && end == int.MaxValue) end = Steps.Count + 120;
                }
                Assert.That(end, Is.LessThan(int.MaxValue), "over the finish");
                Assert.That(Host.Cancels, Is.Empty);
                return this;
            }
        }

        static readonly Dictionary<GhostStyle, Run> At120 = new Dictionary<GhostStyle, Run>();

        [Test, Combinatorial]
        public void AChallengeRunIsTheSameAtAnyFrameRate([ValueSource(nameof(Styles))] GhostStyle style, [ValueSource(nameof(Fps))] int fps)
        {
            if (!At120.TryGetValue(style, out var want)) At120[style] = want = new Run(style).ToTheEnd(120);
            var got = new Run(style).ToTheEnd(fps);
            int n = Math.Min(want.Steps.Count, got.Steps.Count);
            Assert.That(n, Is.GreaterThan(1000));
            for (int i = 0; i < n; i++) Assert.That(got.Steps[i], Is.EqualTo(want.Steps[i]), $"{fps} fps: step {i + 1}");
        }

        [TestCaseSource(nameof(Styles))]
        public void ThePathChangesTheRide(GhostStyle style)
        {
            Run with = new Run(style).ToTheEnd(60), without = new Run(null).ToTheEnd(60);
            string Snow(string step) => string.Join(" ", step.Split(' ').Skip(10).Take(2));
            Assert.That(with.Steps.Count(s => Snow(s) != Snow(without.Steps[0])), Is.GreaterThan(120), "a second or more on the path");
            int n = Math.Min(with.Steps.Count, without.Steps.Count) - 1;
            double Y(Run r) => double.Parse(r.Steps[n].Split(' ')[4]);
            Assert.That(Math.Abs(Y(with) - Y(without)), Is.GreaterThan(0.5));
        }

        [Test, Combinatorial]
        public void ItsBestRidesAgain([ValueSource(nameof(Styles))] GhostStyle style, [Values] bool map)
        {
            var ride = new Run(style).ToTheStart();
            for (int i = 0; i < 240; i++) ride.Frame(1.0 / 60);
            if (map) for (int i = 0; i < 60; i++) ride.Modes.MapFrame(1.0 / 60);
            ride.ToTheEnd(60);
            var run = RunRecording.Read(ride.Trial.loadBest(Straight).run);
            Assert.That(run.Parts.Count, Is.EqualTo(map ? 2 : 1), "behind the map the path aged and he stood");
            Assert.That(run.Parts[0].Path.Value.Step, Is.Zero, "the path starts with the run");
            for (int again = 0; again < 2; again++)
            {
                var result = Resim.Run(run, new Rider(Hill, null), ride.Path.samples);
                TestContext.WriteLine(result);
                Assert.That(result.Compared, Is.GreaterThan(100));
                Assert.That(result.Same, result.ToString());
                Assert.That(result.Unheld, Is.False);
            }
        }

        [TestCase(null, true), TestCase(GhostStyle.Shadow, true), TestCase(GhostStyle.Ice, false)]
        public void NoAbilityOrNoGhostIsThePlainMountain(GhostStyle? style, bool ghost) =>
            Assert.That(new Run(style, ghost).ToTheStart().R.SnowPatch, Is.Null);

        // ---- the path goes with the run

        static readonly Dictionary<string, Action<Run>> Ends = new Dictionary<string, Action<Run>>
        {
            ["a restart"] = r => r.Modes.Restart(),
            ["T"] = r => r.Modes.TrialKey(),
            ["a map drop"] = r => r.Modes.DropIn(40, 40, 0, null),
            ["the replay"] = r => r.Modes.OpenReplay(),
            ["a rewind"] = r => r.Modes.LandRewind(),
            ["Speed picked"] = r => r.Trial.setMode(JumpMode.Real),
            ["quitting"] = r => r.Modes.End(),
            ["off the board, on a frame with no step"] = r => { r.R.IsOnFoot = true; r.Frame(0); },
        };
        static IEnumerable<string> EndNames => Ends.Keys;

        [TestCaseSource(nameof(EndNames))]
        public void ThePathGoesWithTheRun(string how)
        {
            var run = new Run(GhostStyle.Ice).ToTheStart();
            Assert.That(run.R.SnowPatch, Is.InstanceOf<GhostPatch>());
            Ends[how](run);
            Assert.That(run.R.SnowPatch, Is.Null);
        }

        [Test]
        public void ASecondRunHasAPathOfItsOwn()
        {
            var run = new Run(GhostStyle.Ice).ToTheStart();
            for (int i = 0; i < 60; i++) run.Frame(1.0 / 60);
            var first = run.R.SnowPatch;
            Assert.That(run.Age, Is.GreaterThan(100));
            run.Modes.Restart();
            run.Push();
            run.ToTheStart();
            Assert.That(run.R.SnowPatch, Is.Not.SameAs(first));
            Assert.That(run.Age, Is.LessThan(3));
        }

        [Test]
        public void ARewindThatDoesNotLandLeavesThePathAndItsClock()
        {
            var run = new Run(GhostStyle.Ice).ToTheStart();
            var path = run.R.SnowPatch;
            double age = run.Age, time = run.Trial.time;
            run.Modes.FrozenFrame(0.5f);
            run.Host.Lands = false;
            run.Modes.LandRewind();
            Assert.That(run.R.SnowPatch, Is.SameAs(path));
            Assert.That((run.Age, run.Trial.time), Is.EqualTo((age, time)));
        }

        /// <summary>the lift took him in the middle of a frame: that step ends the run, though he is at the finish</summary>
        [Test]
        public void OnALiftTheRunEndsBeforeItCanFinish()
        {
            var run = new Run(GhostStyle.Ice).ToTheStart();
            (run.R.X, run.R.Y) = (0, 300);
            run.Host.FakeRide.OnLift = true;
            run.Frame(1.0 / 60);
            Assert.That(run.Host.Cancels, Is.EqualTo(new[] { "On a lift" }));
            Assert.That(run.Trial.loadBest(Straight), Is.Null);
            Assert.That(run.R.SnowPatch, Is.Null);
        }
    }
}
