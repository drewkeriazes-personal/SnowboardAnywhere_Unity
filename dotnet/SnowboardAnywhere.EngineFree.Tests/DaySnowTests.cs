using NUnit.Framework;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The day's snow (TS RideFrame.snowDay and Session's track fill rate) against TS's numbers: the snow under the board,
    /// the skied-out groomers through the day, and the resort's top. The terrain's share, the shader globals, is
    /// Unity's DaySnowTests.
    /// </summary>
    public sealed class DaySnowTests
    {
        [Test]
        public void TheWeatherSetsTheStormAndTheFillRate()
        {
            Assert.AreEqual((1.0, 5f), (DaySnow.Storm(Cover.Storm), DaySnow.TrackFillRate(Cover.Storm)));
            Assert.AreEqual((0.3, 2f), (DaySnow.Storm(Cover.Flurries), DaySnow.TrackFillRate(Cover.Flurries)));
            Assert.AreEqual((0.0, 2f), (DaySnow.Storm(Cover.SunnySnow), DaySnow.TrackFillRate(Cover.SunnySnow)),
                "sunny snow fills tracks as flurries do and hides none of the sun from the snow");
            foreach (var c in new[] { Cover.Off, Cover.Cirrus, Cover.Few, Cover.Scattered, Cover.Broken, Cover.Overcast })
                Assert.AreEqual((0.0, 1f), (DaySnow.Storm(c), DaySnow.TrackFillRate(c)), c.ToString());
        }

        [Test]
        public void TheGroomersBumpUpThroughTheDay()
        {
            foreach (double h in new[] { 0, 6, 8.5, 24, double.NaN }) Assert.That(DaySnow.Bumps(h, 0, JumpMode.Real) > 0, Is.False, $"smooth at {h}");
            double last = 0;
            for (double h = 8.75; h <= 16; h += 0.25)
            {
                Assert.Greater(DaySnow.Bumps(h, 0, JumpMode.Real), last, $"growing at {h}");
                last = DaySnow.Bumps(h, 0, JumpMode.Real);
            }
            Assert.AreEqual(1, last, 1e-12, "full size at last chair");
            Assert.AreEqual(0.65, DaySnow.Bumps(13, 0, JumpMode.Real), 0.05, "two thirds at the default clock, one in the afternoon");
            Assert.AreEqual(1, DaySnow.Bumps(22, 0, JumpMode.Real), 1e-12, "left as they are for the evening");
            Assert.AreEqual(0, DaySnow.Bumps(16, 0, JumpMode.Arcade), "Arcade stays smooth");
            Assert.AreEqual(0.4, DaySnow.Bumps(16, 1, JumpMode.Real), 1e-12, "a powder day fills them in");
        }

        [Test]
        public void AStormPilesUpNewSnow()
        {
            Assert.AreEqual(0.1 + 60.0 / 600, DaySnow.Grow(0.1, Cover.Storm, 60), 1e-12, "a storm: 1 per 10 minutes");
            Assert.AreEqual(0.1 + 60.0 / 3000, DaySnow.Grow(0.1, Cover.Flurries, 60), 1e-12, "flurries: a fifth of that");
            Assert.AreEqual(1, DaySnow.Grow(0.99, Cover.Storm, 60), "up to 1");
            foreach (var c in new[] { Cover.Off, Cover.Cirrus, Cover.Few, Cover.Scattered, Cover.Broken, Cover.Overcast })
                Assert.AreEqual(0.4, DaySnow.Grow(0.4, c, 60), c.ToString() + ": no new snow, and none melts");
        }

        [Test]
        public void SunnySnowStopsBeforeItFillsTheMoguls()
        {
            Assert.AreEqual(0.1 + 60.0 / 3000, DaySnow.Grow(0.1, Cover.SunnySnow, 60), 1e-12, "as flurries");
            Assert.AreEqual(0.6, DaySnow.Grow(0.59, Cover.SunnySnow, 3600), "up to 6 in");
            Assert.AreEqual(0.6, DaySnow.Grow(0.6, Cover.SunnySnow, 3600), "and no more");
            Assert.AreEqual(1, DaySnow.Grow(1, Cover.SunnySnow, 3600), "a powder day keeps its snow");
        }

        [Test]
        public void TheSunThroughTheWeather()
        {
            var want = new[] { (Cover.Off, 1.0), (Cover.Cirrus, 1), (Cover.Few, 0.9), (Cover.Scattered, 0.7), (Cover.Broken, 0.4),
                (Cover.Overcast, 0.1), (Cover.Flurries, 0.05), (Cover.Storm, 0), // TS RideFrame CLEAR
                (Cover.SunnySnow, 0.9) };
            foreach (var (c, clear) in want) Assert.AreEqual(clear, DaySnow.Clear(c), c.ToString());
        }

        [Test]
        public void GroomersAreSkiedOutThroughTheDay()
        {
            Assert.AreEqual(0.9 * 0.15, DaySnow.Skied(7, SnowDay.mid, 0), 1e-12, "first thing: fresh corduroy");
            Assert.AreEqual(0.9, DaySnow.Skied(15, SnowDay.mid, 0), 1e-12, "tracked out by mid-afternoon");
            Assert.AreEqual(0.9 * (0.15 + 0.85 * 0.5), DaySnow.Skied(11.75, SnowDay.mid, 0), 1e-12, "half way through the day");
            Assert.AreEqual(0.15, DaySnow.Skied(16, SnowDay.fresh, 0), 1e-12, "a fresh day stays fresh");
            Assert.AreEqual(0.7 * 0.4, DaySnow.Skied(16, SnowDay.spring, 0.6), 1e-12, "new snow covers the tracks again");
        }

        [Test]
        public void TheResortsTopIsItsHighestLift()
        {
            Assert.AreEqual(3500, DaySnow.ResortTop(new[] { 3100.0, 3500, 2900 }, 4000));
            Assert.AreEqual(4000, DaySnow.ResortTop(new double[0], 4000), "no lifts: the top of the pack's range");
            Assert.AreEqual(4000, DaySnow.ResortTop(null, 4000), "the lifts failed to build");
        }

        [Test]
        public void TheDayReachesTheSnowUnderTheBoard()
        {
            var w = new SnowWorld();
            DaySnow.SetWorld(w, 7.5, Cover.Storm, 0.6, SnowDay.spring, 2400, 3500);
            Assert.AreEqual((7.5, 1.0, 0.6, SnowDay.spring, 2400.0, 3500.0), (w.hour, w.storm, w.newSnow, w.day, w.zLow, w.zHigh));
        }
    }
}
