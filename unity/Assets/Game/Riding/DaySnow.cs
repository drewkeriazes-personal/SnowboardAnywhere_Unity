using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The day's snow from the conditions drawn (port of game/src/states/RideFrame.ts snowDay and the track fill rate in
    /// session/Session.ts): what the rider's snow model reads, how skied out the groomers are, and how fast old tracks
    /// fill in. <see cref="RideScene"/> applies them each frame, since a live clock moves the hour.
    /// </summary>
    public static class DaySnow
    {
        /// <summary>the share of a groomer skied out by mid-afternoon, by Snow conditions (TS SKIED_BASE)</summary>
        static double SkiedBase(SnowDay day) => day == SnowDay.fresh ? 0.15 : day == SnowDay.spring ? 0.7 : 0.9;

        /// <summary>
        /// how hard it is snowing now, 0..1: a storm 1, flurries 0.3. None in sunny snow: this also hides that much of the sun
        /// from the snow (SnowConditions), and it rides as its new snow says
        /// </summary>
        public static double Storm(Cover c) => c == Cover.Storm ? 1 : c == Cover.Flurries ? 0.3 : 0;

        /// <summary>
        /// The new snow (0..1) after dt s more of this weather: a storm adds 1 per 10 minutes, flurries a fifth of that,
        /// up to 1; it never melts in a session (TS RideFrame.snowDay and Session's sky.snowCover). Sunny snow adds as flurries
        /// do, but only up to <see cref="SunnySnowDepth"/>.
        /// </summary>
        public static double Grow(double snowCover, Cover c, double dt)
        {
            double most = c == Cover.SunnySnow ? SunnySnowDepth : 1, rate = c == Cover.Storm ? 600 : 3000;
            bool grows = Weather.FallingSnow(c) > 0 && snowCover < most;
            return grows ? Math.Min(most, snowCover + dt / rate) : snowCover;
        }

        /// <summary>the new snow (0..1) sunny snow stops at, New snow's 6 in: more would fill the moguls in on a long ride</summary>
        public const double SunnySnowDepth = 0.6;

        /// <summary>how much sun gets through this weather, 0..1, for the sun-side melt on the trees (TS RideFrame CLEAR)</summary>
        public static double Clear(Cover c) => ClearBy[(int)c];
        /// <summary>by <see cref="Cover"/>: off, cirrus, few, scattered, broken, overcast, flurries, storm, sunny snow</summary>
        static readonly double[] ClearBy = { 1, 1, 0.9, 0.7, 0.4, 0.1, 0.05, 0, 0.9 };

        /// <summary>how many times faster tracks and boot prints fill in while it snows (TS FILL_RATE)</summary>
        public static float TrackFillRate(Cover c) => c == Cover.Storm ? 5 : Weather.FallingSnow(c) > 0 ? 2 : 1;

        /// <summary>
        /// 0 fresh corduroy .. 1 tracked out: fresh first thing, skied out by mid-afternoon (8:30 to 15:00 on a smoothstep,
        /// from 0.15 of the day's share), and new snow covers the tracks again
        /// </summary>
        public static double Skied(double hour, SnowDay day, double snowCover)
        {
            double t = Math.Max(0, Math.Min(1, (hour - 8.5) / 6.5));
            return SkiedBase(day) * (0.15 + 0.85 * t * t * (3 - 2 * t)) * (1 - snowCover);
        }

        /// <summary>first chair, the last chair, and when the cats have the runs smooth again (local hours)</summary>
        const double FirstChair = 8.5, LastChair = 16, Groomed = 24;

        /// <summary>
        /// How far the busy groomers have bumped up, 0..1: smooth at first chair, full by the last one, and groomed out in the
        /// last hour of the day, so a running clock never drops the snow from under a rider. New snow fills the troughs, as
        /// in the mogul fields. Arcade keeps its groomers smooth.
        /// </summary>
        public static double Bumps(double hour, double snowCover, JumpMode mode) =>
            mode == JumpMode.Arcade ? 0 : Geom2D.SmoothStep(hour, FirstChair, LastChair) * (1 - Geom2D.SmoothStep(hour, Groomed - 1, Groomed)) * BumpsLeft(snowCover);

        /// <summary>how much of a bump's height new snow leaves: it fills the troughs</summary>
        public static double BumpsLeft(double snowCover) => 1 - 0.6 * snowCover;

        /// <summary>how much spring snow the terrain draws: all of it on a spring day, else none</summary>
        public static double Spring(SnowDay day) => day == SnowDay.spring ? 1 : 0;

        /// <summary>
        /// 0..1: how much of the snow on the ground a wind drags along. None on a spring day with the sun through, which wets it; a
        /// storm's own comes down dry
        /// </summary>
        public static double Dry(SnowDay day, Cover c) => day == SnowDay.spring ? 1 - Geom2D.SmoothStep(Clear(c), 0, 0.7) : 1;

        /// <summary>the top of the resort (m): the highest lift's unloading point, else the top of the pack's range</summary>
        public static double ResortTop(IEnumerable<double> liftTops, double zMax)
        {
            double top = double.NegativeInfinity;
            if (liftTops != null) foreach (double z in liftTops) top = Math.Max(top, z);
            return double.IsNegativeInfinity(top) ? zMax : top;
        }

        /// <summary>the snow under the board: the hour, storm, new snow and Snow conditions, "high up" against the resort's top</summary>
        public static void SetWorld(SnowWorld w, double hour, Cover c, double snowCover, SnowDay day, double zLow, double resortTop)
        {
            w.hour = hour;
            w.storm = Storm(c);
            w.newSnow = snowCover;
            w.day = day;
            w.zLow = zLow;
            w.zHigh = resortTop;
        }
    }
}
