using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>The wind over the canopy: moving in every weather, the flakes' drift unchanged, a forced speed held.</summary>
    public class WindClockTests
    {
        [Test]
        public void ItMovesOnAClearDay()
        {
            var w = new WindClock();
            double lo = double.MaxValue, hi = double.MinValue;
            for (int i = 0; i < 60 * 120; i++)
            {
                w.Advance(1 / 60.0);
                double u = w.Speed(Cover.Off);
                lo = Math.Min(lo, u); hi = Math.Max(hi, u);
            }
            Assert.That(hi - lo, Is.GreaterThan(0.5), "the swell moves the speed with no flakes falling");
            Assert.That(hi, Is.LessThanOrEqualTo(2 + 1e-9));
        }

        /// <summary>the curve the flakes drifted on before the clock had a home (FallingSnow.Update, TS Snow.ts)</summary>
        [TestCase(0.0)] [TestCase(7.3)] [TestCase(48.3)] [TestCase(1000.0)]
        public void TheFlakesDriftIsUnchanged(double t)
        {
            var (east, north) = WindClock.Drift(t);
            Assert.That(east, Is.EqualTo(3 + 2.5f * MathF.Sin((float)t * 0.13f)).Within(1e-4));
            Assert.That(north, Is.EqualTo(-1.2f * MathF.Sin((float)t * 0.07f + 1)).Within(1e-4));
        }

        [Test]
        public void TheGustSpansALullToAPeak()
        {
            var w = new WindClock();
            double lo = 1, hi = 0;
            for (int i = 0; i < 600 * 10; i++)
            {
                w.Advance(0.1);
                lo = Math.Min(lo, w.Gust); hi = Math.Max(hi, w.Gust);
            }
            Assert.That(lo, Is.InRange(0.05, 0.15));
            Assert.That(hi, Is.InRange(0.98, 1.0));
        }

        [Test]
        public void AStormPeaksAtEightAndAForcedSpeedHolds()
        {
            var w = new WindClock();
            for (int i = 0; i < 1000; i++)
            {
                w.Advance(0.1);
                Assert.That(w.Speed(Cover.Storm), Is.InRange(0.6 * 8, 8.0));
            }
            w.ForcedSpeed = 8;
            Assert.That(w.Speed(Cover.Off), Is.EqualTo(8));
        }

        /// <summary>the trees shed by the day's mean wind: MeanGust is the gust curve's long-run mean, and a forced speed wins</summary>
        [Test]
        public void TheDaysMeanWindIsTheGustsMean()
        {
            var w = new WindClock();
            double sum = 0; int n = 0;
            for (; n < 2_000_000; n++) { w.Advance(0.37); sum += w.Gust; }
            Assert.That(WindClock.MeanGust, Is.EqualTo(sum / n).Within(0.005));
            Assert.That(w.DaySpeed(Cover.Overcast), Is.EqualTo(4 * (0.6 + 0.4 * WindClock.MeanGust)).Within(1e-12));
            w.ForcedSpeed = 7;
            Assert.That(w.DaySpeed(Cover.Off), Is.EqualTo(7));
        }

        /// <summary>the open ridges gust in sunny snow while the trees stand in the same light air as ever</summary>
        [Test]
        public void SunnySnowGustsOnTheRidgesAndNotOverTheTrees()
        {
            var w = new WindClock();
            double most = 0, least = 99;
            for (int i = 0; i < 6000; i++)
            {
                w.Advance(0.1);
                Assert.That(w.Speed(Cover.SunnySnow), Is.EqualTo(w.Speed(Cover.Off)).And.LessThanOrEqualTo(2));
                foreach (Cover c in Enum.GetValues(typeof(Cover)))
                    if (c != Cover.SunnySnow) Assert.That(w.RidgeSpeed(c), Is.EqualTo(2 * w.Speed(c)).Within(1e-12), c.ToString());
                most = Math.Max(most, w.RidgeSpeed(Cover.SunnySnow));
                least = Math.Min(least, w.RidgeSpeed(Cover.SunnySnow));
            }
            Assert.That(most, Is.EqualTo(13).Within(0.01));
            Assert.That(least, Is.LessThan(3));
            Assert.That(w.DaySpeed(Cover.SunnySnow), Is.EqualTo(w.DaySpeed(Cover.Off)), "what the trees shed by");
        }

        [Test]
        public void AForcedSpeedIsTwiceItOnTheRidgesInAnyWeather()
        {
            var w = new WindClock { ForcedSpeed = 3 };
            w.Advance(12);
            foreach (Cover c in Enum.GetValues(typeof(Cover))) Assert.That(w.RidgeSpeed(c, 8), Is.EqualTo(6), c.ToString());
        }

        [Test]
        public void ABadStepLeavesTheClock()
        {
            var w = new WindClock();
            w.Advance(2);
            foreach (var dt in new[] { 0, -1, double.NaN }) w.Advance(dt);
            Assert.That(w.Time, Is.EqualTo(2));
        }

        [Test]
        public void TheSwellAtAClockTimeIsTheDriftOrTheForcedSpeed()
        {
            var w = new WindClock();
            var (east, north) = WindClock.Drift(12.5);
            Assert.That(w.SwellSpeed(12.5), Is.EqualTo(Math.Sqrt(east * east + north * north)).Within(1e-12));
            for (int i = 0; i < 50; i++) w.Advance(0.1); // 5 s: under the peak, where the gust clamps at 1
            Assert.That(w.SwellSpeed(w.Time), Is.EqualTo(w.Gust * WindClock.DriftPeak).Within(1e-9), "the same swell the gust reads");
            w.ForcedSpeed = 0;
            Assert.That(w.SwellSpeed(12.5), Is.Zero);
        }
    }

}
