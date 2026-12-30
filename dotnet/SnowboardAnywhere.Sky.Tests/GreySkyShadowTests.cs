using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>The sun casts shadows in the sun and in sunny snow, and none under a grey sky, by day and under the moon.</summary>
    public sealed class GreySkyShadowTests
    {
        static double Shadow(Cover cover, double sun)
        {
            var light = new SkyLight(2500, 3000);
            Weather.Set(light, cover, false);
            light.Set(200, sun, sun);
            Assert.AreEqual(light.Shadow, Weather.MountainShade(light, cover), "the mountains' shade goes with it");
            if (light.Shadow == 0) Assert.AreEqual(0, CloudShade.StrengthOf(light, cover), "and the clouds'");
            return light.Shadow;
        }

        [Test]
        public void NoneUnderAGreySky([Values(Cover.Overcast, Cover.Flurries, Cover.Storm)] Cover cover,
            [Values(40, 15, 2, -4, -30)] double sun) =>
            Assert.That(Shadow(cover, sun), Is.Zero);

        [Test]
        public void WholeInEveryOther(
            [Values(Cover.Off, Cover.Cirrus, Cover.Few, Cover.Scattered, Cover.Broken, Cover.SunnySnow)] Cover cover,
            [Values(40, 15, 2, -4, -30)] double sun) => Assert.That(Shadow(cover, sun), Is.EqualTo(1));

        [Test]
        public void TheSwitchTakesOutAllOrTheNamedParts()
        {
            Assert.AreEqual(SkyShadePart.All, SkyShadeParts.On(null, out string unknown));
            Assert.AreEqual(SkyShadePart.None, SkyShadeParts.On("", out unknown));
            Assert.AreEqual(SkyShadePart.Rails | SkyShadePart.Built, SkyShadeParts.On("rider, Trees", out unknown));
            Assert.IsNull(unknown);
            Assert.AreEqual(SkyShadePart.All & ~SkyShadePart.Built, SkyShadeParts.On("shrubs,built", out unknown));
            Assert.AreEqual("shrubs", unknown);
        }
    }
}
