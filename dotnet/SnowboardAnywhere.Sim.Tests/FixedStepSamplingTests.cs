using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The replay's 20 Hz samples and Outrun's 4 Hz crumbs come off the sim's fixed step (StepSampler on Rider.OnStep), so
    /// their spacing is the same at 30, 60 and 144 fps frame steps (and 50 and 75, which split the steps unevenly). A real
    /// rider tucks down a 15 degree groomer; TS's frame timers at the same frame steps are printed for contrast.
    /// </summary>
    public class FixedStepSamplingTests
    {
        static readonly int[] Fps = { 30, 60, 144, 50, 75 };

        /// <summary>A rider tucking down a 15 degree plane for `seconds`, `onStep` after each fixed step.</summary>
        static Rider Ride(int fps, double seconds, Action<Rider> onStep, Action<Rider, double> onFrame = null)
        {
            var r = new Rider(new PlaneGround(15), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 8;
            r.OnStep += () => onStep(r);
            var inp = new Input { Tuck = true };
            double dt = 1.0 / fps;
            for (int i = 0; i < fps * seconds; i++) { r.Update(dt, inp); onFrame?.Invoke(r, dt); }
            return r;
        }

        /// <summary>TS's spacing at frame step dt: the timer starts full and is zeroed on each sample</summary>
        static double TsSpacing(double every, double dt, int samples = 50)
        {
            double acc = every, t = 0, first = double.NaN, last = 0; int n = 0;
            while (n < samples) { t += dt; acc += dt; if (acc >= every) { acc = 0; if (n++ == 0) first = t; last = t; } }
            return (last - first) / (samples - 1);
        }

        [TestCaseSource(nameof(Fps))]
        public void ReplaySamplesEvery50Ms(int fps)
        {
            var rp = new Replay();
            var poses = new Dictionary<int, double[]>();
            var r = Ride(fps, 20, q => { rp.step(q, true); poses[q.Steps] = new[] { q.X, q.Y, q.Z, q.Vy }; });
            var s = rp.samples;
            Assert.That(s.Count, Is.EqualTo((r.Steps + Replay.SAMPLE_STEPS - 1) / Replay.SAMPLE_STEPS), $"{fps} fps: the first step, then one per {Replay.SAMPLE_STEPS}");
            Assert.That(s[0].t, Is.EqualTo(Tuning.Step).Within(1e-12), $"{fps} fps: the first step records the start (TS acc = DT)");
            for (int k = 0; k < s.Count; k++)
            {
                if (k > 0) Assert.That(s[k].t - s[k - 1].t, Is.EqualTo(0.05).Within(1e-9), $"{fps} fps: sample {k} spacing");
                var p = poses[k * Replay.SAMPLE_STEPS + 1];
                Assert.That(new[] { s[k].x, s[k].y, s[k].z, s[k].vy }, Is.EqualTo(p), $"{fps} fps: sample {k} is the pose on its step");
            }
            double every = (s[s.Count - 1].t - s[0].t) / (s.Count - 1), ts = TsSpacing(0.05, 1.0 / fps);
            TestContext.WriteLine($"{fps} fps: {s.Count} samples, every {every:F4} s (TS's timer: every {ts:F4} s)");
        }

        [Test]
        public void ReplayRestartsAfterARewind()
        {
            var rp = new Replay();
            Ride(60, 2, q => rp.step(q, true));
            double at = rp.samples[10].t;
            rp.truncate(at);
            Ride(60, 1, q => rp.step(q, true));
            Assert.That(rp.samples[11].t - at, Is.EqualTo(Tuning.Step).Within(1e-9), "the first step after the rewind records (TS truncate refills its timer)");
            Assert.That(rp.samples[12].t - rp.samples[11].t, Is.EqualTo(0.05).Within(1e-9), "then 0.05 s apart");
        }

        [TestCaseSource(nameof(Fps))]
        public void OutrunCrumbsEveryQuarterSecond(int fps)
        {
            var o = new Outrun(new PlaneGround(15), new Pack.Features(), "plane", new YetiEggCheckTests.NoLifts(), null);
            o.seed = 7;
            var crumbSteps = new List<int>();
            double trail = 0;
            var cfg = new OutrunConfig { difficulty = OutrunDifficulty.normal, escape = Escape.endless };
            bool started = false;
            Ride(fps, 20, q =>
            {
                if (!started) { o.start(cfg, q); started = true; }
                o.step(q);
                if (o.trailLength != trail) { crumbSteps.Add(q.Steps); trail = o.trailLength; }
            }, (q, dt) => { o.update(dt, q, null); o.clearNews(); });
            Assert.That(crumbSteps.Count, Is.GreaterThan(40), $"{fps} fps: crumbs dropped through the head start and the chase");
            var gaps = crumbSteps.Zip(crumbSteps.Skip(1), (a, b) => b - a).ToList();
            Assert.That(gaps, Is.All.EqualTo(Outrun.CRUMB_STEPS), $"{fps} fps: each crumb 0.25 s after the last");
            double every = Outrun.CRUMB_STEPS * Tuning.Step, ts = TsSpacing(0.25, 1.0 / fps);
            TestContext.WriteLine($"{fps} fps: {crumbSteps.Count} crumbs, every {every:F4} s (TS's timer: every {ts:F4} s)");
        }
    }
}
