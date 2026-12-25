using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>
    /// The cover drawn from the map's mountain view: a storm or flurries reads as overcast (its light, its far plane, no falling
    /// snow), so the resort shows from km out; every other cover, and every cover while riding, is drawn as set.
    /// </summary>
    public class WeatherDrawnTests
    {
        [Test]
        public void RidingDrawsTheSetting()
        {
            foreach (Cover c in Enum.GetValues(typeof(Cover))) Assert.That(Weather.Drawn(c, false), Is.EqualTo(c), c.ToString());
        }

        [TestCase(Cover.Storm, Cover.Overcast)]
        [TestCase(Cover.Flurries, Cover.Overcast)]
        [TestCase(Cover.Overcast, Cover.Overcast)]
        [TestCase(Cover.Off, Cover.Off)]
        [TestCase(Cover.Cirrus, Cover.Cirrus)]
        [TestCase(Cover.Few, Cover.Few)]
        [TestCase(Cover.Scattered, Cover.Scattered)]
        [TestCase(Cover.Broken, Cover.Broken)]
        [TestCase(Cover.SunnySnow, Cover.Few)]
        public void TheOverviewClearsTheSnowfall(Cover set, Cover drawn)
        {
            var d = Weather.Drawn(set, true);
            Assert.That(d, Is.EqualTo(drawn));
            Assert.That(Weather.FallingSnow(d), Is.EqualTo(0), "no flakes round the orbiting camera");
            Assert.That(d, Is.Not.EqualTo(Cover.Storm), "no storm far plane or whiteout");
        }
    }
}
