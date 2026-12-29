using System;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// Which of the day's ski lines are on the mountain: the ones ridden since the lifts opened or a storm last filled them in,
    /// whichever came later.
    /// </summary>
    public sealed class SkiLineDay
    {
        double _filled, _last;

        /// <summary>
        /// The share of the day's lines ridden by an hour, 0 to 1: none before first chair, over a quarter an hour later (a
        /// powder morning goes fast), all by mid-afternoon, when the groomers are skied out too; none again in the last hour of
        /// the day (DaySnow.Bumps).
        /// </summary>
        public static double Ridden(double hour) =>
            hour >= 23 ? Math.Max(0, 24 - hour) : hour > 8.5 ? 1 - Left(hour) * Left(hour) : 0;

        static double Left(double hour) => Math.Max(0, (15 - hour) / 6.5);

        /// <summary>the shares of the day's lines between which they show</summary>
        public (double From, double To) At(double hour, Cover cover)
        {
            double ridden = Ridden(hour);
            if (ridden < _last) _filled = 0; // another day, or an earlier hour of this one
            _last = ridden;
            if (cover == Cover.Storm) _filled = ridden;
            return (_filled, ridden);
        }
    }
}
