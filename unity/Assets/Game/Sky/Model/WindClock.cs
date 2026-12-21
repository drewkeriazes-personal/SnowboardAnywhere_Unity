using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The wind above the trees, on the ride's clock in every weather: a base speed by the cloud cover times the swell of
    /// the flakes' gust curve. A placeholder until a real wind field lands; the forest sounds read it.
    /// </summary>
    public sealed class WindClock
    {
        /// <summary>the drift's largest magnitude (m/s): the gust is 1 there</summary>
        public const double DriftPeak = 5.6;

        /// <summary>seconds the clock has run</summary>
        public double Time { get; private set; }

        /// <summary>a speed that holds whatever the weather (m/s, the -windSpeed option); null follows the weather</summary>
        public double? ForcedSpeed { get; set; }

        /// <summary>the swell now, 0..1: about 0.09 in a lull to 1 at the peak, mostly a 48 s cycle</summary>
        public double Gust => Math.Min(1, Magnitude(Drift(Time)) / DriftPeak);

        /// <summary>the wind's gusting strength at clock time t (m/s): the drift's magnitude, or the forced speed</summary>
        public double SwellSpeed(double t) => ForcedSpeed ?? Magnitude(Drift(t));

        public void Advance(double dt)
        {
            if (dt > 0) Time += dt;
        }

        /// <summary>the wind over the canopy now (m/s)</summary>
        public double Speed(Cover cover) => ForcedSpeed ?? BaseSpeed(cover) * (0.6 + 0.4 * Gust);

        /// <summary>the mean of <see cref="Gust"/> over its cycles, measured over 2e6 s of the drift</summary>
        public const double MeanGust = 0.567;

        /// <summary>the day's mean wind over the canopy (m/s), for what builds up over hours (the trees shedding their snow)</summary>
        public double DaySpeed(Cover cover) => ForcedSpeed ?? MeanSpeed(cover);

        /// <summary>the mean over the gusts of <see cref="Speed"/> in this weather (m/s)</summary>
        public static double MeanSpeed(Cover cover) => BaseSpeed(cover) * (0.6 + 0.4 * MeanGust);

        /// <summary>m/s at the peak of a gust for each cover; a guess from the forest sound research, to tune by ear</summary>
        public static double BaseSpeed(Cover cover)
        {
            switch (cover)
            {
                case Cover.Scattered: return 3;
                case Cover.Broken:
                case Cover.Overcast: return 4;
                case Cover.Flurries: return 5;
                case Cover.Storm: return 8;
                default: return 2;
            }
        }

        /// <summary>the gusting drift the falling flakes ride at <paramref name="t"/> s (m/s east and north), mostly from the west</summary>
        public static (double East, double North) Drift(double t) => (3 + 2.5 * Math.Sin(0.13 * t), -1.2 * Math.Sin(0.07 * t + 1));

        static double Magnitude((double East, double North) d) => Math.Sqrt(d.East * d.East + d.North * d.North);
    }
}
