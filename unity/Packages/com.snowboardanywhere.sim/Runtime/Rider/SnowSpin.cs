using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The board spun flat under him on the snow, in Realistic: the skate button held and a trigger, round to its side at the
    /// rail's own pace (<see cref="RailTurn"/>), left where it is once the trigger is let go. A <see cref="Butter"/> with no press.
    /// A flat board is safe. The edge that faces his travel catches when it is down as the board comes across. The button let go, the
    /// triggers swing the board from where it is. Unity-only (no TS twin).
    /// </summary>
    static class SnowSpin
    {
        /// <summary>no edge catches under `Calm` m/s, and it is as bad as speed alone makes it from `Fast`</summary>
        const double Calm = 4, Fast = 18;
        /// <summary>how far across (its sine) the danger starts, and all of it is there</summary>
        const double From = 0.35, Full = 0.85;
        /// <summary>
        /// the share of the way to a catch each second square across at `Fast` with the leading edge all the way down (`Set` rad), and
        /// what drains each second in line or on the other edge
        /// </summary>
        const double Rate = 5.5, Set = 50 * D2R, Drains = 2.5;
        /// <summary>he is warned of what is this far ahead at the pace he turns (s): seen late, he can still let go</summary>
        const double Ahead = 0.25;

        /// <summary>the skate button is this spin's and not a skate's: a trigger is down with it, or was and the board is still his</summary>
        internal static bool Holds(Rider r, Input raw) =>
            raw.Skate && (r.Triggers.Flat || raw.AcrossLeft > 0 || raw.AcrossRight > 0)
            && Swing.On(r) && r.Discipline == Discipline.Board && r.OnGround && !r.Grinding && !r.InPipe
            && !raw.JumpHeld && !raw.Brake && Math.Abs(raw.Lean) <= 0.5;

        /// <summary>the step's triggers, once <see cref="Swing"/> has read them: taken for the spin while it is on</summary>
        internal static void Read(Rider r, Input raw, Input riding, double dt)
        {
            var s = r.Triggers;
            if (!Holds(r, raw))
            {
                if (s.Flat) Butter.Lay(r);
                return;
            }
            if (!s.Flat) Begin(r);
            riding.Skate = s.Tucked = false;
            s.Side = s.Want = s.Depth = 0;
            // of two the later one has the board
            bool right = raw.AcrossRight > 0 && !(raw.AcrossLeft > 0 && s.FirmLeft < s.FirmRight);
            double pull = right ? raw.AcrossRight : raw.AcrossLeft, side = right ? 1 : pull > 0 ? -1 : 0;
            s.TurnRate = RailTurn.Pace(r, s.TurnRate, side, raw.AcrossKey && pull > 0 ? RailTurn.KeyDepth : pull, dt);
        }

        static void Begin(Rider r)
        {
            var s = r.Triggers;
            if (!s.Buttering) Butter.Lift(r);
            s.Flat = true;
            if (Geom2D.Length(r.Vx, r.Vy) > FakieSpeed) Along(r, 1);
        }

        /// <summary>`share` of the way from his heading to his travel, the board where it is: its turn is off his line, not off his heading</summary>
        static void Along(Rider r, double share)
        {
            double by = RiderMath.Wrap(Math.Atan2(r.Vx, r.Vy) - r.Heading) * share;
            r.Heading += by; r.Triggers.Turned -= by;
        }

        /// <summary>one step on the snow, in the brake's place</summary>
        internal static void Step(Rider r, RideStep c, double dt)
        {
            var s = r.Triggers;
            double by = s.TurnRate * dt;
            if (RailTurn.Passes(s.Turned, s.Turned + by)) r.Rail.Quarters++;
            s.Turned += by;
            if (c.Spd > FakieSpeed) Along(r, Math.Min(1, dt * HeadFollow) * Math.Abs(Math.Sin(s.Turned)));
            Butter.Scrub(r, c);
            r.Scrape += (Math.Min(1, c.Plough * c.Spd / 50) - r.Scrape) * Math.Min(1, dt * 10);
            s.Hang = Math.Max(0, Math.Min(1, s.Hang + Fills(r, c, s.Turned) * dt));
            s.Soon = Math.Max(s.Hang, Math.Min(1, s.Hang + Fills(r, c, s.Turned + s.TurnRate * Ahead) * Ahead));
            if (s.Hang >= 1) r.LoseBalance(false, 1, TipEnd.Fall);
        }

        /// <summary>
        /// how fast the leading edge comes to a catch (a share a second, under 0 as it drains) with the board turned `turned` (rad);
        /// at 1 (<see cref="SwingState.Hang"/>) <see cref="EdgeModel.Grip"/> trips him
        /// </summary>
        static double Fills(Rider r, RideStep c, double turned)
        {
            double sin = Math.Sin(turned), leads = Math.Max(0, Math.Min(1, -r.Edge * Geom2D.Sign(sin) / Set));
            double down = Geom2D.SmoothStep(Math.Abs(sin), From, Full) * leads;
            double fast = r.FallLine < 1 ? 0 : Math.Max(0, Math.Min(1, (c.Spd - Calm) / (Fast - Calm)));
            return Rate * fast * r.Difficulty * down * c.Weight - Drains * (1 - down);
        }

        /// <summary>the spin is over: the half turns he made, for the toast ("Surface 180 to switch")</summary>
        internal static void Name(Rider r)
        {
            int halves = (int)Math.Round(Math.Abs(r.Triggers.Turned) / Math.PI);
            if (halves == 0) return;
            string end = halves % 2 == 0 ? "" : r.Switch ? " to regular" : " to switch";
            r.RaiseTrickLanded("Surface " + 180 * halves + end);
        }
    }
}
