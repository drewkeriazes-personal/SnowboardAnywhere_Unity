using System;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// Snow as it is on screen, 0 to 1: SnowLight's (Terrain/Shaders/TerrainSnow.hlsl) with no sheen, in the game's own light,
    /// exposure and tone curve.
    /// </summary>
    static class ScreenSnow
    {
        static readonly double[] Snow = { 0.93, 0.95, 1 }, SnowShade = { 0.72, 0.8, 0.96 }, ShadeTint = { 0.8, 0.93, 1.22 },
            Under = { 0.3, 0.48, 0.8 };

        /// <summary>
        /// the three colours of snow whose relief leans <paramref name="tilt"/> degrees to the light at <paramref name="sun"/>
        /// degrees, before the flat light takes its share; <paramref name="hidden"/> of the sky and all but
        /// <paramref name="lit"/> of the sun gone
        /// </summary>
        public static double[] Rgb(SkyLight l, Cover cover, double sun, double tilt = 0, double hidden = 0, double lit = 1)
        {
            double flat = Weather.FlatLight(cover), pull = flat * (1 - l.Shadow);
            double lean = tilt * Math.PI / 180 * (1 - 0.6 * pull), facing = Math.Max(0, Math.Sin(sun * Math.PI / 180 + lean));
            double wrapped = Math.Max(0, (Math.Sin(sun * Math.PI / 180 + lean) + 0.45) / 1.45 - facing), sky = 0.5 + 0.5 * Math.Cos(lean);
            var c = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double albedo = (SnowShade[i] + (Snow[i] - SnowShade[i]) * 0.75) * 0.97 / Math.PI; // snowTone, midway
                double fill = (l.HemiColor[i] * sky + SkyLight.HemiGround[i] * (1 - sky)) * l.HemiIntensity
                    * (1 + (ShadeTint[i] - 1) * (1 - 0.6 * flat));
                c[i] = albedo * (l.SunColor[i] * l.SunIntensity * lit * (facing + wrapped * Under[i]) + fill * (1 - hidden));
            }
            return Scattering.ToDisplay(c, l.Exposure, c);
        }

        public static double Shown(SkyLight l, Cover cover, double sun, double tilt = 0, double hidden = 0, double lit = 1)
        {
            var c = Rgb(l, cover, sun, tilt, hidden, lit);
            return (c[0] + c[1] + c[2]) / 3;
        }
    }
}
