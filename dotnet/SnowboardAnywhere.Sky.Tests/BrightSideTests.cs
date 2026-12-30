using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// A deck's bright side: what flat snow gets stays as it was, what leans to the light or away from it does not, and on screen
    /// the open snow shows its shape, less than in the sun.
    /// </summary>
    public sealed class BrightSideTests
    {
        const double Drew = 37.35;

        static SkyLight At(Cover cover, double sun = Drew, double side = SkyLight.BrightSide, double canopy = 0)
        {
            var l = new SkyLight(2500, 3000) { DeckSide = side };
            Weather.Set(l, cover, false);
            l.Set(174, sun, sun);
            l.SetCanopy(canopy);
            return l;
        }

        static double[] OnFlat(SkyLight l)
        {
            var got = new double[3];
            double sun = l.SunIntensity * Math.Max(0, l.LightDirPack[2]);
            for (int i = 0; i < 3; i++) got[i] = l.HemiColor[i] * l.HemiIntensity + l.SunColor[i] * sun;
            return got;
        }

        [Test]
        public void FlatSnowKeepsItsLightAndItsGrey([Values(Cover.Overcast, Cover.Flurries)] Cover cover,
            [Values(4, 12, 25, 37.35, 60)] double sun, [Values(0, 0.5, 1)] double canopy)
        {
            double[] was = OnFlat(At(cover, sun, 0, canopy)), now = OnFlat(At(cover, sun, SkyLight.BrightSide, canopy));
            for (int i = 0; i < 3; i++) Assert.AreEqual(was[i], now[i], 1e-9 * was[i], $"channel {i}");
        }

        [Test]
        public void TheLightMovesFromTheFillToTheSun()
        {
            SkyLight was = At(Cover.Overcast, Drew, 0), now = At(Cover.Overcast);
            Assert.That(now.SunIntensity, Is.GreaterThan(3 * was.SunIntensity));
            Assert.That(now.HemiIntensity, Is.LessThan(0.6 * was.HemiIntensity));
            double Blue(SkyLight l) => l.HemiColor[2] / l.HemiColor[0];
            Assert.That(Blue(now), Is.GreaterThan(1.15 * Blue(was)), "and its shade is blue");
            Assert.AreEqual(was.HemiIntensity, now.WholeFill, 1e-12, "the flakes are as bright");
            Assert.That(now.Exposure, Is.EqualTo(was.Exposure));
        }

        [Test]
        public void TheFillIsNeverUnderNothing([Values(0, 0.5, 1, 7)] double side, [Values(5, 60, 89)] double sun)
        {
            var l = At(Cover.Overcast, sun, side);
            foreach (double c in l.HemiColor) Assert.That(c * l.HemiIntensity, Is.InRange(0, 2.5));
        }

        [Test]
        public void NoOtherWeatherAndNoNightIsMoved()
        {
            foreach (Cover c in Enum.GetValues(typeof(Cover)))
                foreach (double sun in new[] { 50, Drew, 8, 1, -2, -8, -30 })
                {
                    if (Weather.IsOvercast(c) && sun > -2) continue;
                    SkyLight even = At(c, sun, 0), side = At(c, sun);
                    Assert.AreEqual(even.SunIntensity, side.SunIntensity, $"{c} {sun}");
                    Assert.AreEqual(even.HemiIntensity, side.HemiIntensity, $"{c} {sun}");
                    Assert.AreEqual(even.Shadow, side.Shadow, $"{c} {sun}");
                    CollectionAssert.AreEqual(even.HemiColor, side.HemiColor, $"{c} {sun}");
                }
        }

        /// <summary>steps of 255, the lit side less the dark, on snow leaning 12 degrees off the light with this much relief</summary>
        static double Range(SkyLight l, Cover c, double sun, double relief) =>
            255 * (ScreenSnow.Shown(l, c, sun, -12 + relief) - ScreenSnow.Shown(l, c, sun, -12 - relief));

        [Test]
        public void TheSnowsShapeShowsAndLessThanInTheSun([Values(12, 25, 37.35)] double sun)
        {
            double Of(Cover c) => Range(At(c, sun), c, sun, 22);
            double was = Range(At(Cover.Overcast, sun, 0), Cover.Overcast, sun, 22);
            double now = Of(Cover.Overcast), sunny = Of(Cover.SunnySnow), storm = Of(Cover.Storm);
            TestContext.WriteLine($"{sun} deg: storm {storm:F1}, even deck {was:F1}, now {now:F1}, sunny snow {sunny:F1}");
            Assert.That(was, Is.LessThan(6), "what Drew saw");
            Assert.That(now, Is.GreaterThan(4 * was).And.GreaterThan(15));
            Assert.That(now, Is.LessThan(0.7 * sunny), "still a cloudy day");
            Assert.That(storm, Is.LessThan(6), "a storm stays flat");
        }

        [Test]
        public void ItsDarkSideIsCoolAndItsLitSideWarm()
        {
            SkyLight l = At(Cover.Overcast);
            double Blue(double tilt) { var c = ScreenSnow.Rgb(l, Cover.Overcast, Drew, tilt); return 255 * (c[2] - c[0]); }
            Assert.That(Blue(-34), Is.GreaterThan(2 * Blue(10)));
        }

        [Test]
        public void ItsShadowIsAThirdOfTheSuns()
        {
            double Share(Cover c)
            {
                var l = At(c);
                return 1 - ScreenSnow.Shown(l, c, Drew, -12, lit: 1 - l.Shadow) / ScreenSnow.Shown(l, c, Drew, -12);
            }
            TestContext.WriteLine($"overcast {Share(Cover.Overcast):P0}, sunny snow {Share(Cover.SunnySnow):P0}");
            Assert.That(Share(Cover.Overcast), Is.InRange(0.1, 0.2));
            Assert.That(Share(Cover.Overcast), Is.LessThan(0.4 * Share(Cover.SunnySnow)));
        }
    }
}
