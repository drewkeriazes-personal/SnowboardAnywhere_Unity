using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The replay's samples are 0.05 s apart and Outrun's crumbs 0.25 s apart whatever the frame rate. A real
    /// rider tucks down a 15 degree plane at 30, 60 and 144 fps frame steps (and 50 and 75, which split the steps unevenly),
    /// with Replay.step and Outrun.step on Rider.OnStep: every sample sits exactly SAMPLE_STEPS (CRUMB_STEPS) fixed steps
    /// after the last, at the rider's pose on that step. TS's timers at the same frame steps are printed for contrast.
    /// </summary>
    public class StepSampleTests
    {
        sealed class Ride
        {
            public readonly Rider r = new Rider(new PlaneGround(15), null);
            public readonly Dictionary<int, double[]> poses = new Dictionary<int, double[]>();

            /// <summary><paramref name="onStep"/>: the recorder's step hook, then the pose on each step is kept</summary>
            public Ride(Action<Rider> onStep)
            {
                r.Surface.Groomed = 1;
                r.Reset(0, -10, 0);
                r.Vy = 8;
                r.OnStep = () => { onStep(r); poses[r.Steps] = new[] { r.X, r.Y, r.Z }; };
            }

            public void Frames(int fps, double secs, Action after = null)
            {
                var inp = new Input { Tuck = true };
                for (int i = 0; i < fps * secs; i++) { r.Update(1.0 / fps, inp); after?.Invoke(); }
            }
        }

        static double[] at(ReplaySample s) => new[] { s.x, s.y, s.z };

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(50)]
        [TestCase(75)]
        public void ReplaySamplesEveryTwentiethOfASecond(int fps)
        {
            var rp = new Replay();
            var ride = new Ride(r => rp.step(r, true));
            ride.Frames(fps, 10);
            var s = rp.samples;
            // the first step is a sample, then every SAMPLE_STEPS steps
            for (int k = 0; k < s.Count; k++)
            {
                int step = 1 + k * Replay.SAMPLE_STEPS;
                Assert.That(s[k].t, Is.EqualTo(step * Tuning.Step).Within(1e-9), $"{fps} fps: sample {k} time");
                Assert.That(at(s[k]), Is.EqualTo(ride.poses[step]), $"{fps} fps: sample {k} is the pose on step {step}");
            }
            Assert.That(s.Count, Is.EqualTo((ride.r.Steps - 1) / Replay.SAMPLE_STEPS + 1), "one sample per 0.05 s ridden");
            // rewound: the run carries on from there, sampling on the next step
            double back = s[100].t + 0.02;
            rp.truncate(back);
            int from = ride.r.Steps;
            ride.Frames(fps, 1);
            Assert.That(s[101].t, Is.EqualTo(back + Tuning.Step).Within(1e-9), $"{fps} fps: the first sample after a rewind");
            Assert.That(at(s[101]), Is.EqualTo(ride.poses[from + 1]));
            for (int k = 102; k < s.Count; k++)
                Assert.That(s[k].t - s[k - 1].t, Is.EqualTo(0.05).Within(1e-9), $"{fps} fps: sample {k} spacing");
            double ts = TimeTrialSampleTests.tsSpacing(1.0 / fps, 0.05);
            TestContext.WriteLine($"{fps} fps: {s.Count} samples, every 0.05 s (TS's timer at this frame step: every {ts:F4} s)");
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(50)]
        [TestCase(75)]
        public void CrumbsEveryQuarterSecond(int fps)
        {
            var o = new Outrun(new PlaneGround(15), new Features(), "plane", new YetiEggCheckTests.NoLifts(), null) { seed = 7 };
            var ride = new Ride(o.step);
            o.start(new OutrunConfig { escape = Escape.endless }, ride.r);
            int from = -1; // the step the head start began after: crumbs count from there
            ride.Frames(fps, 15, () =>
            {
                o.update(1.0 / fps, ride.r, null);
                if (from < 0 && o.phase == OutrunPhase.headstart) from = ride.r.Steps;
            });
            Assert.That(o.phase, Is.EqualTo(OutrunPhase.chase), $"{fps} fps: the chase is on");
            var c = o.crumbs;
            Assert.That(c.Count, Is.EqualTo((ride.r.Steps - from) / Outrun.CRUMB_STEPS + 1),
                $"{fps} fps: the start crumb, then one per 0.25 s");
            for (int k = 1; k < c.Count; k++)
            {
                var p = ride.poses[from + k * Outrun.CRUMB_STEPS];
                Assert.That(new[] { c[k].x, c[k].y, c[k].z }, Is.EqualTo(p), $"{fps} fps: crumb {k}");
            }
            double ts = TimeTrialSampleTests.tsSpacing(1.0 / fps, 0.25);
            TestContext.WriteLine($"{fps} fps: {c.Count} crumbs, every 0.25 s (TS's timer at this frame step: every {ts:F4} s)");
        }
    }
}
