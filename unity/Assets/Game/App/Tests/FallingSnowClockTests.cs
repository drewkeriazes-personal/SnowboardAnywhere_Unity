using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Vfx;
using UnityEngine;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The flakes drift on the ride's wind clock: in a storm on the same gusting curve as before, at the clock's time; with
    /// no flakes the wind holds; with no clock (a replay dressing, a still) on the fall's own time
    /// </summary>
    public sealed class FallingSnowClockTests
    {
        /// <summary>the flakes' drift before the shared clock (TS world/Snow.ts uWind), east and north</summary>
        static Vector2 OldDrift(double t) => new Vector2((float)(3 + 2.5 * Math.Sin(0.13 * t)), (float)(-1.2 * Math.Sin(0.07 * t + 1)));

        [Test]
        public void AStormDriftsOnTheClockUnchanged()
        {
            var snow = new FallingSnow(1);
            try
            {
                var clock = new WindClock();
                snow.Clock = clock;
                snow.Set(Cover.Storm);
                for (int frame = 0; frame < 600; frame++)
                {
                    clock.Advance(1 / 60.0);
                    snow.Update(1 / 60f);
                    Assert.That(Vector2.Distance(snow.Wind, OldDrift(clock.Time)), Is.LessThan(1e-5f), $"frame {frame}");
                }
                clock.Advance(30); // the menu or a pause: the fall's own clock is not the wind's
                snow.Update(1 / 60f);
                Assert.That(Vector2.Distance(snow.Wind, OldDrift(clock.Time)), Is.LessThan(1e-5f), "the gust the trees sound");
                Assert.That(snow.Time, Is.EqualTo(601 / 60f).Within(1e-3f), "the fall runs on its frames");
            }
            finally { snow.Dispose(); }
        }

        [Test]
        public void SunnySnowDriftsTheSameWaySlower()
        {
            var snow = new FallingSnow(1);
            try
            {
                snow.Set(Cover.SunnySnow);
                Assert.That(snow.Count, Is.EqualTo(FallingSnow.High / 2));
                for (int frame = 0; frame < 600; frame++) snow.Update(1 / 60f);
                var full = OldDrift(snow.Time);
                Assert.That(Vector2.Angle(snow.Wind, full), Is.LessThan(0.1f), "the lee of the rocks and trees does not move");
                Assert.That(snow.Wind.magnitude / full.magnitude, Is.EqualTo((float)Flakes.Of(Cover.SunnySnow).Drift).Within(1e-4f));
            }
            finally { snow.Dispose(); }
        }

        [Test]
        public void AClearDayHoldsTheCalmWind()
        {
            var snow = new FallingSnow(1);
            try
            {
                var clock = new WindClock();
                snow.Clock = clock;
                snow.Set(Cover.Off);
                for (int frame = 0; frame < 600; frame++)
                {
                    clock.Advance(1 / 60.0);
                    snow.Update(1 / 60f);
                }
                Assert.That(snow.Wind, Is.EqualTo(FallingSnow.CalmWind), "the snow on the rocks and slopes keeps its lee");
                Assert.That(clock.Time, Is.EqualTo(10).Within(1e-9), "while the clock runs on");
            }
            finally { snow.Dispose(); }
        }

        [Test]
        public void WithNoClockTheFlakesKeepTheirOwnTime()
        {
            var snow = new FallingSnow(1);
            try
            {
                snow.Set(Cover.Storm);
                for (int frame = 0; frame < 300; frame++) snow.Update(1 / 60f);
                Assert.That(Vector2.Distance(snow.Wind, OldDrift(snow.Time)), Is.LessThan(1e-5f));
            }
            finally { snow.Dispose(); }
        }

        [Test]
        public void TheFlakesMoveWithTheWindHoweverLongItHasSnowed()
        {
            var snow = new FallingSnow(1);
            try
            {
                snow.Set(Cover.Storm);
                for (int frame = 0; frame < 36000; frame++) snow.Update(1 / 60f);
                var before = snow.Drifted;
                snow.Update(1 / 60f);
                var moved = snow.Drifted - before;
                // they wrap in their box
                moved.x = Mathf.Repeat(moved.x + FallingSnow.Box / 2, FallingSnow.Box) - FallingSnow.Box / 2;
                moved.y = Mathf.Repeat(moved.y + FallingSnow.Box / 2, FallingSnow.Box) - FallingSnow.Box / 2;
                Assert.That(Vector2.Distance(moved * 60, snow.Wind), Is.LessThan(0.01f), "m/s after ten minutes of snow");
            }
            finally { snow.Dispose(); }
        }
    }
}
