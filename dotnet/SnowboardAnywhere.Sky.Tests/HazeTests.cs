using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>The air's depth: sunny snow is hazier than a clear day, which keeps its own, and haze glows toward the sun.</summary>
    public class HazeTests
    {
        const double Valley = 2475, Bowls = 3300;

        static SkyLight Light(Cover cover, double sun)
        {
            var light = new SkyLight(Valley, 3000);
            Weather.Set(light, cover, false);
            light.Set(134, sun, sun);
            return light;
        }

        /// <summary>the share of a dark ridge's own look the haze takes over <paramref name="metres"/> level at the bowls' height
        /// (HazeDepth in Sky/Shaders/Atmosphere.hlsl)</summary>
        static double Taken(SkyLight l, double metres) =>
            1 - Math.Exp(-l.Atmo[0] * Math.Exp(-(Bowls - l.Atmo[2]) * l.Atmo[1]) * metres * (metres / (metres + l.HazeFrom)));

        [Test]
        public void SunnySnowSetsTheRidgesBackAndLeavesTheRunClear()
        {
            var sunny = Light(Cover.SunnySnow, 24);
            double run = Taken(sunny, 300), near = Taken(sunny, 5000), far = Taken(sunny, 10000), last = Taken(sunny, 20000);
            Assert.That(run, Is.LessThan(0.02), "the run ahead");
            Assert.That(new[] { near - run, far - near, last - far }, Has.All.GreaterThan(0.1), "each ridge a step on");
            Assert.That(last, Is.LessThan(0.85), "and the last still there");
        }

        [Test]
        public void TheNextResortsRunsShowThroughSunnySnow() => // Breckenridge from Keystone's Dercum Mountain
            Assert.That(Taken(Light(Cover.SunnySnow, 24), 13000), Is.LessThan(0.4));

        [TestCase(Cover.Off)]
        [TestCase(Cover.Few)]
        [TestCase(Cover.Broken)]
        public void OtherDaysStayCrisp(Cover cover)
        {
            var light = Light(cover, 24);
            Assert.That(Taken(light, 10000), Is.LessThan(0.06));
            Assert.That(light.Atmo[39], Is.EqualTo(0.6f), "the haze's white is TS's");
        }

        [Test]
        public void FromTheMountainViewSunnySnowsHazeIsGone() =>
            Assert.That(Light(Weather.Drawn(Cover.SunnySnow, true), 24).Atmo, Is.EqualTo(Light(Cover.Few, 24).Atmo));

        [Test]
        public void AWeatherAfterSunnySnowHasItsOwnHaze()
        {
            var light = Light(Cover.SunnySnow, 24);
            Weather.Set(light, Cover.Few, false);
            light.Set(134, 24, 24);
            Assert.That(light.Atmo, Is.EqualTo(Light(Cover.Few, 24).Atmo));
        }

        [Test]
        public void TheGlowIsWarmerTheLowerTheSun()
        {
            double Red(double sun) { var g = Light(Cover.SunnySnow, sun).Glow; return g[0] - g[2]; }
            Assert.That(Red(10), Is.GreaterThan(Red(25)));
            Assert.That(Red(25), Is.GreaterThan(Red(40)).And.GreaterThan(0.05));
            Assert.That(Light(Cover.SunnySnow, 10).GlowMost, Is.GreaterThan(0.2));
        }

        [TestCase(Cover.Overcast, 24)]
        [TestCase(Cover.Flurries, 24)]
        [TestCase(Cover.Storm, 24)]
        [TestCase(Cover.SunnySnow, -5)]
        [TestCase(Cover.SunnySnow, -30)]
        public void NoGlowWithoutASun(Cover cover, double sun) => Assert.That(Light(cover, sun).GlowMost, Is.Zero);
    }
}
