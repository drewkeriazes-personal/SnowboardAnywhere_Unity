using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>where a wind toward the east drags loose snow along the ground: a broad ridge that runs north at x = 0</summary>
    public sealed class LowSnowTests
    {
        const int All = LowSnow.Side * LowSnow.Side;

        static double Ridge(double x, double y) => 3000 - 0.4 * Math.Max(0, Math.Abs(x) - 30);
        static double Bare(double x, double y) => 0;

        static LowSnow Looked(Func<double, double, double> ground, Func<double, double, double> stand = null,
            Func<double, double, double> rock = null, double x = 0, double y = 0)
        {
            var snow = new LowSnow(ground, stand ?? Bare, rock ?? Bare);
            snow.Look(x, y, 4, 0, All);
            return snow;
        }

        [Test]
        public void ItRunsOverTheOpenRidgeAndItsWindwardSide()
        {
            var live = Looked(Ridge).Live;
            Assert.Greater(live.Count(w => Math.Abs(w.X) < 30), 300, "the top");
            Assert.Greater(live.Count(w => w.X < -35), 30, "the side the wind climbs");
            Assert.IsEmpty(live.Where(w => w.X > 50), "the lee is sheltered: the crest's own plume falls there");
            foreach (var w in live)
            {
                Assert.AreEqual(Ridge(w.X, w.Y), w.Z, 1e-3);
                Assert.AreEqual(Ridge(w.X - 5, w.Y) - w.Z, w.Up0, 1e-2, "its upwind end lies on the ground");
                Assert.AreEqual(Ridge(w.X + 5, w.Y) - w.Z, w.Up5, 1e-2);
            }
        }

        [Test]
        public void ItFollowsGroundThatTiltsAcrossTheWind()
        {
            // the wind's left is north, and north is higher
            var live = Looked((x, y) => 3000 + 0.2 * y - 0.001 * (x * x + y * y)).Live;
            Assert.IsNotEmpty(live);
            foreach (var w in live) Assert.AreEqual(0.2 - 0.002 * w.Y, w.Tilt, 1e-2);
        }

        [Test]
        public void NoneInAValleyOrOverUnloadedGround()
        {
            Assert.IsEmpty(Looked((x, y) => 3000 + 0.2 * Math.Max(0, Math.Abs(y) - 70)).Live, "a valley floor along the wind");
            Assert.IsEmpty(Looked((_, __) => double.NaN).Live);
            Assert.IsNotEmpty(Looked(Ridge).Live.Where(w => w.X > 7.1 && w.X < 8.9));
            var gap = Looked((x, y) => x > 12 && x < 14 ? double.NaN : Ridge(x, y)).Live;
            Assert.IsEmpty(gap.Where(w => w.X > 7.1 && w.X < 8.9), "an end of it would hang over nothing");
        }

        [TestCase(0)] [TestCase(-5)] [TestCase(5)]
        public void NoneWithTreesOrRockUnderItsMiddleOrEitherEnd(double along)
        {
            // a north strip of trees or rock wider than the cells are apart, and wisps whose point `along` is in it
            double Strip(double x, double y) => Math.Abs(x) < 3 ? 1 : 0;
            Assert.IsNotEmpty(Looked(Ridge).Live.Where(w => Math.Abs(w.X + along) < 2.9));
            Assert.IsEmpty(Looked(Ridge, stand: Strip).Live.Where(w => Math.Abs(w.X + along) < 2.9));
            Assert.IsEmpty(Looked(Ridge, rock: Strip).Live.Where(w => Math.Abs(w.X + along) < 2.9));
        }

        [Test]
        public void AJumpAcrossTheMountainFindsItAllAgainInASweepAndNoneTwice()
        {
            var snow = Looked(Ridge);
            snow.Look(0, 0, 4, 0, All / 2);
            snow.Look(10, 5000, 4, 0, All / 2);
            Assert.AreEqual(snow.Live.Count, snow.Live.Select(w => (w.X, w.Y)).Distinct().Count());
            snow.Look(10, 5000, 4, 0, All / 2);
            Assert.IsNotEmpty(snow.Live);
            Assert.IsEmpty(snow.Live.Where(w => Math.Abs(w.Y - 5000) > LowSnow.Side * LowSnow.Cell), "nothing left where he was");
        }

        [Test]
        public void AWispKeepsItsPlaceAndSeedAsHeRidesOn()
        {
            var snow = Looked(Ridge);
            var before = snow.Live.ToDictionary(w => (w.X, w.Y), w => w.Seed);
            snow.Look(0, 4 * LowSnow.Cell, 4, 0, All);
            var kept = snow.Live.Where(w => before.ContainsKey((w.X, w.Y))).ToList();
            Assert.Greater(kept.Count, before.Count / 2);
            foreach (var w in kept) Assert.AreEqual(before[(w.X, w.Y)], w.Seed);
        }

        /// <summary>
        /// after an hour of gusts a frame moves the streaks by that frame's wind, and time that does not pass moves nothing
        /// </summary>
        [Test]
        public void TheStreaksMoveWithTheWindHoweverLongItHasBlown()
        {
            var wind = new WindClock();
            var run = new WindRun();
            const double Dt = 1 / 60.0;
            double most = 0;
            for (int i = 0; i < 216_000; i++)
            {
                wind.Advance(Dt);
                double speed = wind.RidgeSpeed(Cover.SunnySnow), before = run.Length, east = run.East;
                run.Step(Dt, speed, 0);
                Assert.AreEqual(speed * Dt, run.Length - before, 1e-6);
                Assert.AreEqual(speed * Dt, run.East - east, 1e-6);
                most = Math.Max(most, run.Length - before);
            }
            Assert.AreEqual(13 * Dt, most, 1e-3);
            double held = run.Length;
            foreach (double dt in new[] { 0, -1, double.NaN }) run.Step(dt, 13, 0);
            Assert.AreEqual(held, run.Length);
        }

        [Test]
        public void AWetSpringDayHoldsItsSnowAndAStormDoesNot()
        {
            foreach (var c in new[] { Cover.Off, Cover.Few, Cover.Scattered, Cover.SunnySnow })
                Assert.AreEqual(0, DaySnow.Dry(SnowDay.spring, c), c.ToString());
            Assert.AreEqual(1, DaySnow.Dry(SnowDay.spring, Cover.Storm));
            Assert.AreEqual(1, DaySnow.Dry(SnowDay.fresh, Cover.SunnySnow));
            Assert.AreEqual(1, DaySnow.Dry(SnowDay.mid, Cover.Off));
        }
    }
}
