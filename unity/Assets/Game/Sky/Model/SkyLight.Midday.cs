using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Clear midday past TS: sunlit snow stands well over the sky above the horizon. Snow under a 40 deg sun has about
    /// 20,000 cd/m2 (75,000 lux at albedo 0.85) and a clear sky 5 to 10 deg up 4,000 to 7,000, a ratio of 3 to 5; TS had them
    /// nearly level, and the sun under twice the sky's light on flat snow where a clear day has it 3 to 4 times. That left
    /// the snow grey against its sky. The look comes in from 14 to 28 deg of sun (a winter noon stands at 27 to 40), as
    /// the low sun's goes (SkyLight.Golden.cs), and a deck or a storm keeps its own light.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>
        /// the sky's radiance (red, green, blue) and the sun's light at a full midday, as shares of TS's. Blue keeps more:
        /// dimmed evenly, TS's pale horizon turns a murky green. TS's extra saturation under a high sun goes with it (Grade):
        /// on a darker sky it took the red to 0. Photos from 2,300 to 3,200 m in February near noon (Val Thorens, Wikimedia
        /// Commons) have the sky 25 deg up at about sRGB (42, 82, 178) to (53, 89, 161), and snow 8 to 10 times as bright
        /// </summary>
        static readonly double[] MiddaySky = { 0.65, 0.66, 0.8 };
        public const double MiddaySun = 1.55;
        /// <summary>
        /// the exposure under a high sun, a share of the low sun's: the tone curve flattens toward white, and sunlit snow
        /// at TS's 0.75 stood where ribs and grain showed as next to nothing. A meter set for snow does the same. The sun's
        /// extra light is more than this takes, so trees and rock stay as bright as TS's
        /// </summary>
        const double SnowExposure = 0.62 / 0.75;
        /// <summary>false draws TS's midday, for a before still</summary>
        public bool Midday = true;

        /// <summary>how far into the clear midday look a sun at <paramref name="elevationDeg"/> is: 0 to 14 deg, 1 from 28 deg</summary>
        public static double MiddayOf(double elevationDeg) => Geom2D.SmoothStep(elevationDeg, 14, 28);

        double MiddayAt(double elevationDeg) => Midday ? MiddayOf(elevationDeg) : 0;

        /// <summary>added to the low sun's gain, not on top of it: the two overlap from 14 to 26 deg</summary>
        /// <param name="tsSun">TS's sun intensity, before either gain</param>
        void ApplyMidday(double elevationDeg, double tsSun) => SunIntensity += tsSun * (MiddaySun - 1) * MiddayAt(elevationDeg);

        /// <summary>from 14 to 20 deg of sun; under that the snow is lit at a slant and has room</summary>
        double SnowExposureAt(double elevationDeg) =>
            Midday ? Lerp(1, SnowExposure, Geom2D.SmoothStep(elevationDeg, 14, 20)) : 1;
    }
}
