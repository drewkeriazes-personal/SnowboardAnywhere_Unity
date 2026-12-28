using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>What sunny snow draws and blows, and that light snow and a snowstorm keep TS's flakes.</summary>
    public class FlakesTests
    {
        [TestCase(Cover.Flurries, 1 / 6.0)]
        [TestCase(Cover.Storm, 1)]
        public void AGreySkyKeepsTsFlakes(Cover c, double share)
        {
            var f = Flakes.Of(c);
            Assert.That((f.Least, f.Spread, f.Fall, f.FallSpread, f.Drift, f.Box, f.Sunlit), Is.EqualTo((0.035, 0.07, 1.1, 0.9, 1.0, 60.0, false)));
            Assert.That(Weather.FallingSnow(c), Is.EqualTo(share));
        }

        [Test]
        public void SunnySnowIsFinerSlowerAndLitByTheSun()
        {
            Flakes sunny = Flakes.Of(Cover.SunnySnow), light = Flakes.Of(Cover.Flurries);
            Assert.That(sunny.Sunlit, Is.True);
            Assert.That(sunny.Least + sunny.Spread, Is.LessThan(0.5 * (light.Least + light.Spread)));
            // snowflakes 2 and 10 mm across fall at 0.8 D^0.16 (Locatelli and Hobbs 1974)
            Assert.That(sunny.Fall, Is.EqualTo(0.8 * Math.Pow(2, 0.16)).Within(0.1));
            Assert.That(sunny.Fall + sunny.FallSpread, Is.EqualTo(0.8 * Math.Pow(10, 0.16)).Within(0.1));
        }

        /// <summary>small flakes only read as snowfall when there are many near: at least 0.25 a cubic metre on Medium's 9000</summary>
        [Test]
        public void SunnySnowIsThickEnoughToSee()
        {
            double box = Flakes.Of(Cover.SunnySnow).Box;
            Assert.That(9000 * Weather.FallingSnow(Cover.SunnySnow) / (box * box * box), Is.GreaterThan(0.25));
            Assert.That(Flakes.Of(Cover.Storm).Box % box, Is.EqualTo(0), "the drift wraps in the storm's box, so theirs must divide it");
        }

        /// <summary>the flakes never outrun the wind he hears</summary>
        [Test]
        public void TheyDriftOnTheWindItSounds()
        {
            double most = 0;
            for (double t = 0; t < 2000; t += 0.5)
            {
                var (east, north) = WindClock.Drift(t);
                most = Math.Max(most, Math.Sqrt(east * east + north * north) * Flakes.Of(Cover.SunnySnow).Drift);
            }
            Assert.That(most, Is.EqualTo(WindClock.BaseSpeed(Cover.SunnySnow)).Within(0.05));
        }

        [Test]
        public void TheSkyIsThatOfFewCloudsWithAFewMore()
        {
            SkyLight few = new SkyLight(39.6, 2500), sunny = new SkyLight(39.6, 2500);
            Weather.Set(few, Cover.Few, false);
            Weather.Set(sunny, Cover.SunnySnow, false);
            Assert.That((sunny.Bluebird, sunny.Storm, sunny.Overcast, sunny.Cirrus), Is.EqualTo((few.Bluebird, few.Storm, few.Overcast, few.Cirrus)));
            Assert.That(sunny.Bluebird, Is.True);
            Assert.That(Weather.Coverage(Cover.SunnySnow), 
                Is.InRange(Weather.Coverage(Cover.Few), Weather.Coverage(Cover.Broken)));
            Assert.That(Weather.FlatLight(Cover.SunnySnow), Is.EqualTo(0));
            Assert.That(WindClock.BaseSpeed(Cover.SunnySnow), Is.EqualTo(WindClock.BaseSpeed(Cover.Few)));
        }
    }
}
