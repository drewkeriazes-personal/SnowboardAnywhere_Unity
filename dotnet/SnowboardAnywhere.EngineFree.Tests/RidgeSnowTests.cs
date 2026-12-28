using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Vfx;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>where the wind lifts snow off a ridge that runs north at x = 95, for a wind toward the east</summary>
    public sealed class RidgeSnowTests
    {
        const int All = RidgeSnow.Side * RidgeSnow.Side;

        static double Ridge(double x, double y) => 500 - 0.5 * Math.Abs(x - 95);

        static RidgeSnow Looked(Func<double, double, double> ground, Func<double, double, double> stand = null, double x = 0, double y = 0)
        {
            var snow = new RidgeSnow(ground, stand ?? ((_, __) => 0));
            snow.Look(x, y, 4, 0, All);
            return snow;
        }

        [Test]
        public void SnowComesOffTheCrestLineAndNowhereElse()
        {
            var live = Looked(Ridge).Live;
            Assert.GreaterOrEqual(live.Count, RidgeSnow.Side, "every row of cells crosses the ridge");
            foreach (var c in live)
            {
                Assert.AreEqual(95, c.X, 1);
                Assert.AreEqual(Ridge(c.X, c.Y), c.Z, 1e-3);
                Assert.Greater(c.Lee, 0.3f);
                Assert.AreEqual(0, c.LeftUp, 1e-3);
                Assert.AreEqual(0, c.RightAlong, 1e-3);
            }
        }

        [Test]
        public void NoneOffAPlaneASlopeAKnollInTreesOrUnloadedGround()
        {
            Assert.IsEmpty(Looked((_, __) => 500).Live);
            Assert.IsEmpty(Looked((x, _) => 500 + 0.5 * x).Live);
            Assert.IsEmpty(Looked((x, _) => 500 - 0.09 * Math.Abs(x - 95)).Live, "a gentle roll");
            Assert.IsEmpty(Looked(Ridge, (_, __) => 0.8).Live);
            Assert.IsEmpty(Looked((_, __) => double.NaN).Live);
        }

        [Test]
        public void ARidgeSlantedToTheWindSaysWhereItsCrestGoes()
        {
            // north of here the crest is farther down an east wind, and higher
            var live = Looked((x, y) => 500 - 0.5 * Math.Abs(x - 95 - 0.4 * y) + 0.2 * y).Live;
            Assert.IsNotEmpty(live);
            foreach (var c in live)
            {
                Assert.AreEqual(4, c.LeftAlong, 2.1);
                Assert.AreEqual(-4, c.RightAlong, 2.1);
                Assert.AreEqual(2, c.LeftUp, 1.1);
                Assert.AreEqual(-2, c.RightUp, 1.1);
            }
        }

        [Test]
        public void ACrestKeepsItsPlaceAndSeedAsHeRidesOn()
        {
            var snow = Looked(Ridge);
            var before = snow.Live.ToDictionary(c => (c.X, c.Y), c => c.Seed);
            snow.Look(3 * RidgeSnow.Cell, 5 * RidgeSnow.Cell, 4, 0, All);
            var kept = snow.Live.Where(c => before.ContainsKey((c.X, c.Y))).ToList();
            Assert.GreaterOrEqual(kept.Count, RidgeSnow.Side - 5);
            foreach (var c in kept) Assert.AreEqual(before[(c.X, c.Y)], c.Seed);
        }

        [Test]
        public void RidingOnInTheMiddleOfASweepFindsNoCrestTwice()
        {
            var snow = Looked(Ridge);
            snow.Look(0, 0, 4, 0, All / 2);
            snow.Look(-2 * RidgeSnow.Cell, -3 * RidgeSnow.Cell, 4, 0, All / 2);
            Assert.IsNotEmpty(snow.Live);
            Assert.AreEqual(snow.Live.Count, snow.Live.Select(c => (c.X, c.Y)).Distinct().Count());
        }

        [Test]
        public void AStormLiftsItAndACalmDayDoesNot()
        {
            var wind = new WindClock();
            for (; wind.Time < 300; wind.Advance(0.5))
            {
                foreach (var calm in new[] { Cover.Off, Cover.Cirrus, Cover.Few, Cover.Scattered, Cover.Broken, Cover.Overcast })
                    Assert.AreEqual(0, RidgeSnow.Lift(wind.RidgeSpeed(calm)), $"{calm} at {wind.Time} s");
            }
            Assert.Greater(RidgeSnow.Lift(WindClock.RidgeShare * WindClock.MeanSpeed(Cover.Storm)), 0.4);
            Assert.AreEqual(1, RidgeSnow.Lift(new WindClock { ForcedSpeed = 8 }.RidgeSpeed(Cover.Off)));
        }

        /// <summary>a new player's weather: snow off the ridges in pulses with long lulls between,
        /// and the look starts before each</summary>
        [Test]
        public void SunnySnowLiftsItInPulsesThatAreSeenComing()
        {
            var wind = new WindClock();
            const double Dt = 0.1;
            int pulses = 0, lifting = 0, strong = 0, n = 0;
            double calmSince = -100;
            for (; wind.Time < 600; wind.Advance(Dt), n++)
            {
                double lift = RidgeSnow.Lift(wind.RidgeSpeed(Cover.SunnySnow));
                if (lift > 0.6) strong++;
                if (lift <= 0)
                {
                    if (calmSince < 0) calmSince = wind.Time;
                    continue;
                }
                lifting++;
                if (calmSince >= 0)
                {
                    if (pulses++ > 0) Assert.Greater(wind.Time - calmSince, 15, "a lull between gusts");
                }
                calmSince = -100;
            }
            Assert.That(pulses, Is.InRange(10, 14), "one about every 48 s");
            Assert.That((double)lifting / n, Is.InRange(0.2, 0.45));
            Assert.Greater(strong, n / 20, "strong enough to see");

            var later = new WindClock();
            for (int i = 0; i < 80; i++) later.Advance(Dt);
            Assert.AreEqual(later.RidgeSpeed(Cover.SunnySnow), new WindClock().RidgeSpeed(Cover.SunnySnow, 8), 1e-9, "8 s on");
        }
    }
}
