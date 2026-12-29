using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>shade's two sides (SkyLight.Sides.cs): warm toward the sun, blue away from it, and flat snow as it was</summary>
    public class SkySidesTests
    {
        /// <summary>the sun over Vail on 15 February at 8:00 and at 16:00</summary>
        const double Morning = 10.1, Afternoon = 16.8;

        static SkyLight At(double el, Action<SkyLight> weather = null)
        {
            var l = new SkyLight(2475, 3000) { Bluebird = true };
            weather?.Invoke(l);
            l.Set(135, Math.Max(-5, el), el);
            return l;
        }

        /// <summary>the fill on a slope <paramref name="tilt"/> deg steep that faces <paramref name="turned"/> deg from the sun</summary>
        static double[] Fill(SkyLight l, double tilt, double turned, bool sides = true)
        {
            double t = tilt * Math.PI / 180, f = turned * Math.PI / 180;
            double u = Math.Cos(t), n = Math.Sin(t) * Math.Cos(f), s = Math.Sin(t) * Math.Sin(f), on = sides ? 1 : 0;
            return Enumerable.Range(0, 3).Select(c =>
            {
                double sky = l.HemiColor[c] * l.HemiIntensity, ground = SkyLight.HemiGround[c] * l.HemiIntensity;
                return (sky + ground) / 2 + (sky - ground) / 2 * u
                    + on * (l.Side[c] * n + l.SideUp[c] * u * n + l.SideAcross[c] * (n * n - s * s));
            }).ToArray();
        }

        /// <summary>snow in the shade there as displayed (0..255), with the terrain shader's tint (TerrainSnow.hlsl SHADE_TINT)</summary>
        static double[] Shown(SkyLight l, double tilt, double turned)
        {
            double[] tint = { 0.80, 0.93, 1.22 }, fill = Fill(l, tilt, turned);
            var light = Enumerable.Range(0, 3).Select(c => 0.87 * tint[c] * fill[c] / Math.PI).ToArray();
            return Scattering.ToDisplay(light, l.Exposure, new double[3]).Select(v => v * 255).ToArray();
        }

        static double[] All(SkyLight l) => l.Side.Concat(l.SideUp).Concat(l.SideAcross).ToArray();

        [Test]
        public void ShadeIsWarmTowardTheSunAndBlueAwayFromIt([Values(Morning, Afternoon)] double el)
        {
            var l = At(el);
            double[] toward = Shown(l, 30, 0), away = Shown(l, 30, 180);
            Assert.That(toward[0] - away[0], Is.GreaterThan(40), "red");
            Assert.That(toward[2] - away[2], Is.InRange(0, 20), "blue moves far less, so it is a change of hue");
            Assert.That(toward[2], Is.GreaterThan(toward[0] + 25), "shade toward the sun is still blue, not cream");
        }

        /// <summary>the light close round the sun on a plain cosine, without the harmonics: half of what clear skies measure
        /// takes red from 88 to 68 on a slope facing away at 8:00 and to 65 at 16:00, all of it to 48 and 44</summary>
        [TestCase(Morning, 48, 70), TestCase(Afternoon, 44, 68)]
        public void ASideFacingAwayLosesNoMoreThanAClearSkysSunSideGives(double el, double all, double half)
        {
            var l = At(el);
            Assert.That(Shown(l, 20, 180)[0], Is.InRange(all, half + 5));
            Assert.That(Shown(l, 30, 180)[0], Is.InRange(all, half));
        }

        [Test]
        public void ShadeIsNeverCream([Range(0, 60, 2)] double el)
        {
            var l = At(el);
            for (int tilt = 0; tilt <= 90; tilt += 10)
                for (int turned = 0; turned <= 180; turned += 15)
                {
                    var snow = Shown(l, tilt, turned);
                    Assert.That(snow[2], Is.GreaterThan(snow[0] + 5), $"{tilt} {turned}: blue over red");
                }
        }

        [Test]
        public void FlatSnowAndTheMeanRoundTheCompassKeepTheirLight(
            [Values(-3, 1, 10, 28, 45)] double el, [Values(0, 30, 90, 150)] double tilt)
        {
            var l = At(el);
            var mean = new double[3];
            for (int a = 0; a < 360; a += 10)
            {
                var one = Fill(l, tilt, a);
                for (int c = 0; c < 3; c++) mean[c] += one[c] / 36;
            }
            Assert.That(mean, Is.EqualTo(Fill(l, tilt, 0, sides: false)).Within(1e-9));
        }

        [Test]
        public void NoSideLosesMoreThanHalfOrMoreThanDoubles([Range(-20, 60, 2)] double el)
        {
            var l = At(el);
            for (int tilt = 0; tilt <= 180; tilt += 10)
                for (int turned = 0; turned <= 180; turned += 15)
                {
                    double[] now = Fill(l, tilt, turned), was = Fill(l, tilt, turned, sides: false);
                    for (int c = 0; c < 3; c++)
                        Assert.That(now[c] / was[c], Is.InRange(0.99 - SkyLight.SideMost, 2.05), $"{tilt} {turned}");
                }
        }

        [Test]
        public void TheSidesComeAndGoSmoothlyWithTheSun()
        {
            double[] before = Shown(At(-20), 60, 0);
            for (double el = -19.9; el < 45; el += 0.1)
            {
                var now = Shown(At(el), 60, 0);
                for (int c = 0; c < 3; c++) Assert.That(now[c], Is.EqualTo(before[c]).Within(8), $"sun at {el:F1}");
                before = now;
            }
        }

        [Test]
        public void NoneUnderADeckInAStormAtNightOrSwitchedOff()
        {
            Assert.That(All(At(20, l => l.Overcast = true)), Has.All.Zero, "overcast");
            Assert.That(All(At(20, l => l.Storm = true)), Has.All.Zero, "storm");
            Assert.That(All(At(-17)), Has.All.Zero, "night");
            Assert.That(All(At(20, l => l.Sides = false)), Has.All.Zero, "-noskyside");
            Assert.That(All(At(20)), Has.Some.Not.Zero);
        }

        [Test]
        public void ATreesCrownsTakeTheirShareOfTheSidesToo()
        {
            var l = At(Morning);
            double open = l.Side[0] / (l.HemiColor[0] * l.HemiIntensity);
            // crowns dim the sky more than the ground's light, so the limit on the sides' loss leaves them a little more
            l.SetCanopy(1);
            Assert.That(l.Side[0] / (l.HemiColor[0] * l.HemiIntensity), Is.EqualTo(open).Within(0.06));
            l.SetCanopy(0);
            Assert.That(All(l), Is.EqualTo(All(At(Morning))).Within(1e-12));
        }

        [Test]
        public void ATableFromTheWorkerGivesTheSameSides()
        {
            var l = new SkyLight(2475, 3000) { Bluebird = true, DeferSkyView = true };
            l.Set(135, Morning);
            Assert.That(l.SkyViewVersion, Is.Zero, "no table yet");
            Assert.That(All(l), Has.All.Zero);
            Assert.That(SpinWait.SpinUntil(l.PumpSkyView, 10000), "the worker's table landed");
            Assert.That(l.SkyViewFault, Is.Null);
            Assert.That(All(l), Is.EqualTo(All(At(Morning))).Within(1e-12));
        }
    }
}
