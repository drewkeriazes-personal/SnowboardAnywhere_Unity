using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Solar position (TS world/Sun.ts): the NOAA low-precision algorithm, good to about 0.5 degrees. Azimuth clockwise
    /// from north and elevation above the horizon, degrees. The clock hour is local; <c>utcOffsetHours</c> turns it to UTC.
    /// </summary>
    public static class Sun
    {
        /// <summary>the sun at a UTC calendar date (year, month 1..12, day) and local hour, at lon/lat (degrees)</summary>
        public static (double azimuth, double elevation) Position(double lonDeg, double latDeg, int year, int month, int day, double hourLocal, double utcOffsetHours)
        {
            const double rad = Math.PI / 180;
            int dayOfYear = new DateTime(year, month, day).DayOfYear;
            double hourUtc = hourLocal - utcOffsetHours;
            double gamma = 2 * Math.PI / 365 * (dayOfYear - 1 + (hourUtc - 12) / 24);
            double eqtime = 229.18 * (0.000075 + 0.001868 * Math.Cos(gamma) - 0.032077 * Math.Sin(gamma) - 0.014615 * Math.Cos(2 * gamma) - 0.040849 * Math.Sin(2 * gamma));
            double decl = 0.006918 - 0.399912 * Math.Cos(gamma) + 0.070257 * Math.Sin(gamma) - 0.006758 * Math.Cos(2 * gamma) + 0.000907 * Math.Sin(2 * gamma) - 0.002697 * Math.Cos(3 * gamma) + 0.00148 * Math.Sin(3 * gamma);
            double tst = hourUtc * 60 + eqtime + 4 * lonDeg; // true solar time, minutes
            double ha = (tst / 4 - 180) * rad; // hour angle
            double lat = latDeg * rad;
            double cosZen = Math.Sin(lat) * Math.Sin(decl) + Math.Cos(lat) * Math.Cos(decl) * Math.Cos(ha);
            double zen = Math.Acos(Clamp1(cosZen));
            // angle from due south toward the sun; morning (ha < 0) is east of south, afternoon west
            double den = Math.Cos(lat) * Math.Sin(zen);
            double a = Math.Acos(Clamp1((Math.Sin(lat) * Math.Cos(zen) - Math.Sin(decl)) / (den == 0 ? 1e-9 : den)));
            double az = ha > 0 ? Math.PI + a : Math.PI - a;
            return (az / rad, 90 - zen / rad);
        }

        /// <summary>rough UTC offset for a longitude when nothing better is known (15 degrees an hour; JS Math.round)</summary>
        public static double GuessUtcOffset(double lonDeg) => Math.Floor(lonDeg / 15 + 0.5);

        static double Clamp1(double v) => Math.Max(-1, Math.Min(1, v));
    }

    /// <summary>
    /// The sun from the Time of day (TS world/SunClock.ts): the pack's own sun, a set hour on the 15th of a month, or the
    /// live clock. <see cref="TimeParam"/> is TS <c>?time=</c> (an hour, or <c>now</c>) and wins over the setting.
    /// </summary>
    public sealed class SkyClock
    {
        /// <summary>BUG-084: the hour the snow reads on "Resort default" (the pack's sun has no hour)</summary>
        public const double ResortDefaultHour = 13;

        public enum Mode { Pack, Now, Hour }

        readonly double lon, lat, packAz, packEl;
        /// <summary>the resort's UTC offset, guessed from its longitude (h)</summary>
        public readonly double UtcOffset;

        /// <summary>the Time of day setting (TS Settings.timeOfDay; default the pack's sun) and its hour for <see cref="Mode.Hour"/></summary>
        public Mode Setting = Mode.Pack;
        public double SettingHour = 12;
        /// <summary>TS Settings.month (1..12, default 2): the season for a set hour</summary>
        public int Month = 2;
        /// <summary>TS ?time=: null for the setting, <see cref="Mode.Now"/> or <see cref="Mode.Hour"/> with <see cref="TimeHour"/></summary>
        public Mode? TimeParam;
        public double TimeHour;

        /// <summary>TS ?time= (-time): <paramref name="now"/> the live clock, else <paramref name="hour"/>, else (both unset) the setting</summary>
        public void SetTime(bool now, double? hour)
        {
            TimeParam = now ? Mode.Now : hour != null ? Mode.Hour : (Mode?)null;
            TimeHour = hour ?? 0;
        }

        public SkyClock(double lonDeg, double latDeg, double packSunAzimuth, double packSunElevation)
        {
            lon = lonDeg; lat = latDeg; packAz = packSunAzimuth; packEl = packSunElevation;
            UtcOffset = Sun.GuessUtcOffset(lon);
        }

        Mode Current => TimeParam ?? Setting;

        /// <summary>true when the sun follows the real clock</summary>
        public bool Live => Current == Mode.Now;

        /// <summary>the local hour the sun stands at (BUG-084: the snow reads the same hour)</summary>
        public double Hour(DateTime utcNow)
        {
            switch (Current)
            {
                case Mode.Pack: return ResortDefaultHour;
                case Mode.Now: return ((utcNow.Hour + utcNow.Minute / 60.0 + UtcOffset) % 24 + 24) % 24;
                default: return TimeParam == Mode.Hour ? TimeHour : SettingHour;
            }
        }

        /// <summary>the sun to draw (TS SunClock.apply): azimuth and elevation (at least -5) in degrees. A set hour uses the
        /// 15th of <see cref="Month"/> in <paramref name="utcNow"/>'s year; the live clock uses today's UTC date.</summary>
        public (double azimuth, double elevation) SunAt(DateTime utcNow)
        {
            if (Current == Mode.Pack) return (packAz, packEl);
            var (y, m, d) = Current == Mode.Now ? (utcNow.Year, utcNow.Month, utcNow.Day) : (utcNow.Year, Month, 15);
            var p = Sun.Position(lon, lat, y, m, d, Hour(utcNow), UtcOffset);
            return (p.azimuth, Math.Max(-5, p.elevation));
        }
    }
}
