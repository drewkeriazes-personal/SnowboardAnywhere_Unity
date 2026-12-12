using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>The speed lines' streaks against TS ui/SpeedLines.ts: the fade from 18 to 27 m/s, the gates, the respawn.</summary>
    public class SpeedLinesTests
    {
        const double Dt = 1 / 60.0;

        [Test]
        public void FadeInFrom18To27MetresASecond()
        {
            var l = new SpeedLines(1);
            l.Update(18, Dt, true);
            Assert.That(l.Strength, Is.EqualTo(0));
            l.Update(22.5, Dt, true);
            Assert.That(l.Strength, Is.EqualTo(0.5).Within(1e-12));
            l.Update(40, Dt, true);
            Assert.That(l.Strength, Is.EqualTo(1));
        }

        [Test]
        public void OffWhenInactiveOrDisabled()
        {
            var l = new SpeedLines(1);
            l.Update(40, Dt, false);
            Assert.That(l.Strength, Is.EqualTo(0), "free fly, a lift, on foot, the eat");
            l.Enabled = false;
            l.Update(40, Dt, true);
            Assert.That(l.Strength, Is.EqualTo(0), "the setting off, or Reduce motion");
        }

        [Test]
        public void StreaksFlyOutAndRespawnAtTheInnerRing()
        {
            var l = new SpeedLines(7);
            double before = l.StrokeOf(0, 1).R0;
            l.Update(30, Dt, true);
            Assert.That(l.StrokeOf(0, 1).R0, Is.GreaterThan(before), "outward with speed");
            for (int f = 0; f < 600; f++) l.Update(30, Dt, true);
            for (int i = 0; i < SpeedLines.Count; i++)
            {
                var s = l.StrokeOf(i, 1);
                Assert.That(s.R0, Is.InRange(0.42, 1.05), "every streak stays between the inner ring and the respawn");
            }
        }

        [Test]
        public void NoMotionWhileOff()
        {
            var l = new SpeedLines(3);
            double r = l.StrokeOf(5, 1).R0;
            l.Update(10, Dt, true);
            Assert.That(l.StrokeOf(5, 1).R0, Is.EqualTo(r), "TS returns before moving them");
        }

        [Test]
        public void StrokesFadeInFromTheInnerRingAndGrowWithStrength()
        {
            var l = new SpeedLines(2);
            l.Seed(2);
            l.Update(27, 0, true);
            var full = l.StrokeOf(0, 100);
            Assert.That(full.Alpha, Is.LessThanOrEqualTo(0.3 + 1e-12));
            Assert.That(full.Width, Is.GreaterThan(1));
            Assert.That(full.R1, Is.GreaterThan(full.R0));
        }

        [Test]
        public void TheSameSeedDrawsTheSameLines()
        {
            var a = new SpeedLines(42);
            var b = new SpeedLines(9);
            b.Seed(42);
            for (int i = 0; i < SpeedLines.Count; i++) Assert.That(b.StrokeOf(i, 1).R0, Is.EqualTo(a.StrokeOf(i, 1).R0));
        }
    }
}
