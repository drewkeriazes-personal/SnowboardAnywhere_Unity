using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Golden hour past TS: under a clear sky, as the sun drops from 10 deg to 5 deg, its colour may depart from neutral
    /// by up to <see cref="GoldenTintMax"/> (TS caps it at <see cref="SunTintMax"/> at every height), its light stays
    /// up to <see cref="GoldenBoost"/> times stronger than TS's fade, and the exposure holds at the day's. TS's cap and
    /// fade left sunlit snow at 5 deg a neutral grey, about sRGB (160, 155, 155); photos of snow under a low sun
    /// (Carol Highsmith's Telluride sunset, the Flatirons winter sunrise on Wikimedia Commons) show it salmon to
    /// orange-pink and near the midday white, beside blue shade. With these numbers a slope facing the sun reads about
    /// (217, 196, 171) at 5 deg and (180, 146, 129) at 2 deg, its shade (98, 104, 114) to (73, 79, 93). The look fades out between
    /// 1 deg and -1 deg, so the twilight under the horizon stays TS's.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>the most the sun's colour may depart from neutral at a full golden hour</summary>
        public const double GoldenTintMax = 0.8;
        /// <summary>the extra share of TS's sun intensity at a full golden hour</summary>
        public const double GoldenBoost = 2.5;
        const double DayExposure = 0.75;

        /// <summary>how far into golden hour a sun at <paramref name="elevationDeg"/> is: 0 above 10 deg and below -1 deg, 1 from 1 to 5 deg</summary>
        public static double GoldenOf(double elevationDeg) =>
            (1 - Geom2D.SmoothStep(elevationDeg, 5, 10)) * Geom2D.SmoothStep(elevationDeg, -1, 1);

        void ApplyGolden(double elevationDeg)
        {
            double g = GoldenOf(elevationDeg);
            if (g <= 0) return;
            Array.Copy(AtmoSunColor, SunColor, 3);
            CapTint(SunColor, SunTintMax + (GoldenTintMax - SunTintMax) * g);
            SunIntensity *= 1 + GoldenBoost * g;
            Exposure += (DayExposure - Exposure) * g;
        }
    }
}
