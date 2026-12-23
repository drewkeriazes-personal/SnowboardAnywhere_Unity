using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>the clear midday (SkyLight.Midday.cs): sunlit snow stands over its sky, and no other light moves</summary>
    public class MiddayTests
    {
        static readonly double[] Luma = { 0.2126, 0.7152, 0.0722 };

        static SkyLight At(double el, bool midday = true, Action<SkyLight> weather = null)
        {
            var l = new SkyLight(2475, 3000) { Bluebird = true, Midday = midday };
            weather?.Invoke(l);
            l.Set(180, el);
            return l;
        }

        /// <summary>flat snow's radiance (albedo 0.86) over the sky's 5 to 10 deg up across the sun, both before exposure</summary>
        static double SnowOverSky(SkyLight l, double el)
        {
            double snow = 0, sky = 0, up = 7.5;
            int row = (int)((0.5 + 0.5 * Math.Sqrt(up / 90)) * Scattering.SkyH), at = (row * Scattering.SkyW + Scattering.SkyW / 2) * 4;
            for (int i = 0; i < 3; i++)
            {
                double sun = l.SunColor[i] * l.SunIntensity * Math.Sin(el * Math.PI / 180), fill = l.HemiColor[i] * l.HemiIntensity;
                snow += Luma[i] * 0.86 * (sun + fill) / Math.PI;
                sky += Luma[i] * l.SkyView[at + i];
            }
            return snow / sky;
        }

        [TestCase(28), TestCase(35), TestCase(40)]
        public void SunlitSnowIsThreeToFiveTimesItsSky(double el)
        {
            Assert.That(SnowOverSky(At(el), el), Is.InRange(3.0, 5.6));
            Assert.That(SnowOverSky(At(el, midday: false), el), Is.LessThan(2.1), "TS's midday is what this moves");
        }

        [Test]
        public void OtherLightsKeepTheirs()
        {
            void Same(double el, Action<SkyLight> weather)
            {
                SkyLight a = At(el, true, weather), b = At(el, false, weather);
                Assert.That(a.SunIntensity, Is.EqualTo(b.SunIntensity).Within(1e-12), $"sun at {el}");
                Assert.That(a.Atmo, Is.EqualTo(b.Atmo), $"haze at {el}");
            }
            Same(12, null); // golden hour and the low sun
            Same(3, null);
            Same(35, l => l.Overcast = true);
            Same(35, l => l.Storm = true);
        }

        [Test]
        public void SwitchingTheMiddayRebuildsTheSky()
        {
            var l = At(35);
            float lit = l.SkyView[(Scattering.SkyH - 1) * Scattering.SkyW * 4 + 2];
            l.Midday = false; l.Set(180, 35);
            Assert.That(l.SkyView[(Scattering.SkyH - 1) * Scattering.SkyW * 4 + 2], Is.GreaterThan(lit * 1.3f));
        }
    }
}
