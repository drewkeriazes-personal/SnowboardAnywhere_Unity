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
    /// The day can run: at <see cref="Speed"/> game hours a real hour the ride's <see cref="Advance"/> moves the hour on
    /// from where the setting (or -time) started it, and a new start hour restarts the run. Everything that asks what hour
    /// it is (the sun, the day's snow, the trees) asks this clock.
    /// </summary>
    public sealed class SkyClock
    {
        /// <summary>BUG-084: the hour the snow reads on "Resort default" (the pack's sun has no hour)</summary>
        public const double ResortDefaultHour = 13;
        /// <summary>the Golden hour preset's evening sun (deg): inside photography's -4 to 6 deg band, and high enough to light
        /// the groomers, since ridges past the shadow map cast no shadow</summary>
        public const double GoldenHourElevation = 5;
        /// <summary>the Night preset's sun (deg): the end of astronomical twilight</summary>
        public const double NightElevation = -18;

        /// <summary>TS's lowest drawn sun (deg): its sky and light stop here; the night below is SkyLight's</summary>
        public const double SunFloor = -5;

        public enum Mode { Pack, Now, Hour }

        /// <summary>a Time of day preset solved from the resort's sun rather than a fixed hour</summary>
        public enum Preset { None, GoldenHour, Night }

        readonly double lon, lat, packAz, packEl;
        /// <summary>the resort's UTC offset, guessed from its longitude (h)</summary>
        public readonly double UtcOffset;

        Mode setting = Mode.Pack;
        double settingHour = 12;
        /// <summary>game hours the running day has added to its start hour</summary>
        double run;

        /// <summary>the Time of day setting (TS Settings.timeOfDay; default the pack's sun); a change restarts the day it starts</summary>
        public Mode Setting
        {
            get => setting;
            set { if (setting != value) { setting = value; RestartUnderSetting(); } }
        }

        /// <summary>the hour for <see cref="Mode.Hour"/>; a change restarts the day</summary>
        public double SettingHour
        {
            get => settingHour;
            set { if (settingHour != value) { settingHour = value; RestartUnderSetting(); } }
        }

        /// <summary>a new start from the setting restarts the day, unless -time is over it (and starts the day instead)</summary>
        void RestartUnderSetting() { if (TimeParam == null) run = 0; }

        /// <summary>back to the hour the day started from, whatever has run since</summary>
        public void RestartDay() => run = 0;

        /// <summary>TS Settings.month (1..12, default 2): the season for a set hour</summary>
        public int Month = 2;
        /// <summary>TS ?time=: null for the setting, <see cref="Mode.Now"/> or <see cref="Mode.Hour"/> with <see cref="TimeHour"/></summary>
        public Mode? TimeParam { get; private set; }
        public double TimeHour { get; private set; }
        /// <summary>an hour held over the day without stopping it (the replay viewer's), or null</summary>
        public double? HeldHour;
        /// <summary>game hours a real hour the day runs at: 0 holds the sun (Settings > Clock); the live clock ignores it</summary>
        public double Speed;

        /// <summary>TS ?time= (-time): <paramref name="now"/> the live clock, else <paramref name="hour"/>, else the setting</summary>
        public void SetTime(bool now, double? hour)
        {
            TimeParam = now ? Mode.Now : hour != null ? Mode.Hour : (Mode?)null;
            TimeHour = hour ?? 0;
            run = 0;
        }

        public SkyClock(double lonDeg, double latDeg, double packSunAzimuth, double packSunElevation)
        {
            lon = lonDeg; lat = latDeg; packAz = packSunAzimuth; packEl = packSunElevation;
            UtcOffset = Sun.GuessUtcOffset(lon);
        }

        Mode Current => TimeParam ?? Setting;

        /// <summary>true when the sun follows the real clock</summary>
        public bool Live => Current == Mode.Now && HeldHour == null;

        /// <summary>true when the day moves on its own speed (not the live clock, not held)</summary>
        public bool Running => Speed > 0 && Current != Mode.Now && HeldHour == null;

        /// <summary>the day hours a real second moves: 0 when the clock stands, 1/3600 on the live clock</summary>
        public double HoursPerSecond => Live ? 1 / 3600.0 : Running ? Speed / 3600 : 0;

        /// <summary>
        /// A frame of the ride: the running day moves on <paramref name="seconds"/> (real s). Returns the day hours that
        /// passed, the live clock's included (0 for a bad or non-positive step, or a clock that stands).
        /// </summary>
        public double Advance(double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return 0;
            double h = seconds * HoursPerSecond;
            if (Running) run += h;
            return h;
        }

        /// <summary>the pack's own sun is drawn (Resort default, before the day has moved): it has no hour to show</summary>
        public bool OnPackSun => PackSun;

        bool PackSun => Current == Mode.Pack && HeldHour == null && run == 0 && !Running;

        /// <summary>the local hour the sun stands at, 0..24 (BUG-084: the snow reads the same hour)</summary>
        public double Hour(DateTime utcNow)
        {
            if (HeldHour is double held) return held;
            double h;
            switch (Current)
            {
                case Mode.Pack: h = ResortDefaultHour; break;
                case Mode.Now: return ((utcNow.Hour + utcNow.Minute / 60.0 + UtcOffset) % 24 + 24) % 24;
                default: h = TimeParam == Mode.Hour ? TimeHour : SettingHour; break;
            }
            return run == 0 ? h : ((h + run) % 24 + 24) % 24;
        }

        /// <summary>the hour a replay or a saved shot should keep: null on the pack's sun and the live clock</summary>
        public double? FixedHour(DateTime utcNow) => PackSun || Live ? (double?)null : Hour(utcNow);

        /// <summary>the sun to draw (TS SunClock.apply): azimuth and elevation (at least -5) in degrees. A set hour uses the
        /// 15th of <see cref="Month"/> in <paramref name="utcNow"/>'s year; the live clock uses today's UTC date.</summary>
        public (double azimuth, double elevation) SunAt(DateTime utcNow)
        {
            var (az, el) = TrueSunAt(utcNow);
            return PackSun ? (az, el) : (az, Math.Max(SunFloor, el));
        }

        /// <summary>the sun as <see cref="SunAt"/> without TS's floor at -5 deg: how far below the horizon it really is</summary>
        public (double azimuth, double elevation) TrueSunAt(DateTime utcNow)
        {
            if (PackSun) return (packAz, packEl);
            var (y, m, d) = Live ? (utcNow.Year, utcNow.Month, utcNow.Day) : (utcNow.Year, Month, 15);
            return Sun.Position(lon, lat, y, m, d, Hour(utcNow), UtcOffset);
        }

        /// <summary>the hour <paramref name="p"/> stands for on the 15th of <see cref="Month"/> at this resort</summary>
        public double PresetHour(Preset p, int year) =>
            p == Preset.Night ? EveningHour(NightElevation, year) : EveningHour(GoldenHourElevation, year);

        /// <summary>
        /// The first local hour after noon the sun is down to <paramref name="elevation"/> (deg), to the minute; where it
        /// never gets that low (a high summer), the hour of the lowest sun; where noon is already lower, noon.
        /// </summary>
        public double EveningHour(double elevation, int year)
        {
            const double step = 1 / 6.0;
            double El(double h) => Sun.Position(lon, lat, year, Month, 15, h, UtcOffset).elevation;
            double prev = 12, lowH = 12, low = El(12);
            if (low <= elevation) return 12;
            for (double h = 12 + step; h <= 36 + 1e-9; h += step)
            {
                double e = El(h);
                if (e <= elevation)
                {
                    double a = prev, b = h;
                    for (int i = 0; i < 20; i++) { double m = (a + b) / 2; if (El(m) <= elevation) b = m; else a = m; }
                    return b % 24;
                }
                if (e < low) { low = e; lowH = h; }
                prev = h;
            }
            return lowH % 24;
        }
    }
}
