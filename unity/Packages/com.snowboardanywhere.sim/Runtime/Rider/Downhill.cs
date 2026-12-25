using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The stick held forward on the snow means "go down there": it steers him round to the fall line and holds him on it, and
    /// forward with some side to it is as far off that line as the stick is. It asks through the steer, so the edge and the
    /// pivot do the turning. Unity-only (no TS twin).
    /// </summary>
    public static class Downhill
    {
        /// <summary>the hill is read this far round him (m), so a mogul or a lip is not the hill, this often (steps)</summary>
        const double Reach = 8;
        const int Every = 6;
        /// <summary>how fast what he takes for the hill follows it, standing and at `Riding` m/s (s)</summary>
        const double SettleSlow = 0.1, SettleFast = 0.8, Riding = 6;
        /// <summary>the slope it comes in over (rise over run); on the flat there is no way down</summary>
        const double SlopeFrom = 0.01, SlopeFull = 0.05;
        /// <summary>the stick this near forward is all the way he wants to go, and past `Side` a plain turn (rad)</summary>
        const double Forward = 40 * D2R, Side = 70 * D2R;
        /// <summary>pushed this far forward it is all in</summary>
        const double In = 0.5;
        /// <summary>the steer for each radian he is off, and taken back for each rad/s he turns already, so he stops on the line</summary>
        const double Turn = 2, Damp = 0.35;

        /// <summary>the stick's share of this step: it puts the way down into the steer of `i`</summary>
        internal static void Step(Rider r, Input i, double dt)
        {
            var s = r.Triggers;
            s.Going = 0;
            if (r.Steps % Every == 0 || s.FallX == 0 && s.FallY == 0) Look(r, dt * Every);
            bool rides = r.OnGround && !r.InPipe && !r.Grinding && RailAim.Winds(r) && !i.JumpHeld && i.PressButton == 0;
            if (!rides || !(i.Fore > 0)) return;
            double off = Math.Atan2(Math.Abs(i.Steer), i.Fore), slope = Geom2D.Length(s.FallX, s.FallY);
            double asked = Geom2D.SmoothStep(i.Fore, 0, In) * (1 - Geom2D.SmoothStep(off, Forward, Side));
            double down = Math.Atan2(s.FallX, s.FallY);
            double hill = Skater.GoesUp(r, s.FallX, s.FallY) ? 0 : Geom2D.SmoothStep(slope, SlopeFrom, SlopeFull);
            double left = RiderMath.Wrap(down + Math.Sign(i.Steer) * off - r.Heading) * hill;
            s.Going = asked * Math.Max(0, Math.Cos(left));
            double steer = Math.Max(-1, Math.Min(1, Turn * left - Damp * r.TurnRate));
            i.Steer += (steer - i.Steer) * asked * hill;
        }

        /// <summary>
        /// the hill `reach` m round him now, falling to the east and north (rise over run); `z`: the height that picks a deck from
        /// the snow under it
        /// </summary>
        internal static void Hill(Rider r, double reach, double z, out double x, out double y)
        {
            var g = r.Pack;
            x = (g.groundHeight(r.X - reach, r.Y, z) - g.groundHeight(r.X + reach, r.Y, z)) / (2 * reach);
            y = (g.groundHeight(r.X, r.Y - reach, z) - g.groundHeight(r.X, r.Y + reach, z)) / (2 * reach);
        }

        /// <summary>the hill under and round him, eased so what he rides over does not turn him</summary>
        static void Look(Rider r, double dt)
        {
            Hill(r, Reach, double.NaN, out double x, out double y);
            if (double.IsNaN(x + y)) return;
            var s = r.Triggers;
            double settle = SettleSlow + (SettleFast - SettleSlow) * Math.Min(1, r.Speed / Riding);
            double k = s.FallX == 0 && s.FallY == 0 ? 1 : Math.Min(1, dt / settle);
            s.FallX += (x - s.FallX) * k; s.FallY += (y - s.FallY) * k;
        }
    }
}
