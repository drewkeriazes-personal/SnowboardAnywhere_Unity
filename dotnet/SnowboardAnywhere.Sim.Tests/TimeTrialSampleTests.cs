using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-27's done-when, BUG-187 (SnowboardAnywhere#893): the time trial's ghost samples are 0.1 s apart whatever the frame
    /// rate. A real rider tucks down a 15 degree groomer through a 400 m course at 30, 60 and 144 fps frame steps (and 50 and 75, which split the 12 steps unevenly), with
    /// TimeTrial.step on Rider.OnStep: every sample after the start sits exactly 12 fixed steps after the last, at the
    /// rider's pose on that step. TS's timer at the same frame steps is printed for contrast. An old ghost (8.6 Hz, saved
    /// before bests were per mode) still migrates, loads and plays.
    /// </summary>
    public class TimeTrialSampleTests
    {
        static Course straight(double deg)
        {
            var g = new PlaneGround(deg);
            double[] a = { 0, 0, g.groundHeight(0, 0) }, b = { 0, 400, g.groundHeight(0, 400) };
            return new Course { id = "straight", name = "Straight", points = new[] { a, b }, cum = new double[] { 0, 400 }, length = 400, drop = a[2] - b[2], checkpoints = new double[] { 150, 300 }, start = a, finish = b, dir = new double[] { 0, 1 } };
        }

        /// <summary>TS TimeTrial.ts's spacing at frame step dt: sampleAcc starts at SAMPLE_DT and is zeroed on each sample</summary>
        static double tsSpacing(double dt, int samples = 50)
        {
            double acc = 0.1, t = 0, first = double.NaN, last = 0; int n = 0;
            while (n < samples) { t += dt; acc += dt; if (acc >= 0.1) { acc = 0; if (n++ == 0) first = t; last = t; } }
            return (last - first) / (samples - 1);
        }

        sealed class Run { public Best best; public int startStep; public Dictionary<int, double[]> poses = new Dictionary<int, double[]>(); public double finish; }

        static Run ride(int fps, MemorySaveStore store = null, JumpMode mode = JumpMode.Real, Action<TimeTrial> during = null)
        {
            var c = straight(15);
            var trial = new TimeTrial("plane", new List<Course> { c }, store ?? new MemorySaveStore()) { mode = mode };
            var r = new Rider(new PlaneGround(15), null);
            r.Surface.Groomed = 1;
            r.Reset(0, -10, 0);
            r.Vy = 8;
            var run = new Run();
            var inp = new Input { Tuck = true };
            r.OnStep += () => { trial.step(r, true); run.poses[r.Steps] = new[] { r.X, r.Y, r.Z }; };
            trial.onEvent = e =>
            {
                if (e.kind == TrialEventKind.start) run.startStep = r.Steps;
                if (e.kind == TrialEventKind.finish) { run.best = e.best; run.finish = e.time; }
            };
            double dt = 1.0 / fps;
            for (int i = 0; i < fps * 120 && run.best == null; i++)
            {
                r.Update(dt, inp);
                trial.update(r, dt, true);
                if (trial.state == TrialState.running) during?.Invoke(trial);
            }
            Assert.That(run.best, Is.Not.Null, $"{fps} fps: finished the course");
            return run;
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(50)]
        [TestCase(75)]
        public void SamplesEveryTenthOfASecond(int fps)
        {
            var run = ride(fps);
            var s = run.best.samples;
            Assert.That(s[0].t, Is.EqualTo(0), "the start pose");
            for (int k = 1; k < s.Length; k++)
            {
                Assert.That(s[k].t - s[k - 1].t, Is.EqualTo(0.1).Within(1e-9), $"{fps} fps: sample {k} spacing");
                var p = run.poses[run.startStep + k * TimeTrial.SAMPLE_STEPS];
                Assert.That(new[] { s[k].x, s[k].y, s[k].z }, Is.EqualTo(p.Select(v => Math.Round(v, 2, MidpointRounding.AwayFromZero))).Within(1e-9), $"{fps} fps: sample {k} is the pose 12 steps on");
            }
            // one sample per 0.1 s of the run, the last within a step of the finish
            Assert.That(s.Length - 1, Is.EqualTo((int)Math.Floor((run.finish + Tuning.Step) / 0.1)).Within(1), "sample count");
            TestContext.WriteLine($"{fps} fps: {s.Length} samples over {run.finish:F2} s, every {(s[s.Length - 1].t - s[0].t) / (s.Length - 1):F4} s (TS's timer at this frame step: every {tsSpacing(1.0 / fps):F4} s)");
        }

        [Test]
        public void TsTimerDependsOnFrameRate()
        {
            // the quirk the port fixes: 6 frames of 1/60 s sum to just under 0.1, so a sample takes 7. (BUG-187 says 4 frames
            // at 30 fps too, but three 1/30 s frames sum to exactly 0.1 in doubles, so 30 fps happens to sample on time.)
            Assert.That(tsSpacing(1.0 / 60), Is.EqualTo(7.0 / 60).Within(1e-9));
            Assert.That(tsSpacing(1.0 / 30), Is.EqualTo(3.0 / 30).Within(1e-9));
            Assert.That(tsSpacing(1.0 / 144), Is.EqualTo(15.0 / 144).Within(1e-9));
        }

        [Test]
        public void OldGhostStillPlays()
        {
            // a TS best from before BUG-055 (no jumpMode, dated before FEAT-311: Arcade) with 60 fps spacing (7 frames)
            var store = new MemorySaveStore();
            var old = Enumerable.Range(0, 400).Select(k => $"{{\"t\":{Math.Round(k * 7 / 60.0, 2).ToString(System.Globalization.CultureInfo.InvariantCulture)},\"x\":0,\"y\":{k * 2},\"z\":0,\"h\":0,\"lg\":0,\"e\":0,\"f\":1}}");
            store.setItem("ghost:plane:straight", $"{{\"time\":99,\"splits\":[40,80],\"samples\":[{string.Join(",", old)}],\"date\":\"2026-11-01T10:00:00.000Z\"}}");
            GhostSample mid = null;
            var run = ride(60, store, JumpMode.Arcade, t => { if (mid == null && t.time >= 1) mid = t.ghostAt(1.0); });
            Assert.That(store.getItem("ghost:plane:straight"), Is.Null, "the old key moved");
            // t 0.93 (y 16) and 1.05 (y 18): 1.0 is 7/12 of the way
            Assert.That(mid, Is.Not.Null, "the old ghost plays");
            Assert.That(mid.y, Is.EqualTo(16 + 2 * (1.0 - 0.93) / (1.05 - 0.93)).Within(1e-9), "interpolated on its own t");
            Assert.That(run.best.time, Is.LessThan(99), "and the new run beats it");
            var saved = new TimeTrial("plane", new List<Course> { straight(15) }, store).loadBest(straight(15), JumpMode.Arcade);
            Assert.That(saved.time, Is.EqualTo(run.best.time), "saved under the arcade key");
            Assert.That(saved.samples.Length, Is.EqualTo(run.best.samples.Length), "with its samples");
        }

        /// <summary>a best rides as a ghost with two samples to interpolate between, as ghostAt needs</summary>
        [Test]
        public void GhostNeedsTwoSamples()
        {
            GhostSample[] n(int k) => Enumerable.Range(0, k).Select(i => new GhostSample { t = i / 10.0 }).ToArray();
            Assert.False(new Best { samples = null }.hasGhost, "no samples");
            Assert.False(new Best { samples = n(1) }.hasGhost, "one sample");
            Assert.True(new Best { samples = n(2) }.hasGhost, "two");
            var trial = new TimeTrial("plane", new List<Course>(), null)
            {
                state = TrialState.running, best = new Best { samples = n(1) },
            };
            Assert.Null(trial.ghostAt(0), "one sample draws no ghost");
            trial.best = new Best { samples = n(2) };
            Assert.NotNull(trial.ghostAt(0.05), "two do");
        }
    }
}
