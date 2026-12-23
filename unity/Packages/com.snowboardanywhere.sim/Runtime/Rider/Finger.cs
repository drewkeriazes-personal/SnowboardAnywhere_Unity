using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What a finger on a trigger can really do, before anything is read into it: it trembles, it never quite finds the end, and it
    /// is at the bottom in under a tenth of a second. Unity-only (no TS twin).
    /// </summary>
    public static class Finger
    {
        /// <summary>a tremble this small (of the travel) moves nothing, and a real move is never late: the depth trails it by this much, not by time</summary>
        const double Play = 0.008;
        /// <summary>all the way down is from here: some pads never read 1</summary>
        const double End = 0.97;

        /// <summary>the depth (0..1) of a trigger at `travel`, `was` its depth the step before; the first touch counts at once</summary>
        public static double Depth(double was, double travel)
        {
            double at = was > 0 ? Math.Max(travel - Play, Math.Min(travel + Play, was * End)) : travel;
            return Math.Max(0, Math.Min(1, at / End));
        }
    }
}
