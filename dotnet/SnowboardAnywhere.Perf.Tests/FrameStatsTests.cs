using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;

namespace SnowboardAnywhere.Perf.Tests
{
    /// <summary>The perf run's statistics against the TS tools' own arithmetic (gpu_ab.mjs `low`, playperf.mjs `qq`).</summary>
    public sealed class FrameStatsTests
    {
        [Test]
        public void PercentilesAreTheSortedSampleAtFloorOfNTimesQ()
        {
            // 1..20 shuffled: floor(20 q) is index 10, 3, 19 and 19 (capped at the last)
            var ms = new double[] { 12, 3, 20, 7, 1, 15, 9, 18, 5, 11, 2, 14, 8, 17, 4, 19, 6, 13, 10, 16 };
            var s = FrameStats.Of(ms);
            Assert.That((s.n, s.median, s.p15, s.p95, s.p99, s.max), Is.EqualTo((20, 11.0, 4.0, 20.0, 20.0, 20.0)));
        }

        [Test]
        public void TheLowPercentileIsGpuAbsLow()
        {
            // gpu_ab.mjs: s[Math.floor(s.length * 0.15)] of the sorted burst times
            var ms = Enumerable.Range(0, 128).Select(i => 4 + (i * 37 % 128) * 0.01).ToArray();
            var sorted = ms.OrderBy(v => v).ToArray();
            Assert.That(FrameStats.Of(ms).p15, Is.EqualTo(sorted[19]));
        }

        [Test]
        public void SlowFramesAreOver33Point4Ms()
        {
            var s = FrameStats.Of(new[] { 16.6, 33.4, 33.5, 120 });
            Assert.That(s.over33, Is.EqualTo(2));
        }

        [Test]
        public void NoSamplesIsNotMeasured()
        {
            var s = FrameStats.Of(new double[0]);
            Assert.That((s.n, s.median, s.max, s.over33), Is.EqualTo((0, 0.0, 0.0, 0)));
        }

        [Test]
        public void IntervalsLeaveOutTheFirstFrame()
        {
            // the first interval spans the gap before the window opened (playperf.mjs slices it off)
            var s = FrameStats.OfIntervals(new[] { 500.0, 10, 12, 11 });
            Assert.That((s.n, s.max, s.over33), Is.EqualTo((3, 12.0, 0)));
            Assert.That(FrameStats.OfIntervals(new[] { 500.0 }).n, Is.EqualTo(0));
        }
    }
}
