using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// How a lift's name sign stands over its loading point (port of game/src/world/Lifts.ts updateMarkers): its height
    /// over the station, its bob, its size by the rider's distance, the boardable lift's pulse and its opacity. Sizes are
    /// world metres, which the HUD turns into pixels at the sign's view depth as a three.js sprite does.
    /// </summary>
    public static class LiftSignLook
    {
        /// <summary>the sign's foot over the loading point (m)</summary>
        public const double Height = 14;
        /// <summary>signs this far from the rider or more are hidden (m)</summary>
        public const double HideBeyond = 1500;
        /// <summary>the sign's height grows 0.06 m per metre away, between these (m), so it reads at any distance</summary>
        const double PerMetre = 0.06, MinSize = 6, MaxSize = 60;
        /// <summary>the bob's height (m) and rate (rad/s), its phase shifted along x so neighbours don't bob as one</summary>
        const double BobHeight = 0.6, BobRate = 2, BobPhasePerMetre = 0.01;
        /// <summary>the boardable sign's pulse: how much it grows and its rate (rad/s)</summary>
        const double PulseGrow = 0.12, PulseRate = 6;

        /// <summary>is a sign <paramref name="distance"/> m from the rider shown?</summary>
        public static bool Shown(double distance) => distance < HideBeyond;

        /// <summary>the sign's height over its rest at <paramref name="time"/> s, for a sign at pack x <paramref name="x"/> (m)</summary>
        public static double Bob(double time, double x) => Math.Sin(time * BobRate + x * BobPhasePerMetre) * BobHeight;

        /// <summary>the sign's height (m) <paramref name="distance"/> m from the rider; the boardable one pulses</summary>
        public static double Size(double distance, bool boardable, double time)
        {
            double k = Math.Min(MaxSize, Math.Max(MinSize, distance * PerMetre));
            return boardable ? k * (1 + PulseGrow * Math.Sin(time * PulseRate)) : k;
        }

        /// <summary>the boardable sign is opaque, the others a little see-through</summary>
        public static double Opacity(bool boardable) => boardable ? 1 : 0.85;
    }
}
