using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The night past TS's floor (TS stops the sun at -5 deg, where the snow is near black): from -6 deg of sun (the end
    /// of civil twilight) to -16 deg the light hands over to a full moon opposite the sun, the eye adapts, the sky and the
    /// fog go to a dark blue and the stars come out. Every night has the moon: a moonless night is real but unreadable,
    /// and the rider has to see the terrain ahead. Numbers are set from display values (Scattering.ToDisplay at the night
    /// exposure): moonlit snow about sRGB (55, 65, 90), its shade (8, 14, 33), the zenith (7, 13, 29); the terrain shader lifts the snow above that.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>the moon's light at full night (three.js units, before the weather), and its colour (linear, max 1)</summary>
        public const double MoonIntensity = 0.5;
        static readonly double[] MoonColor = { 0.6, 0.72, 1.0 };
        /// <summary>the sky fill at full night, and its colour</summary>
        const double NightHemi = 0.16;
        static readonly double[] NightHemiColor = { 0.3, 0.42, 1.0 };
        /// <summary>the exposure the dark-adapted eye reaches (the day's at a high sun)</summary>
        const double NightExposure = 0.75;
        /// <summary>the night sky's radiance (renderer units before exposure) at the zenith and the horizon</summary>
        public static readonly double[] NightZenith = { 0.012, 0.018, 0.04 }, NightHorizon = { 0.028, 0.038, 0.08 };
        /// <summary>an overcast deck or the storm's grey at full night: this share of the day's (a moonlit cloud)</summary>
        const double NightCloud = 0.16;

        /// <summary>0 by day to 1 at full night: the moonlight's share and how far the sky has gone dark</summary>
        public double Night { get; private set; }
        /// <summary>the full moon: azimuth (clockwise from north) and elevation, degrees, while <see cref="Night"/> is above 0</summary>
        public double MoonAzimuth { get; private set; }
        public double MoonElevation { get; private set; }
        /// <summary>the moon's direction in three.js world (toward it)</summary>
        public readonly double[] MoonDirThree = new double[3];

        /// <summary>how far into the night a sun at <paramref name="trueElevationDeg"/> is: 0 above -6 deg, 1 below -16</summary>
        public static double NightOf(double trueElevationDeg) => 1 - Geom2D.SmoothStep(trueElevationDeg, -16, -6);

        void ApplyNight(double sunAzimuthDeg, double sunElevationDeg)
        {
            double n = Night;
            // a full moon stands opposite the sun, as high as the sun is low
            MoonAzimuth = (sunAzimuthDeg + 180) % 360;
            MoonElevation = Math.Min(89, -sunElevationDeg);
            double az = MoonAzimuth * Math.PI / 180, el = MoonElevation * Math.PI / 180;
            Rgb(MoonDirThree, Math.Sin(az) * Math.Cos(el), Math.Sin(el), -Math.Cos(az) * Math.Cos(el));
            // the main light turns to the moon: the sun gives none below -2 deg, and the moon none above -6
            Array.Copy(MoonDirThree, LightDirThree, 3);
            Rgb(LightDirPack, MoonDirThree[0], -MoonDirThree[2], MoonDirThree[1]);
            double weather = Storm ? 0.18 : Overcast ? 0.2 : 1;
            SunIntensity = MoonIntensity * n * Clamp01(MoonElevation / 8) * weather;
            Array.Copy(MoonColor, SunColor, 3);
            HemiIntensity = Lerp(HemiIntensity, NightHemi, n);
            for (int i = 0; i < 3; i++) HemiColor[i] = Lerp(HemiColor[i], NightHemiColor[i], n);
            Exposure = Lerp(Exposure, NightExposure, n);

            // the fog ring, the haze and the clouds' greys to the night horizon, at the exposure now
            var horizon = Scattering.ToDisplay(NightHorizon, Exposure, new double[3]);
            for (int i = 0; i < 5; i++)
                for (int c = 0; c < 3; c++)
                {
                    int k = 8 + i * 4 + c;
                    double target = Storm || (Overcast && Deck[3] > 0) ? Atmo[k] * NightCloud : horizon[c];
                    Atmo[k] = (float)Lerp(Atmo[k], target, n);
                }
            for (int c = 0; c < 3; c++)
            {
                double target = Storm || Deck[3] > 0 ? Atmo[36 + c] * NightCloud : horizon[c];
                Atmo[36 + c] = (float)Lerp(Atmo[36 + c], target, n);
                Deck[c] = Lerp(Deck[c], Deck[c] * NightCloud, n);
                HazeDisplay[c] = Lerp(HazeDisplay[c], horizon[c], n);
            }
        }

        /// <summary>the stars' strength 0..1: the night, but none through an overcast deck or a storm</summary>
        public double Stars => Storm || Deck[3] > 0 ? 0 : Night;
    }
}
