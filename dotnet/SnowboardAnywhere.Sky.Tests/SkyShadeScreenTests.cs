using System;
using System.Numerics;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// How much darker the sky's shade makes snow on screen, by the game's own light, exposure and tone curve: the numbers that
    /// decide whether a rider sees himself stand on it. The snow is SnowLight's (Terrain/Shaders/TerrainSnow.hlsl), flat, with no sheen.
    /// </summary>
    public sealed class SkyShadeScreenTests
    {
        static readonly double[] Snow = { 0.93, 0.95, 1 }, SnowShade = { 0.72, 0.8, 0.96 }, ShadeTint = { 0.8, 0.93, 1.22 },
            Under = { 0.3, 0.48, 0.8 };

        /// <summary>the mean of the snow's three screen values with this share of the sky's light gone, sun at <paramref name="sun"/> degrees</summary>
        static double Shown(Cover cover, double hidden, double sun = 37.35)
        {
            var light = new SkyLight(2500, 3000);
            Weather.Set(light, cover, false);
            light.Set(174, sun);
            double up = light.LightDirPack[2], wrapped = Math.Max(0, (up + 0.45) / 1.45 - up), flat = Weather.FlatLight(cover);
            var c = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double albedo = (SnowShade[i] + (Snow[i] - SnowShade[i]) * 0.75) * 0.97 / Math.PI; // snowTone, midway
                double fill = light.HemiColor[i] * light.HemiIntensity * (1 + (ShadeTint[i] - 1) * (1 - 0.6 * flat));
                c[i] = albedo * (light.SunColor[i] * light.SunIntensity * (up + wrapped * Under[i]) + fill * (1 - hidden));
            }
            Scattering.ToDisplay(c, light.Exposure, c);
            return (c[0] + c[1] + c[2]) / 3;
        }

        /// <summary>percent darker on screen where things hide this share of the sky's light</summary>
        static double Darker(double hidden, double strength = SkyShade.Strength, Cover cover = Cover.Overcast, double sun = 37.35) =>
            100 * (1 - Shown(cover, SkyShade.Drawn(hidden, strength), sun) / Shown(cover, 0, sun));

        static double Beside(double fromEdge, bool crouched = false, float lift = 0)
        {
            var shade = new RiderShade();
            shade.Set(RiderShadeTests.Pose(crouched, lift), Vector3.Zero, Vector3.UnitY);
            return SkyShade.Dark * shade.Share(new Vector3(0, 0, (float)(0.14 + fromEdge)), Vector3.UnitY);
        }

        static double Crown(double crownsOut) => SkyShade.CrownDark * SkyShade.Tree(2 * crownsOut, 2, 0.4, 20);

        [Test]
        public void TheModelledSnowIsTheStillsSnow() =>
            // Vail, noon, overcast: about (200, 204, 209) round the rider
            Assert.AreEqual(204 / 255.0, Shown(Cover.Overcast, 0), 0.02);

        [Test]
        public void UnderAGreySkyHeIsSeenToStandOnTheSnow()
        {
            Assert.That(Darker(Beside(0.03)), Is.InRange(14, 21), "within a hand of the board");
            Assert.That(Darker(Beside(0.5)), Is.InRange(6, 10), "half a metre off");
            Assert.That(Darker(Beside(2)), Is.LessThan(1.5), "gone by 2 m");
            Assert.That(Darker(Beside(0, true, 2)), Is.InRange(5.5, 8.5), "crouched, 2 m up: soft, and there to land on");
            Assert.That(Darker(Crown(0.6)), Is.InRange(19, 26), "under a spruce's crown");
        }

        [Test]
        public void TheToneCurveIsWhyLifeIsTooFaint()
        {
            Assert.That(Darker(0.12, 1), Is.LessThan(3.5), "12 % less light is under a third of that on screen");
            Assert.That(Darker(Beside(0.5), 1), Is.LessThan(2.5), "and he floats");
        }

        [Test]
        public void StrengthLiftsTheFaintAndLeavesTheDark()
        {
            foreach (double hidden in new[] { 0, 0.05, 0.3, SkyShade.Dark, 1 })
                Assert.AreEqual(hidden, SkyShade.Drawn(hidden, 1), 1e-12, "1 is life");
            Assert.AreEqual(SkyShade.Dark, SkyShade.Drawn(SkyShade.Dark, 5), 1e-12);
            Assert.AreEqual(0.01, SkyShade.Drawn(0.002, 5), 2e-4, "five times over where it is faint");
            foreach (double strength in new[] { 0, 0.5, 2, 5, 20 })
            {
                double last = 0;
                for (double hidden = 0.01; hidden <= 1; hidden += 0.01)
                {
                    double now = SkyShade.Drawn(hidden, strength);
                    Assert.That(now, strength > 0 ? Is.GreaterThan(last) : Is.Zero, $"{hidden:F2} at {strength}");
                    Assert.That(now, Is.LessThanOrEqualTo(1));
                    last = now;
                }
            }
        }

        [Test]
        public void TheTable()
        {
            void Row(string name, double hidden) => TestContext.WriteLine($"| {name} | {100 * hidden:F0} % | {Darker(hidden, 1):F1} % | "
                + $"{Darker(hidden):F1} % | {Darker(hidden, SkyShade.Strength, Cover.Storm):F1} % | {Darker(hidden, SkyShade.Strength, Cover.Overcast, 8):F1} % |");
            foreach (bool crouched in new[] { false, true })
                foreach (double off in new[] { 0, 0.03, 0.1, 0.25, 0.5, 1, 2 }) Row($"{(crouched ? "crouched" : "standing")} {off} m", Beside(off, crouched));
            foreach (double off in new[] { 0, 0.5, 1, 2 }) Row($"2 m up, {off} m", Beside(off, true, 2));
            foreach (double off in new[] { 0, 0.6, 1.0, 1.5, 2, 3 }) Row($"spruce, {off} crowns", Crown(off));
            foreach (double off in new[] { 0, 0.1, 0.5, 1, 2 }) Row($"tower, {off} m", SkyShade.Dark * SkyShade.Post(0.4 + off, 0.4, 12));
            foreach (double off in new[] { 0.01, 0.1, 0.25, 0.5, 1 }) Row($"box, {off} m", SkyShade.Dark * SkyShade.Wall(off, -3, 3, 0.4));
            foreach (double off in new[] { 0, 0.25, 0.5, 1 })
                Row($"rail, {off} m", SkyShade.Dark * BuiltShape.Pipe(0, 0, 0.5, 6, 0, 0.5, 0.05).Share(3, off));
        }
    }
}
