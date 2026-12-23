using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How a rider's body answers a pull here: how fast he brings the board round, by his speed and the snow alone, so the same pull in
    /// the same place is always answered the same. Unity-only (no TS twin).
    /// </summary>
    static class BoardPace
    {
        /// <summary>from straight to all the way across (s): standing, more for each m/s, and the share less in deep powder</summary>
        const double Slow = 0.27, PerSpeed = 0.004, Loose = 0.15, Fastest = 30;
        /// <summary>it comes back this much quicker than it goes out: nothing holds it</summary>
        const double Home = 0.65;
        /// <summary>how closely the board follows a slow finger (1/s), and how long his hips take to get it moving or stop it (s)</summary>
        const double Follow = 16, Hips = 0.015;
        /// <summary>let go, it aims this share past straight, so it does not creep up to it</summary>
        const double Past = 0.08;

        internal static double Sweep(Rider r) =>
            (Slow + PerSpeed * Math.Min(Fastest, r.Speed)) * (1 - Loose * Math.Min(1, Math.Max(0, r.Snow.powder)));

        /// <summary>how far across (a share; under 0 it went through to the other side) a step from `now` toward `want`; `sweep` as <see cref="Sweep"/></summary>
        internal static double Step(SwingState s, double now, double want, double sweep, double dt)
        {
            if (want <= 0) { want -= Past; sweep *= Home; }
            double rate = Math.Max(-1 / sweep, Math.Min(1 / sweep, (want - now) * Follow));
            s.Pace += (rate - s.Pace) * Math.Min(1, dt / Hips);
            return now + s.Pace * dt;
        }
    }
}
