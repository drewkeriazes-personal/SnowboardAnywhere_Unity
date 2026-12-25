using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// Sunlit snow through the game's own tone curve (Scattering.ToDisplay) at every sun height: it stays under white, and
    /// the light a rib or a clod takes off it still shows. A curve has no hard clip at 1, so the second is what gives first.
    /// </summary>
    public class SnowToneTests
    {
        /// <summary>the brightest snow and the steepest groomer the sun can face (deg)</summary>
        const double Albedo = 0.9, Slope = 25;

        static SkyLight At(double el, Action<SkyLight> set = null)
        {
            var l = new SkyLight(2475, 3000) { Bluebird = true };
            set?.Invoke(l);
            l.Set(180, el);
            return l;
        }

        /// <summary>the displayed green (0..255) of snow on a run facing the sun, with a share of the sun on it</summary>
        static double Shown(SkyLight l, double el, double sun = 1)
        {
            double facing = Math.Cos(Math.Max(0, 90 - el - Slope) * Math.PI / 180) * sun;
            var r = new double[3];
            for (int i = 0; i < 3; i++)
                r[i] = Albedo * (l.SunColor[i] * l.SunIntensity * facing + l.HemiColor[i] * l.HemiIntensity) / Math.PI;
            return 255 * Scattering.ToDisplay(r, l.Exposure, new double[3])[1];
        }

        /// <summary>what a groove with a fifth less sun is darker by, in display steps</summary>
        static double Groove(SkyLight l, double el) => Shown(l, el) - Shown(l, el, 0.8);

        [Test]
        public void SunlitSnowIsNeverWhite([Range(2, 60, 2)] int el)
        {
            var l = At(el);
            Assert.That(Shown(l, el), Is.LessThan(230), "room above sunlit snow for its sheen and sparkle");
            Assert.That(Groove(l, el), Is.GreaterThan(5.9), "its ribs and grain show");
        }

        [Test]
        public void HighSunSnowIsStillBrightAndKeepsItsShade([Values(28, 33, 38)] int el)
        {
            SkyLight now = At(el), ts = At(el, l => l.Midday = l.LowSun = false);
            Assert.That(Shown(now, el), Is.GreaterThan(Shown(ts, el)), "no greyer than TS's");
            Assert.That(Shown(now, el) - Shown(now, el, 0), Is.GreaterThan(1.15 * (Shown(ts, el) - Shown(ts, el, 0))), "sun over shade");
            // a tree's or a rock's sunlit side, before the tone curve
            Assert.That(now.SunIntensity * now.Exposure, Is.GreaterThan(1.2 * ts.SunIntensity * ts.Exposure), "trees do not go dark");
        }
    }
}
