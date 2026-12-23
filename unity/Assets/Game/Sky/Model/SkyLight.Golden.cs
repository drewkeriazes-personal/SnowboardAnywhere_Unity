using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The low sun past TS, under a clear sky: warm bright snow facing the sun, clear blue shade. A 12 deg sun puts 1.5 to
    /// 2 times the open sky's light on flat snow; TS had it at half the sky's, so snow went grey-blue and its grain and
    /// ribs flat. The look is full from 1 to 10 deg and gone by 26, under the lowest winter noon (27), and fades out from 1 to
    /// -1 deg, so the twilight stays TS's.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>the most the sun's colour may depart from neutral at a full golden hour (TS: <see cref="SunTintMax"/>)</summary>
        public const double GoldenTintMax = 0.8;
        /// <summary>the extra share of TS's sun intensity at a full golden hour</summary>
        public const double GoldenBoost = 2.5;
        /// <summary>the sky's fill at a full golden hour: its light as a share of TS's, and its colour, the blue overhead</summary>
        const double GoldenFill = 0.95;
        static readonly double[] GoldenShade = { 0.7, 0.84, 1 };
        const double DayExposure = 0.75;
        /// <summary>false draws the low sun as it was: the look gone by 10 deg, the fill TS's, for a before still</summary>
        public bool LowSun = true;

        /// <summary>how far into golden hour a sun at <paramref name="elevationDeg"/> is</summary>
        public static double GoldenOf(double elevationDeg) => Golden(elevationDeg, 10, 26);

        static double Golden(double elevationDeg, double full, double gone) =>
            (1 - Geom2D.SmoothStep(elevationDeg, full, gone)) * Geom2D.SmoothStep(elevationDeg, -1, 1);

        void ApplyGolden(double elevationDeg)
        {
            double g = LowSun ? GoldenOf(elevationDeg) : Golden(elevationDeg, 5, 10);
            if (g <= 0) return;
            Array.Copy(AtmoSunColor, SunColor, 3);
            CapTint(SunColor, SunTintMax + (GoldenTintMax - SunTintMax) * g);
            SunIntensity *= 1 + GoldenBoost * g;
            Exposure += (DayExposure * SnowExposureAt(elevationDeg) - Exposure) * g;
            if (!LowSun) return;
            HemiIntensity *= Lerp(1, GoldenFill, g);
            for (int i = 0; i < 3; i++) HemiColor[i] = Lerp(HemiColor[i], GoldenShade[i], g);
        }
    }
}
