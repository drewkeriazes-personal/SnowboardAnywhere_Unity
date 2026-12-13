using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding.Tests
{
    /// <summary>
    /// The day's snow (TS RideFrame.snowDay and Session's track fill rate) against TS's numbers: the snow under the board,
    /// the skied-out groomers through the day, the resort's top, and the terrain's new snow leaning to the wind's lee in the
    /// shader's frame (z south).
    /// </summary>
    public sealed class DaySnowTests
    {
        [Test]
        public void TheWeatherSetsTheStormAndTheFillRate()
        {
            Assert.AreEqual((1.0, 5f), (DaySnow.Storm(Cover.Storm), DaySnow.TrackFillRate(Cover.Storm)));
            Assert.AreEqual((0.3, 2f), (DaySnow.Storm(Cover.Flurries), DaySnow.TrackFillRate(Cover.Flurries)));
            foreach (var c in new[] { Cover.Off, Cover.Cirrus, Cover.Few, Cover.Scattered, Cover.Broken, Cover.Overcast })
                Assert.AreEqual((0.0, 1f), (DaySnow.Storm(c), DaySnow.TrackFillRate(c)), c.ToString());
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
        public void TheSunThroughTheWeather()
        {
            var want = new[] { (Cover.Off, 1.0), (Cover.Cirrus, 1), (Cover.Few, 0.9), (Cover.Scattered, 0.7), (Cover.Broken, 0.4),
                (Cover.Overcast, 0.1), (Cover.Flurries, 0.05), (Cover.Storm, 0) }; // TS RideFrame CLEAR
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

        [Test]
        public void NewSnowLeansToTheWindsLee()
        {
            TerrainLook.SetSnowCover(1.4, 3, 4); // a wind toward the north-east
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainSnowCover"), "clamped to 1");
            Lee(0.6f, -0.8f, "east stays x, north is -z in the shader's frame");
            TerrainLook.SetSnowCover(0.25, 0, 0);
            Assert.AreEqual(0.25f, Shader.GetGlobalFloat("_TerrainSnowCover"));
            Lee(0.6f, -0.8f, "a still wind keeps the last lee");
            TerrainLook.SetSkied(0.5, DaySnow.Spring(SnowDay.spring));
            Assert.AreEqual(0.5f, Shader.GetGlobalFloat("_TerrainSkied"));
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainSpring"), "spring snow on a spring day");
            TerrainLook.SetSkied(0.5, DaySnow.Spring(SnowDay.mid));
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_TerrainSpring"), "none on any other day");
            TerrainLook.SetSnowCover(0, 1, 0);
            TerrainLook.SetSkied(0);
        }

        static void Lee(float x, float z, string what)
        {
            Vector4 lee = Shader.GetGlobalVector("_TerrainSnowLee");
            Assert.AreEqual(x, lee.x, 1e-6f, $"{what}: {lee}");
            Assert.AreEqual(z, lee.y, 1e-6f, $"{what}: {lee}");
        }
    }
}
