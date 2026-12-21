using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>One frame's wind levels for the <see cref="WindBed"/>: what <see cref="ForestMix.Of"/> returns</summary>
    public readonly struct ForestLevels
    {
        public ForestLevels(double earGain, double earCutoff, double squall, double soughGain, double soughCentre, double darkCutoff)
        {
            EarGain = earGain;
            EarCutoff = earCutoff;
            Squall = squall;
            SoughGain = soughGain;
            SoughCentre = soughCentre;
            DarkCutoff = darkCutoff;
        }

        /// <summary>the wind round the head in the open, at the ear</summary>
        public double EarGain { get; }
        /// <summary>Hz: the ear wind's lowpass</summary>
        public double EarCutoff { get; }
        /// <summary>0..1: how far the 3 Hz squall swings the ear wind (none below 5 m/s)</summary>
        public double Squall { get; }
        /// <summary>the boughs overhead, before the swell</summary>
        public double SoughGain { get; }
        /// <summary>Hz: the needle band's centre</summary>
        public double SoughCentre { get; }
        /// <summary>Hz: the lowpass over the sough, lower under a snow-laden canopy</summary>
        public double DarkCutoff { get; }
    }

    /// <summary>
    /// The mix of the wind you hear, as a pure function of the stand at the listener, the wind over the canopy and the
    /// snow on the boughs (docs/research/forest-sound.md 3.1 and 3.2). The open wind falls away with the square of the
    /// stand, as the wind speed falls about tenfold into a forest; the sough rises with the stand and the wind.
    /// </summary>
    public static class ForestMix
    {
        /// <summary>the ear wind's ceiling, reached at about 8 m/s</summary>
        public const double EarCap = 0.2;
        /// <summary>the sough in a closed stand at full wind on bare boughs: under the board at speed, the main sound at rest</summary>
        public const double SoughPeak = 0.1;
        /// <summary>m/s over the canopy: the sough is full from here</summary>
        public const double FullWind = 8;
        /// <summary>m/s: the ear wind starts to squall at SquallFrom and swings fully from SquallFull</summary>
        public const double SquallFrom = 5, SquallFull = 8;
        /// <summary>
        /// Hz per m/s: a needle 1.5 mm thick shedding at a Strouhal number near 0.2 (f = 0.2 U / d), clamped to the band a
        /// pine sough sits in
        /// </summary>
        public const double NeedleHzPerMs = 130, SoughLow = 300, SoughHigh = 1600;
        /// <summary>Hz: the sough's lowpass on bare boughs, and how far a full load of snow lowers it (stiffer, damped needles)</summary>
        public const double BrightCutoff = 4000, SnowDarkening = 2000;
        /// <summary>how much a full load of snow quiets the sough</summary>
        public const double SnowHush = 0.4;

        /// <summary>
        /// The levels for <paramref name="stand"/> (0 open .. 1 closed), <paramref name="windSpeed"/> (m/s over the canopy) and
        /// <paramref name="load"/> (0 bare .. 1 laden boughs). A NaN or infinite input reads as 0; stand and load clamp to 0..1.
        /// </summary>
        public static ForestLevels Of(double stand, double windSpeed, double load)
        {
            stand = Unit(stand);
            load = Unit(load);
            double u = double.IsFinite(windSpeed) ? Math.Max(0, windSpeed) : 0, open = 1 - stand;
            return new ForestLevels(
                Math.Min(EarCap, 0.003 * u * u) * open * open, // dynamic pressure grows with U^2
                EarCutoff(u),
                Geom2D.SmoothStep(u, SquallFrom, SquallFull),
                SoughPeak * stand * Math.Pow(Math.Min(1, u / FullWind), 1.5) * (1 - SnowHush * load),
                SoughCentre(u),
                BrightCutoff - SnowDarkening * load);
        }

        /// <summary>Hz: the ear wind's lowpass at <paramref name="u"/> m/s</summary>
        public static double EarCutoff(double u) => 150 + 20 * u;

        /// <summary>Hz: the needle band's centre at <paramref name="u"/> m/s</summary>
        public static double SoughCentre(double u) => Math.Min(SoughHigh, Math.Max(SoughLow, NeedleHzPerMs * u));

        static double Unit(double v) => double.IsFinite(v) ? Math.Min(1, Math.Max(0, v)) : 0;
    }
}
