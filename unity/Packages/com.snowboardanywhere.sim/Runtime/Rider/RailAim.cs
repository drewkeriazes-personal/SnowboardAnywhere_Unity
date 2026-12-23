using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What an experienced rider does for the player on the way onto a rail or box, in Realistic (<see cref="GrindTune"/>):
    /// finishes a nearly right line, sets a hop down early on the jib instead of far along it, and puts the board across it
    /// while the player asks. A wide line is left to miss. Unity-only (no TS twin).
    /// </summary>
    public static class RailAim
    {
        /// <summary>how long before the uphill end the line is helped (s), and the most his travel is bent (m/s^2)</summary>
        const double LineFor = 0.8, Bend = 8;
        /// <summary>the share of the catch's reach a helped line still lands off the middle, so a sloppy one starts tipped</summary>
        const double Sloppy = 0.5;
        /// <summary>
        /// a hop is set down when it leaves within this of the end (m, the longest run-up), over its first moments (s), a late
        /// pop's too
        /// </summary>
        const double SetFrom = 10, SetTime = 0.12;
        /// <summary>the least way along a hop is set down (m)</summary>
        const double SetLeast = 2;
        /// <summary>the fastest a hop may still be climbing as it clears the end (m/s)</summary>
        const double MostOver = 1;
        /// <summary>a spin wound up this far and still steered keeps its air, up to this share of the jib</summary>
        const double Wound = 0.5, SpinShare = 0.6;
        /// <summary>
        /// a jump held as he rode on and let go this soon after (s) is still his hop onto the jib, and how long that hop is (s)
        /// </summary>
        const double HopLate = 0.2, HopTime = 0.25;
        /// <summary>a steer past this turns the help down on the snow, and keeps a wound spin turning</summary>
        const double Firm = 0.5;
        /// <summary>a line that comes in this far past the catch's reach is still headed for the jib (m)</summary>
        const double Near = 1;
        /// <summary>a trigger squeezed this soon before he lets go of jump is meant for the jib (s)</summary>
        const double Early = 0.12;
        /// <summary>the squeeze that brings the board all the way across: the last of a pad's trigger is hard to hold</summary>
        const double Full = 0.6;
        /// <summary>
        /// the board sits still along the jib under this share of the way across, and all the way across over that one; a
        /// finger let up by less than Play (of the squeeze) moves it nowhere
        /// </summary>
        const double Along = 0.15, Square = 0.85, Play = 0.06;
        /// <summary>the hint shows from this far before a jib and this far off its line (m)</summary>
        const double HintFrom = 30, HintWide = 3;
        /// <summary>the longest flight looked ahead, and the look's step (s)</summary>
        const double LookFor = 1.5, LookStep = 1 / 60.0;

        /// <summary>the jump mode helps a board onto and across a jib</summary>
        public static bool Helps(Rider r) => r.GrindTune.Swing > 0;

        /// <summary>he is riding down on a jib in reach of his line, for the hint that says what to press</summary>
        public static bool Ahead(Rider r)
        {
            if (r.Jibs == null || r.Grinding || r.Unstrapped || r.Crashed > 0 || !Helps(r)) return false;
            foreach (var j in r.Jibs)
            {
                From(r, j, out double u, out double t, out double along, out double across);
                bool near = u < 0 && u > -HintFrom && Math.Abs(t) < HintWide;
                if (near && Math.Abs(across) < Math.Abs(along) / 2) return true;
            }
            return false;
        }

        /// <summary>
        /// One step on the snow or in the air, before the move: whether he is coming onto a jib (<see cref="GrindState.Bound"/>),
        /// and the help with it.
        /// </summary>
        internal static void Step(Rider r, double dt, Input input)
        {
            if (r.Jibs == null || r.Grinding || !Helps(r)) return;
            // held from the snow on: one pressed again in the air is for a jump off the jib
            r.Rail.Held = input.JumpHeld && (r.OnGround || r.Rail.Held);
            double h = Geom2D.Length(r.Vx, r.Vy);
            if (h > 1) Approach(r, dt, input, h);
            Squeezed(r, dt, input);
            // nor does what he wound up further back spin him onto it
            if (r.OnGround && !input.JumpHeld && !Winds(r)) r.SpinCharge = 0;
        }

        /// <summary>finds the jib he is coming onto at `h` m/s over the map, and helps him with it</summary>
        static void Approach(Rider r, double dt, Input input, double h)
        {
            var tune = r.GrindTune;
            foreach (var j in r.Jibs)
            {
                if (j == r.Rail.Left && r.Rail.AgainT > 0) continue;
                From(r, j, out double u, out double t, out double along, out double across);
                double dir = along < 0 ? -1 : 1, v = Math.Abs(along);
                if (u > j.PlanLength || u < -h * (r.OnGround ? LineFor : LookFor)) continue;
                if (Math.Abs(t) > h || v < h * Math.Cos(tune.Angle)) continue;
                if (r.OnGround && u >= 0) continue; // beside it: the catch or its side has him
                // with no jump in it he may be riding past beside the jib
                double reach = j.HalfTop + tune.Radius, past = r.OnGround && !input.JumpHeld ? 0 : tune.Line;
                if (!r.OnGround && Math.Abs(t - across * u / v) <= reach + past) SetDown(r, j, u, v, dir, input);
                double meet = r.OnGround ? -u / v : Meet(r, j, u, v, dir);
                double off = t + across * meet;
                if (r.OnGround && Math.Abs(off) <= reach + Near) r.Rail.HeadedAt = r.Steps;
                if (!(Math.Abs(off) <= reach + past)) continue;
                r.Rail.BoundAt = r.Steps;
                (r.Rail.Next, r.Rail.NextIn, r.Rail.NextFor) = (j, meet, (j.PlanLength - Math.Max(0, u + v * meet)) / v);
                double wide = Math.Abs(off) - Sloppy * reach, pull = -Math.Sign(off);
                if (tune.Line > 0 && wide > 0 && !(r.OnGround && input.Steer * pull * dir < -Firm))
                    BendTravel(r, along, across, pull * Math.Min(Bend * dt, wide / Math.Max(dt, meet)));
                return;
            }
        }

        /// <summary>
        /// where he is by `j` the way he travels: `u` m past the end he comes to and `t` to the right of its line, and his speed
        /// down the line (`along`, negative up it) and to its right
        /// </summary>
        static void From(Rider r, JibShape j, out double u, out double t, out double along, out double across)
        {
            j.Local(r.X, r.Y, out double s, out t);
            double ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            along = r.Vx * ux + r.Vy * uy; across = r.Vx * uy - r.Vy * ux;
            u = along < 0 ? j.PlanLength - s : s;
        }

        /// <summary>the time (s) until his flight comes down on `j`, `u` m along it at `v` m/s; NaN when it passes over or below it</summary>
        static double Meet(Rider r, JibShape j, double u, double v, double dir)
        {
            for (double T = 0; T < LookFor; T += LookStep)
            {
                double at = u + v * T;
                if (at < 0) continue;
                if (at > j.PlanLength) break;
                double over = r.Z + r.Vz * T - G * T * T / 2 - Top(j, at, dir);
                // low over the uphill end he lands on its run-up and rides on; low beside the jib he is past it
                if (over <= 0 && r.Vz - G * T < 0.5) return u < 0 || over > -Grind.CatchBelow ? T : double.NaN;
            }
            return double.NaN;
        }

        static double Top(JibShape j, double along, double dir) => j.TopAt(dir > 0 ? along : j.PlanLength - along, out _);

        /// <summary>
        /// Just off the run-up's snow, his legs take the climb a hop does not need: down within the first
        /// <see cref="GrindTune.Set"/> of the jib, but over its end; one let go past the end is down a short hop on. A down rail
        /// falls away from a hop as fast as he comes down.
        /// </summary>
        static void SetDown(Rider r, JibShape j, double u, double v, double dir, Input input)
        {
            double set = r.GrindTune.Set * j.PlanLength;
            if (!(set > 0) || u < -SetFrom || r.AirTime > SetTime) return;
            double Climb(double at) { double T = (at - u) / v; return (Top(j, at, dir) - r.Z) / T + G * T / 2; }
            double to = Spinning(r, input) ? SpinShare * j.PlanLength : Math.Max(SetLeast, set);
            to = Math.Min(j.PlanLength, u < 0 ? to : Math.Max(to, u + Math.Max(SetLeast, HopTime * v)));
            if (to - u < v * Tuning.Step) return;
            double climb = Climb(to), clear = u < 0 ? Climb(0) : climb;
            // still climbing hard over the end he would fly on down the jib: off a steep run-up he comes down on it and rides on
            if (clear + G * u / v < MostOver) climb = Math.Max(climb, clear);
            r.Vz = Math.Min(r.Vz, climb);
        }

        /// <summary>a wind-up he is turning into a spin, not one left from correcting his line</summary>
        static bool Spinning(Rider r, Input input) =>
            Math.Abs(r.SpinCharge) >= Wound && input.Steer * Math.Sign(r.SpinCharge) > Firm;

        /// <summary>
        /// A jump let go just after he rode onto the jib with it held is his hop onto it, a little late: a short lift along the
        /// jib (<see cref="GrindState.Lift"/>), where a full pop would carry him most of the way down it. True when it was one.
        /// With a spin in it he leaves the jib for the air, as any pop does, and may come back onto it (<see cref="LateSpin"/>).
        /// </summary>
        internal static bool LateHop(Rider r, Input input)
        {
            var g = r.Rail;
            if (!Late(r, input) || Spinning(r, input)) return false;
            double left = (g.Dir > 0 ? g.Jib.PlanLength - g.S : g.S) / Math.Max(1, r.Speed);
            r.SpendJump();
            if (r.Pressing) Press.EndPress(r, PressEnd.Clean);
            g.Charged = false;
            g.Lift = G * Math.Min(HopTime, left / 2) / 2;
            return true;
        }

        /// <summary>a pop off the jib that is a late hop onto it, spinning: the jib takes him back at once</summary>
        internal static bool LateSpin(Rider r, Input input) => Late(r, input) && Spinning(r, input);

        static bool Late(Rider r, Input input) =>
            r.Rail.Charged && r.Rail.Time <= HopLate && input.JumpReleased && r.JumpCharge > 0.1 && r.GrindTune.Set > 0;

        /// <summary>his travel bent by `dv` m/s to the right of the jib's line, his speed kept and the board turned with it</summary>
        static void BendTravel(Rider r, double along, double across, double dv)
        {
            double h = Geom2D.Length(along, across), to = Math.Max(-h, Math.Min(h, across + dv));
            double turn = Math.Asin(to / h) - Math.Asin(across / h);
            if (along < 0) turn = -turn;
            double sin = Math.Sin(turn), cos = Math.Cos(turn), vx = r.Vx;
            r.Vx = vx * cos + r.Vy * sin; r.Vy = r.Vy * cos - vx * sin;
            r.Heading += turn; r.BoardYaw += turn; r.TravelYaw += turn;
        }

        /// <summary>the stick winds up a spin, but on the way to a jib, where it only holds his line</summary>
        internal static bool Winds(Rider r) => r.Rail.HeadedAt != r.Steps;

        /// <summary>
        /// One step of the triggers. They ask the board across from the release of jump on, and on a jib; one already down
        /// by then is his tuck or brake until it is let up, unless he had only just squeezed it.
        /// </summary>
        static void Squeezed(Rider r, double dt, Input input)
        {
            var g = r.Rail;
            // a hop that comes down short, on the run-up, is still his hop onto the jib
            g.Hopped = r.OnGround ? g.Hopped && !input.JumpHeld && g.HeadedAt >= r.Steps - 2 : !g.Held;
            Hold(ref g.ToLeft, input.AcrossLeft, dt, r.Grinding || g.Hopped);
            Hold(ref g.ToRight, input.AcrossRight, dt, r.Grinding || g.Hopped);
        }

        static void Hold(ref Squeeze q, double depth, double dt, bool counts)
        {
            if (!(depth > 0)) { q = default; return; }
            q.Depth = Math.Max(depth, Math.Min(q.Depth, depth + Play));
            q.Time += dt;
            q.Live = counts && (q.Live || q.Time <= Early);
        }

        /// <summary>
        /// the side of the travel (+1 right, -1 left) the nose is asked across to, and how far: the later of two triggers; 0 for none
        /// </summary>
        static double Asked(GrindState g, out double depth)
        {
            bool right = g.ToRight.Live && !(g.ToLeft.Live && g.ToLeft.Time < g.ToRight.Time);
            depth = right ? g.ToRight.Depth : g.ToLeft.Depth;
            return right ? 1 : g.ToLeft.Live ? -1 : 0;
        }

        /// <summary>one step in the air: the board turned across for a jib he is coming down on. False when nothing asks for it.</summary>
        internal static bool AirTurn(Rider r, double dt)
        {
            var g = r.Rail;
            double side = Asked(g, out double depth);
            if (side == 0) g.Asked = false;
            if (side == 0 || !g.Bound(r)) return false;
            Turn(r, dt, side, depth);
            return true;
        }

        /// <summary>one step on the jib: across while asked, back along it once let go; a slide spun on stays until he asks</summary>
        internal static void RailTurn(Rider r, double dt, Input input)
        {
            var g = r.Rail;
            if (!Helps(r)) return;
            Squeezed(r, dt, input);
            double side = Asked(g, out double depth);
            if (side != 0) { g.Buttered = false; Turn(r, dt, side, depth); }
            else if (g.Buttered) Toward(r, dt, 1);
            else if (g.Asked || r.BrakeAmt > 0 && r.BrakeAmt < 1)
            {
                g.Asked = false;
                Toward(r, dt, 0);
                if (r.BrakeAmt == 0) r.BrakeSide = 0;
            }
            bool slide = r.BrakeAmt >= 0.5;
            // the way round is part of the slide it ends in, or a short jib would be over before it had a name
            if (slide) g.AcrossT += g.TurningT;
            g.TurningT = !slide && side != 0 && Across(depth) >= 0.5 ? g.TurningT + dt : 0;
            if (slide == (g.Style == GrindStyle.Boardslide)) return;
            g.Style = slide ? GrindStyle.Boardslide : GrindStyle.FiftyFifty;
            g.CameSwitch = r.Switch; g.Front = r.BrakeSide; g.KeySide = 1;
        }

        static void Turn(Rider r, double dt, double side, double depth)
        {
            r.Rail.Asked = true;
            // to a full 90 degrees: from the start when it starts along the travel, eased in when a brake has it part way
            r.BrakeGamma = StopGamma; r.BrakeMod = r.BrakeAmt == 0 ? 1 : Math.Min(1, r.BrakeMod + dt / r.GrindTune.Swing);
            if (r.BrakeAmt == 0) r.BrakeSide = side;
            double to = Across(depth);
            // on the other side he comes back through the travel
            Toward(r, dt, r.BrakeSide == side ? to : -to);
        }

        /// <summary>how far across a squeeze asks for (a share)</summary>
        static double Across(double depth)
        {
            double to = depth / Full;
            return to < Along ? 0 : to > Square ? 1 : to;
        }

        /// <summary>one step of the board toward `to` of the way across; under 0 is to the other side. `swing` for a pace of its own</summary>
        internal static void Toward(Rider r, double dt, double to, double swing = 0)
        {
            double now = BoardPace.Step(Geom2D.SmoothStep(r.BrakeAmt, 0, 1), to, swing > 0 ? swing : r.GrindTune.Swing, dt);
            if (now < 0) { r.BrakeSide = -r.BrakeSide; now = -now; }
            r.BrakeAmt = now <= 0 ? 0 : now >= 1 ? 1 : Swing(now);
        }

        /// <summary>the swing that poses the board `share` of the way across (<see cref="Brake.PoseBoard"/> eases it in and out)</summary>
        internal static double Swing(double share) => 0.5 - Math.Sin(Math.Asin(1 - 2 * share) / 3);
    }
}
