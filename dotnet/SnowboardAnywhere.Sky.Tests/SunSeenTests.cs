using System;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>how much of the sun's disc shows from a place: what the goggles' glare goes by</summary>
    public class SunSeenTests
    {
        const double Bowls = 3300, Cover = 0.42;
        static readonly CloudShade Clouds = new CloudShade(CloudNoise.Make().Base);

        static SkyLight Light(Cover cover, double sun)
        {
            var light = new SkyLight(2475, 3000);
            Weather.Set(light, cover, false);
            light.Set(134, Math.Max(SkyClock.SunFloor, sun), sun);
            return light;
        }

        static double Up(Cover cover, double sun) => CloudShade.SunUp(Light(cover, sun), sun);

        /// <summary>toward a sun this high (the sine), in pack axes</summary>
        static double[] Toward(double up) => new[] { Math.Sqrt(1 - up * up), 0, up };

        static double[] Over(double up) => Enumerable.Range(0, 400)
            .Select(i => Clouds.SunSeen(i % 20 * 700, i / 20 * 700, Bowls, Toward(up), 0, Cover)).ToArray();

        [TestCase(Sky.Cover.Overcast)]
        [TestCase(Sky.Cover.Flurries)]
        [TestCase(Sky.Cover.Storm)]
        public void NoneUnderADeckOrInAStorm(Cover cover) => Assert.That(Up(cover, 30), Is.Zero);

        [TestCase(Sky.Cover.Off)]
        [TestCase(Sky.Cover.Cirrus)]
        [TestCase(Sky.Cover.Scattered)]
        public void AllOfItByDayAndNoneOnceItIsDown(Cover cover)
        {
            Assert.That(Up(cover, 30), Is.EqualTo(1));
            Assert.That(Up(cover, 1), Is.EqualTo(1).Within(1e-9), "low, still whole");
            Assert.That(Up(cover, 0.5), Is.InRange(0.3, 0.7), "going down");
            foreach (double down in new[] { 0, -2, -5, -30.0 }) Assert.That(Up(cover, down), Is.Zero, $"{down} deg");
        }

        [Test]
        public void AThickCloudHidesTheSunAndAGapDoesNot()
        {
            var seen = Over(0.5);
            Assert.That(seen, Has.All.InRange(0, 1));
            Assert.That(seen.Count(s => s < 0.02), Is.GreaterThan(10), "behind a cloud");
            Assert.That(seen.Count(s => s > 0.99), Is.GreaterThan(100), "in a gap");
            Assert.That(Clouds.SunSeen(0, 0, Bowls, Toward(0.5), 0, 0), Is.EqualTo(1), "no clouds");
        }

        [Test]
        public void OnlyTheCloudsDrawnCountAtALowSun()
        {
            Assert.That(Over(0.002), Has.All.EqualTo(1), "the sky draws none this low");
            Assert.That(Over(0.011), Has.All.EqualTo(1), "nor any past 120 km");
            // faded in from 0.003 to 0.06: at 0.03 a cloud drawn takes under half of the sun, however thick
            Assert.That(Over(0.03).Min(), Is.GreaterThan(0.5));
        }

        [Test]
        public void ALevelOrSetSunIsNoTrouble()
        {
            Assert.That(Clouds.SunSeen(0, 0, Bowls, Toward(0), 0, Cover), Is.EqualTo(1));
            Assert.That(Clouds.SunSeen(0, 0, Bowls, Toward(-0.08), 0, Cover), Is.EqualTo(1));
        }
    }
}
