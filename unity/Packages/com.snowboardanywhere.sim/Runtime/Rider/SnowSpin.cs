using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The board spun under him on the snow, in Realistic: the skate button held and a trigger, round to its side with no stop, like
    /// a <see cref="Butter"/> on the whole board. He leans where the stick points, seen from his travel: across it, back is the
    /// edge up the hill, the only one that holds him, and the more it is tipped the more it brakes. Flat, or on the edge that
    /// leads, he catches. The button let go sets the board down as it is (<see cref="SwingState.Planted"/>): in line he rides on, across his
    /// edge stops him or he falls. Unity-only (no TS twin).
    /// </summary>
    static class SnowSpin
    {
        /// <summary>no edge catches under `Calm` m/s; it is as bad as speed alone makes it from `Fast`, set down from `Sure`</summary>
        const double Calm = 4, Fast = 18, Sure = 7;
        /// <summary>how far across (its sine) the danger starts, and all of it is there</summary>
        const double From = 0.35, Full = 0.85;
        /// <summary>the leading edge down this far (rad) is as bad as it gets, and counts as `Worse` further across (rad)</summary>
        const double Digs = 25 * D2R, Worse = 15 * D2R;
        /// <summary>
        /// the share taken off for the leading edge as the board turns to in line, all of it from `Settled` rad/s: over to it early, it
        /// is about to be the right one; late, it only gets worse
        /// </summary>
        const double Early = 0.6, Settled = Math.PI;
        /// <summary>what drains of the way to a catch each second, in line or held up by his edge</summary>
        const double Drains = 2.5;
        /// <summary>he is warned of what is this far ahead at the pace he turns and tips (s)</summary>
        const double Ahead = 0.2;
        /// <summary>how long his weight takes from one edge to the other as the board turns under him (s)</summary>
        const double Goes = 0.1;
        /// <summary>set down further across than this (rad) his edge stops him; nearer, he rides on</summary>
        const double Stays = Math.PI / 4;
        /// <summary>set down, how fast the turn stops (s), and the board comes round where no edge holds it (1/s, at most rad/s)</summary>
        const double StopIn = 0.04, Close = 6, CloseMost = 1.8;
        /// <summary>the share of an edge's turn that bends his line while the board is loose under him</summary>
        const double Smears = 0.35;
        /// <summary>
        /// how far off square (its sine) the edge starts to pull him to a side, and does it in full: a stop a few degrees out is
        /// still a stop
        /// </summary>
        const double Square = 0.1, Slides = 0.4;
        /// <summary>slow, he can tip the board less, and this share of <see cref="SpinTune.Guard"/> holds him</summary>
        const double Least = 0.3;
        /// <summary>the jolt of a crooked one, a wobbly landing's</summary>
        const double Jolt = 0.6;

        /// <summary>the skate button is this spin's and not a skate's: a trigger is down with it, or was and the board is still his</summary>
        internal static bool Holds(Rider r, Input raw) =>
            raw.Skate && (r.Triggers.Flat || raw.AcrossLeft > 0 || raw.AcrossRight > 0)
            && Swing.On(r) && r.Discipline == Discipline.Board && r.OnGround && !r.Grinding && !r.InPipe
            && !raw.JumpHeld && !Presses(r, raw);

        /// <summary>he presses an end: mid-spin only once his weight is on it, and it is a butter from there</summary>
        static bool Presses(Rider r, Input raw) => Math.Abs(raw.Lean) > 0.5 && (!r.Triggers.Flat || Math.Abs(r.Lean) > 0.5);

        /// <summary>the step's triggers, once <see cref="Swing"/> has read them: taken for the spin while it is on</summary>
        internal static void Read(Rider r, Input raw, Input riding, double dt)
        {
            var s = r.Triggers;
            if (Holds(r, raw))
            {
                if (!s.Flat) Begin(r);
                s.Planted = false; s.Short = 0;
                riding.Skate = s.Tucked = false;
                s.Side = s.Want = s.Depth = 0;
                // of two the later one has the board
                bool right = raw.AcrossRight > 0 && !(raw.AcrossLeft > 0 && s.FirmLeft < s.FirmRight);
                double pull = right ? raw.AcrossRight : raw.AcrossLeft, side = right ? 1 : pull > 0 ? -1 : 0;
                s.TurnRate = RailTurn.Pace(r, s.TurnRate, side, raw.AcrossKey && pull > 0 ? RailTurn.KeyDepth : pull, dt,
                    r.SpinTune.Build, r.SpinTune.Run);
                Leans(r, raw, riding);
            }
            else if (!s.Flat) return;
            else if (r.InPipe) Butter.Lay(r);
            else if (Presses(r, raw) && !raw.JumpHeld)
            {
                s.Flat = s.Planted = false;
                Unbrake(r);
            }
            else
            {
                riding.Skate = s.Tucked = false;
                Leans(r, raw, riding);
                if (s.Planted) return;
                s.Planted = true;
                // a trigger still down is spent: as a brake it would hold him up whatever his edge does
                s.Left.Live = s.Right.Live = false;
                s.Side = s.Want = s.Depth = 0;
            }
        }

        /// <summary>
        /// the stick from his travel onto the board, where that is by the time his weight is over: left and right in line, fore and
        /// aft across. It does nothing else: no press, no sitting back, no way down
        /// </summary>
        static void Leans(Rider r, Input raw, Input riding)
        {
            r.Triggers.Steer = raw.Steer; r.Triggers.Fore = raw.Fore;
            riding.Steer = Lean(r, Goes);
            riding.Fore = 0;
        }

        /// <summary>the edge the stick asks for (-1 to 1, + the board's right) with the board where it is in `ahead` s</summary>
        static double Lean(Rider r, double ahead)
        {
            var s = r.Triggers;
            double at = s.Turned + s.TurnRate * ahead;
            return Math.Max(-1, Math.Min(1, s.Steer * Math.Cos(at) - s.Fore * Math.Sin(at)));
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

        /// <summary>
        /// how far the edge up the hill is down with the board turned `turned` (rad); under 0 it is the one that leads. `edge` is the
        /// board's own, so the side that is right swaps each half turn
        /// </summary>
        static double Up(double edge, double turned) => edge * Geom2D.Sign(Math.Sin(turned));

        /// <summary>
        /// where his lean has the board, for the meter: 1 as far over as he can be here on the edge up the hill, -1 on the one that
        /// leads, 0 flat or in line, where neither is
        /// </summary>
        internal static double Tipped(Rider r)
        {
            double full = r.WeightAcross.Full > 0 ? Math.Min(EdgeFull, r.WeightAcross.Full) : EdgeFull;
            return Math.Max(-1, Math.Min(1, r.Edge / full)) * Math.Sin(r.Triggers.Turned);
        }

        /// <summary>his edge holds him where he is</summary>
        internal static bool Holding(Rider r) => r.Triggers.Flat && Up(r.Edge, r.Triggers.Turned) >= Guard(r);

        static double Guard(Rider r) => r.SpinTune.Guard * Math.Max(Least, Math.Min(1, r.Speed / Sure));

        /// <summary>
        /// how much an edge bends his line: little while he smears, not at all across, the other way backwards, and less as it bites,
        /// where <see cref="Pull"/> does it
        /// </summary>
        internal static double Turns(Rider r) =>
            r.Triggers.Flat ? Smears * Math.Cos(r.Triggers.Turned) * (1 - r.Triggers.Load) : 1;

        /// <summary>one step on the snow, in the brake's place. False when the board is laid down: the brake has it from here</summary>
        internal static bool Step(Rider r, RideStep c, double dt)
        {
            var s = r.Triggers;
            if (s.Planted && Lands(r, c, dt)) return false;
            double by = s.TurnRate * dt;
            if (RailTurn.Passes(s.Turned, s.Turned + by)) r.Rail.Quarters++;
            s.Turned += by;
            if (c.Spd > FakieSpeed) Along(r, Math.Min(1, dt * HeadFollow) * s.Over);
            Drag(r, c, dt);
            double edge = EdgeModel.EdgeIn(r, Ahead, Lean(r, Goes + Ahead / 2));
            s.Hang = Math.Max(0, Math.Min(1, s.Hang + Fills(r, c, s.Turned, r.Edge) * dt));
            double soon = s.Turned + (s.Planted ? 0 : s.TurnRate * Ahead);
            s.Soon = Math.Max(s.Hang, Math.Min(1, s.Hang + Fills(r, c, soon, edge) * Ahead));
            if (s.Hang >= 1) r.LoseBalance(false, 1, TipEnd.Fall);
            return true;
        }

        /// <summary>
        /// the brake's own snow force: a smear flat, a stop on a full edge, and it takes a moment to load up. It pushes square to the
        /// board, so with that at an angle some of it goes to the side
        /// </summary>
        static void Drag(Rider r, RideStep c, double dt)
        {
            var s = r.Triggers;
            Butter.Set(r, c);
            double tipped = Math.Min(1, Math.Max(0, Up(r.Edge, s.Turned)) / EdgeFull * r.SpinTune.Dig) * s.Over;
            double loads = r.SpinBite == SpinBite.Quick && !s.Planted ? r.SpinTune.Load : Swing.LoadIn;
            s.Load += Math.Max(-dt / Swing.Ankles, Math.Min(dt / loads, tipped - s.Load));
            double cut = Brake.Shallow + (Brake.Dug(Brake.Steepest(r)) - Brake.Shallow) * s.Load;
            double holds = Brake.Holds(c, cut);
            c.Plough = holds * s.Over;
            double ahead = Math.Cos(s.Turned), off = Geom2D.SmoothStep(Math.Abs(ahead), Square, Slides);
            Pull(r, c, holds * Math.Min(1, s.Load * r.SpinTune.Pull) * off * ahead * Geom2D.Sign(Math.Sin(s.Turned)), dt);
            // for the body, the pad and what is drawn: he leans against it
            r.BrakeAcc = c.Plough; r.BrakeSide = Geom2D.Sign(Math.Sin(s.Turned));
            r.Scrape += (Math.Min(1, c.Plough * c.Spd / 50) - r.Scrape) * Math.Min(1, dt * 10);
        }

        /// <summary>
        /// his travel turned toward the end of the board that leads by `side` (m/s^2, + right), no further than onto it. The board stays
        /// where it points and his speed as it was, so nothing drives him
        /// </summary>
        static void Pull(Rider r, RideStep c, double side, double dt)
        {
            var s = r.Triggers;
            if (c.Spd < FakieSpeed) return;
            double off = Math.Abs(OffEnd(s.Turned)), by = Math.Max(-off, Math.Min(off, side / c.Spd * dt));
            double sin = Math.Sin(by), cos = Math.Cos(by);
            (r.Vx, r.Vy) = (r.Vx * cos + r.Vy * sin, r.Vy * cos - r.Vx * sin);
            r.Heading += by; r.TravelYaw += by; s.Turned -= by; r.Slip = s.Turned;
        }

        /// <summary>
        /// one step of the board set down: his edge holds it where it is, or it comes round to its nearer end by itself. True once it
        /// is near enough, he has stopped or he brakes instead, and it is laid down; what was crooked about it is paid then
        /// </summary>
        static bool Lands(Rider r, RideStep c, double dt)
        {
            var s = r.Triggers;
            double off = OffEnd(s.Turned);
            bool holds = Holding(r);
            if (holds) s.Short = 0;
            else if (s.Short == 0) s.Short = Across(off, Up(r.Edge, s.Turned));
            // stopped, he stands across the hill as after a brake
            if (Math.Abs(off) < Stays || !holds && c.Spd < ParkSpeed || holds && s.Side != 0)
            {
                double turn = LandingJudge.Share(s.Short / D2R, r.LandTune.Clean, r.LandTune.Catch) * Quick(r, c, Sure);
                double keeps = 1 - LandingJudge.TurnCost * turn * turn;
                r.Vx *= keeps; r.Vy *= keeps;
                if (turn > 0) r.LandingShock = Math.Max(r.LandingShock, Jolt);
                Butter.Lay(r, turn > 0);
                return true;
            }
            double want = holds ? 0 : Math.Max(-CloseMost, Math.Min(CloseMost, -off * Close));
            s.TurnRate += (want - s.TurnRate) * Math.Min(1, dt / StopIn);
            return false;
        }

        /// <summary>the board off its nearer end (rad, + right)</summary>
        static double OffEnd(double turned) => turned - Math.Round(turned / Math.PI) * Math.PI;

        static double Lead(double up) => Math.Max(0, Math.Min(1, -up / Digs));

        /// <summary>how far across he is set down (rad), `off` its nearer end: on the edge that leads it is further</summary>
        static double Across(double off, double up) => Math.Abs(off) + Worse * Lead(up);

        /// <summary>what his speed makes of it, 0 to 1 at `full`; nothing as a landing settles or with the fall line assisted</summary>
        static double Quick(Rider r, RideStep c, double full) =>
            r.FallLine < 1 ? 0 : Math.Max(0, Math.Min(1, (c.Spd - Calm) / (full - Calm))) * c.Weight;

        /// <summary>
        /// how fast he comes to a catch (a share a second, under 0 as it drains) with the board turned `turned` and tipped `edge` (rad);
        /// at 1 (<see cref="SwingState.Hang"/>) <see cref="EdgeModel.Grip"/> trips him
        /// </summary>
        static double Fills(Rider r, RideStep c, double turned, double edge)
        {
            var t = r.SpinTune;
            double up = Up(edge, turned), lead = Lead(up);
            double open = 1 - Math.Max(0, Math.Min(1, up / Guard(r)));
            if (r.Triggers.Planted)
            {
                bool falls = Across(OffEnd(turned), up) >= r.LandTune.Catch * D2R;
                return falls && open > 0 ? open * (1 + lead) * Quick(r, c, Sure) / t.Plant : -Drains;
            }
            open *= Geom2D.SmoothStep(Math.Abs(Math.Sin(turned)), From, Full);
            double toLine = -r.Triggers.TurnRate * Math.Sin(2 * turned) / Settled;
            double early = 1 - Early * lead * Math.Max(0, Math.Min(1, toLine));
            return t.Flat * (1 + (t.Lead - 1) * lead) * early * Quick(r, c, Fast) * r.Difficulty * open - Drains * (1 - open);
        }

        /// <summary>his edge brakes nothing any more</summary>
        internal static void Unbrake(Rider r) => r.BrakeSide = r.BrakeAcc = 0;

        /// <summary>the spin is over: what he turned, for the toast ("Surface 180 to switch"); stopped across, the quarter too</summary>
        internal static void Name(Rider r, bool sketchy)
        {
            double turned = Math.Abs(r.Triggers.Turned);
            bool across = Math.Abs(OffEnd(turned)) >= Stays;
            int halves = (int)(across ? Math.Floor(turned / Math.PI) : Math.Round(turned / Math.PI));
            if (halves == 0) return;
            string end = across || halves % 2 == 0 ? "" : r.Switch ? " to regular" : " to switch";
            r.RaiseTrickLanded("Surface " + (180 * halves + (across ? 90 : 0)) + end + (sketchy ? ", sketchy" : ""));
        }
    }
}
