using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// The sun casts whole shadows in the sun and in sunny snow, none in a storm, and a deck's bright side soft ones by day alone
    /// </summary>
    public sealed class GreySkyShadowTests
    {
        static double Shadow(Cover cover, double sun)
        {
            var light = new SkyLight(2500, 3000);
            Weather.Set(light, cover, false);
            light.Set(200, sun, sun);
            if (cover == Cover.Storm || Weather.IsOvercast(cover)) Assert.AreEqual(0, CloudShade.StrengthOf(light, cover), "and the clouds'");
            return light.Shadow;
        }

        [Test]
        public void NoneInAStorm([Values(40, 15, 2, -4, -30)] double sun) => Assert.That(Shadow(Cover.Storm, sun), Is.Zero);

        [Test]
        public void ADecksBrightSideCastsThemUntilTheSunIsDown([Values(Cover.Overcast, Cover.Flurries)] Cover cover)
        {
            foreach (double sun in new[] { 40, 15, 6 }) Assert.That(Shadow(cover, sun), Is.EqualTo(SkyLight.BrightSide), $"{sun} degrees");
            Assert.That(Shadow(cover, 2), Is.InRange(0.3, 0.5), "going");
            foreach (double sun in new[] { -2, -4, -30 }) Assert.That(Shadow(cover, sun), Is.Zero, $"{sun} degrees, the moon included");
        }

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
