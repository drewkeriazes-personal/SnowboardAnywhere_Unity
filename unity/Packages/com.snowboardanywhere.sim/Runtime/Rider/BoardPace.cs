using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How fast a rider's body brings the board round, the same on a rail and on the snow: quickest as it starts, slower as it comes
    /// near, and then it stops dead. Never faster than this, however quick the finger. Unity-only (no TS twin).
    /// </summary>
    static class BoardPace
    {
        /// <summary>
        /// the board's rate, in shares of the way per `swing` seconds: as it arrives, and how much more by the way still to go. All the
        /// way across takes 0.9 of `swing`
        /// </summary>
        const double Arrive = 0.8, Start = 0.7;
        /// <summary>on the snow `swing` is this standing (s), more for each m/s, and the share less in deep powder</summary>
        const double Slow = 0.385, PerSpeed = 0.002, Loose = 0.1, Fastest = 30;

        internal static double OnSnow(Rider r) =>
            (Slow + PerSpeed * Math.Min(Fastest, r.Speed)) * (1 - Loose * Math.Min(1, Math.Max(0, r.Snow.powder))) * r.Feel.Swing;

        /// <summary>how far across (a share; under 0 is the other side) a step from `now` toward `to`</summary>
        internal static double Step(double now, double to, double swing, double dt)
        {
            double step = dt / swing * (Arrive + Start * Math.Min(1, Math.Abs(to - now)));
            return now + Math.Max(-step, Math.Min(step, to - now));
        }
    }
}
