using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>
    /// The shade the cumulus throw: whose weather has it, how dark it gets, that it slides with the clouds, and that the
    /// default weather shows it. The shaders' map is held to this by the edit mode CloudShadeMapTests.
    /// </summary>
    public class CloudShadeTests
    {
        const double Bowls = 3300;
        static readonly CloudShade Clouds = new CloudShade(CloudNoise.Make().Base);

        static SkyLight Light(Cover cover, double sun, double azimuth = 134)
        {
            var light = new SkyLight(2475, 3000);
            Weather.Set(light, cover, false);
            light.Set(azimuth, sun, sun);
            return light;
        }

        static double Strength(Cover cover, double sun) => CloudShade.StrengthOf(Light(cover, sun), cover);

        [TestCase(Cover.Off)]
        [TestCase(Cover.Cirrus)]
        [TestCase(Cover.Overcast)]
        [TestCase(Cover.Flurries)]
        [TestCase(Cover.Storm)]
        public void NoneWithoutCumulus(Cover cover) => Assert.That(Strength(cover, 30), Is.Zero);

        [TestCase(Cover.SunnySnow)]
        [TestCase(Cover.Few)]
        [TestCase(Cover.Scattered)]
        [TestCase(Cover.Broken)]
        public void CumulusThrowItBySunAndMoonButNotAtTheHorizon(Cover cover)
        {
            Assert.That(Strength(cover, 24), Is.EqualTo(CloudShade.Strength));
            Assert.That(Strength(cover, -30), Is.EqualTo(CloudShade.Strength), "the moon, 30 up");
            Assert.That(Strength(cover, 3), Is.Zero, "a sun on the horizon");
            Assert.That(Strength(cover, 7), Is.GreaterThan(0).And.LessThan(CloudShade.Strength), "coming in");
        }

        [Test]
        public void ALightUnderTheHorizonOrALevelOneShadesNothing()
        {
            Assert.That(Clouds.Share(0, 0, Bowls, new[] { 1.0, 0, 0 }, 0, 0.42, 1), Is.EqualTo(1));
            Assert.That(Clouds.Share(0, 0, Bowls, new[] { 0.6, 0, -0.8 }, 0, 0.42, 1), Is.EqualTo(1));
        }

        /// <summary>the share of 8 km of ground round the bowls that is well shaded, and the darkest place on it</summary>
        static (double shaded, double darkest) Bowl(Cover cover, double time)
        {
            var light = Light(cover, 24.4);
            const int n = 40;
            int dark = 0;
            double darkest = 1;
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                double share = Clouds.Share((i + 0.5 - n / 2) * 200, (j + 0.5 - n / 2) * 200, Bowls, light.LightDirPack, time,
                    Weather.Coverage(cover), CloudShade.StrengthOf(light, cover));
                Assert.That(share, Is.InRange(1 - CloudShade.Strength, 1));
                if (share < 1 - CloudShade.Strength / 2) dark++;
                darkest = Math.Min(darkest, share);
            }
            return (dark / (double)(n * n), darkest);
        }

        [Test]
        public void SunnySnowShowsShadowsMostOfTheTimeAndStaysASunnyDay()
        {
            int seen = 0;
            double shaded = 0;
            const int times = 40;
            for (int k = 0; k < times; k++)
            {
                double share = Bowl(Cover.SunnySnow, k * 180).shaded;
                shaded += share / times;
                if (share > 0.01) seen++;
            }
            Assert.That(seen, Is.GreaterThan(times * 3 / 4), "a shadow on the bowls in most of two hours at 9:30");
            Assert.That(shaded, Is.InRange(0.03, 0.15), "and most of the snow in the sun");
        }

        [Test]
        public void ANewPlayerStartsInTheSunWithShadowsOnTheBowlsAhead()
        {
            var light = Light(Cover.SunnySnow, 24.4);
            double from = Weather.CloudsFrom(Cover.SunnySnow);
            for (double t = 0; t <= 480; t += 30) // the Back Bowls gateway, meta.start of the Vail pack
                Assert.That(Clouds.Share(-722, 510, 3420, light.LightDirPack, from + t, Weather.Coverage(Cover.SunnySnow),
                    CloudShade.Strength), Is.GreaterThan(0.97), $"{t} s in");
            Assert.That(Bowl(Cover.SunnySnow, from).shaded, Is.GreaterThan(0.02), "at once");
            Assert.That(Bowl(Cover.SunnySnow, from + 480).shaded, Is.GreaterThan(0.08), "and more of it by then");
        }

        [Test]
        public void BrokenCloudLeavesSunAndShadeBothOnTheGround()
        {
            var (shaded, darkest) = Bowl(Cover.Broken, 0);
            Assert.That(shaded, Is.InRange(0.15, 0.7));
            Assert.That(darkest, Is.EqualTo(1 - CloudShade.Strength).Within(0.02), "a thick cloud takes all it may");
        }

        [Test]
        public void EverythingOnOneRayOfLightHasTheSameShade()
        {
            double[] d = Light(Cover.Broken, 24).LightDirPack;
            for (int k = 0; k < 200; k++)
            {
                double x = k * 137 % 9000, y = k * 311 % 9000, up = 700 / d[2];
                Assert.That(Clouds.Share(x + d[0] * up, y + d[1] * up, 2800 + 700, d, 0, 0.42, 0.6),
                    Is.EqualTo(Clouds.Share(x, y, 2800, d, 0, 0.42, 0.6)).Within(1e-6));
            }
        }

        [Test]
        public void TheShadeMovesWithTheCloudsWind()
        {
            double[] d = Light(Cover.Broken, 24).LightDirPack;
            const double seconds = 20, east = -7 * 0.55, north = 2.5 * 0.55;
            double moved = 0, still = 0;
            for (int k = 0; k < 2000; k++)
            {
                double x = k * 137 % 9000, y = k * 311 % 9000, was = Clouds.Share(x, y, Bowls, d, 0, 0.42, 0.6);
                // the wind blows 7 m/s to the west and 2.5 to the north, and where clouds form goes along at half of it
                moved += Math.Abs(was - Clouds.Share(x + east * seconds, y + north * seconds, Bowls, d, seconds, 0.42, 0.6));
                still += Math.Abs(was - Clouds.Share(x, y, Bowls, d, seconds, 0.42, 0.6));
            }
            Assert.That(still, Is.GreaterThan(1), "20 s on, the same place has another light");
            Assert.That(moved, Is.LessThan(still * 0.5), "and it is where the wind took it");
        }
    }
}
