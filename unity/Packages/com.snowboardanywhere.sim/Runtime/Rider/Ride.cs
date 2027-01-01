using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The values one on-snow step shares between its phases (carve, brake, grip, drag, glide), in the order the step
    /// computes them. One object reused for every step and rider: the phases run one after another and never reenter.
    /// </summary>
    public sealed class RideStep
    {
        public double[] N = { 0, 0, 1 };
        public double Ax, Ay, Hx, Hy, Lx, Ly, Spd;
        public Feel F = FeelBoard;
        public double Rock;
        public SnowState Snow = new SnowState();
        public double Powder, DeepPow, GripBase, H, HardHold, Bite, Fall, GLat, DHeading, Swing, Plough, VAlong, LatAcc;
        /// <summary>
        /// the weight on the board an edge can catch with, 0..1 of what it is on the snow: less up a pipe's wall (<see cref="PipeRide"/>),
        /// none while a landing settles (<see cref="EdgeModel.Settling"/>)
        /// </summary>
        public double Weight = 1;
        /// <summary>the sideways grip let go this step</summary>
        public bool Skidding;
        /// <summary>The line assist's heading rate (rad/s) and drag (m/s^2) this step (LineAssist.Step)</summary>
        public double LinePull, LineCheck;
        /// <summary>the line round the rider this step, filled by TreeLines.ahead</summary>
        public readonly LineAhead Line = new LineAhead();
    }

    /// <summary>Riding on the snow, one physics step (sim/rider/Ride.ts)</summary>
    public static class Ride
    {
        static readonly RideStep RS = new RideStep();

        /// <summary>One physics step riding on the snow: gravity along the slope, then the phases in order, the jump,
        /// following the ground and the collisions.</summary>
        public static void RideStep(Rider r, double dt, Input input, double[] n, double ground)
        {
            // gravity projected onto the slope plane: g_t = g - (g.n) n where g = (0,0,-G)
            double gn = -G * n[2];
            double ax = -gn * n[0], ay = -gn * n[1];
            double hx = Math.Sin(r.Heading), hy = Math.Cos(r.Heading);
            double lx = hy, ly = -hx; // right-hand lateral
            double spd = Geom2D.Length(r.Vx, r.Vy);
            var c = RS;
            c.N = n; c.Ax = ax; c.Ay = ay; c.Hx = hx; c.Hy = hy; c.Lx = lx; c.Ly = ly; c.Spd = spd;
            ReadSnow(r, c);
            c.Weight = EdgeModel.Settling(r, c) && r.JumpMode == JumpMode.Real ? 0 : 1;
            LineAssist.Step(r, c, input);
            if (EdgeModel.Carve(r, c, dt, input)) return;
            Brake.BrakeStep(r, c, dt, input);
            EdgeModel.Grip(r, c, dt);
            if (r.Crashed <= 0) r.TrackTurn(dt, spd, c.Skidding);
            Drag(r, c, dt, input);
            Pump.Step(r, c, dt, input);
            Glide(r, c, dt, input);
            RailAim.Step(r, dt, input);
            if (Jumps.Jump(r, dt, input, n, ground)) return;
            double px = r.X - r.Vx * dt, py = r.Y - r.Vy * dt, pz = r.Z;
            Jumps.FollowGround(r, dt, spd, n, input);
            Collision.RideCollide(r);
            Grind.Catch(r, px, py, pz); // riding onto a jib's buried end, or into its side
        }

        /// <summary>the snow under the board and the grip it gives, for the step's phases</summary>
        internal static void ReadSnow(Rider r, RideStep c)
        {
            double groomed = r.Surface.Groomed;
            double rock = r.Surface.Rock;
            var snow = r.Snow;
            double powder = Math.Min(1, snow.powder + 0.5 * snow.chop + 0.5 * snow.slush);
            double deepPow = snow.powder * Math.Min(1, snow.depth / HardDeep);
            var F = r.Feel;
            double gripBase = (1.0 + GroomedBonus * groomed - 0.5 * rock) * snow.grip * (1 + SquatGrip * r.Squat) * (1 - PressGrip * Math.Abs(r.Lean))
                * (r.Switch ? 1 - SwitchGrip * F.Backward : 1) * F.Holds(snow, deepPow);
            c.F = F; c.Rock = rock; c.Snow = snow; c.Powder = powder; c.DeepPow = deepPow; c.GripBase = gripBase;
        }

        /// <summary>The drag, aerodynamic and snow (FEAT-053, FEAT-112, FEAT-148, FEAT-152), one on-snow step.</summary>
        internal static void Drag(Rider r, RideStep c, double dt, Input input)
        {
            double spd = c.Spd, H = c.H, latAcc = c.LatAcc, plough = c.Plough;
            var F = c.F; var snow = c.Snow;
            double ax = c.Ax, ay = c.Ay;
            // a part tuck blends toward the tuck's drag, and never drags more than the squat (or the stand) under it
            double aeroK = F.Aero + (F.AeroTuck - F.Aero) * SquatAero * r.Squat;
            // a NaN depth (a bad pad read) fails both tests and rides as no tuck, as it does for the brake
            double tuck = input.Tuck ? Math.Clamp(input.TuckDepth, 0, 1) : 0;
            if (tuck >= 1) aeroK = F.AeroTuck;
            else if (tuck > 0) aeroK = Math.Min(aeroK, F.Aero + (F.AeroTuck - F.Aero) * tuck);
            double deep = Math.Min(1, snow.depth / 0.3);
            double pd = snow.powder * deep, fwd = Math.Max(0, r.Lean), back = Math.Max(0, -r.Lean);
            double pressDrag = PressDrag * Math.Abs(r.Lean) * spd * (1 + PdNoseDrag * pd * fwd - PdTailEase * pd * back);
            double aero = aeroK * spd * spd * (r.Boost ? 0.55 : 1) + pressDrag;
            double sinkSpeed = r.SinkSpeed = SinkSpeed * (1 + SinkNoseSpeed * fwd - SinkTail * back) / F.Float;
            double sinkNow = Math.Min(1, pd * Math.Max(0, 1 - spd / sinkSpeed) * (1 + SinkNose * fwd - SinkTail * back));
            r.NoseSink += (sinkNow - r.NoseSink) * Math.Min(1, dt * 6);
            double snowDrag = SnowDrag(snow, spd, deep, sinkNow, F.Float)
                + 0.35 * r.Skid * G * snow.skidScrub * (1 + H) * F.Scrub
                + HardDrag * H * Math.Abs(latAcc)
                + r.Surface.Shrub * (ShrubDrag + ShrubDragV * spd);
            double dragAcc = aero + snowDrag + plough + c.LineCheck;
            if (spd > 0.01)
            {
                double d = Math.Min(dragAcc * dt, spd);
                ax -= (r.Vx / spd) * (d / dt); ay -= (r.Vy / spd) * (d / dt);
            }
            c.Ax = ax; c.Ay = ay;
        }

        /// <summary>
        /// what the snow under a flat board takes (m/s^2): `deep` how deep it is, `sink` how far the board is in it, 0..1; `floats`
        /// how well the board does (<see cref="Feel.Float"/>)
        /// </summary>
        static double SnowDrag(SnowState snow, double spd, double deep, double sink, double floats) =>
            (snow.drag0 + snow.drag1 * spd + snow.powder * PowderDrag * Math.Min(spd, PlaneSpeed) * (0.6 + 0.6 * deep))
            * (1 + (1 / floats - 1) * snow.powder * deep) + sink * SinkDrag * G / floats;

        /// <summary>the same for a rider standing on it and gliding straight</summary>
        internal static double StraightDrag(SnowState snow, double spd, double floats)
        {
            double deep = Math.Min(1, snow.depth / 0.3);
            return SnowDrag(snow, spd, deep, snow.powder * deep * Math.Max(0, 1 - spd * floats / SinkSpeed), floats);
        }

        /// <summary>The tuck push and skating (FEAT-085), standing on the uphill edge, riding switch (FEAT-139), then the velocity and position.</summary>
        internal static void Glide(Rider r, RideStep c, double dt, Input input)
        {
            var n = c.N; var F = c.F;
            double hx = c.Hx, hy = c.Hy, spd = c.Spd, fall = c.Fall, gLat = c.GLat, vAlong = c.VAlong;
            double ax = c.Ax, ay = c.Ay;
            // push on the flat when tucking below 3 m/s (skating)
            bool nudges = Skater.Nudges(r);
            if (nudges && input.Tuck && spd < 3 && r.SlopeDeg < 8)
            {
                ax += hx * 2.0; ay += hy * 2.0;
            }
            // and sent downhill he gets going from a stop, however flat it is
            else if (nudges && r.Triggers.Going > 0 && spd < 3 && r.BrakeAmt == 0)
            {
                double push = 2 * r.Triggers.Going * (1 - Geom2D.SmoothStep(r.SlopeDeg, 6, 10));
                ax += hx * push; ay += hy * push;
            }
            // FEAT-085 / BUG-054: skate with the back foot out, a stroke at a time
            if (r.Skate == SkateState.On)
            {
                double s = Skater.Stroke(r, dt);
                double a = SkateAcc * (0.55 / (0.5 * SkatePush)) * s * s * Math.Max(0, 1 - spd / SkateMax);
                ax += hx * a; ay += hy * a;
                r.Heading += input.Steer * SkateYaw * s * dt;
            }
            // standing on the uphill edge: nearly stopped with the board across the fall line the edge holds (FEAT-134)
            if (spd < 0.3 && !input.Tuck && fall > 0.03 && r.SlopeDeg < 55 && r.Skate == SkateState.None)
            {
                double across = Math.Abs(Math.Sin(r.BoardYaw - Math.Atan2(n[0], n[1])));
                bool held = r.FallLine <= 0 || -Geom2D.Sign(gLat) * r.Edge > StandEdge * r.FallLine || r.BrakeAmt > 0.5
                    || SnowSpin.Holding(r);
                if (across > 0.75 && held) { r.Vx = r.Vy = 0; ax = ay = 0; }
            }
            // FEAT-139: going backwards along the heading, the steering axis turns round to the direction of travel
            if (F.Fakie && vAlong < -FakieSpeed && Swing.Straight(r)) r.TurnRound();
            else if (!F.Fakie && vAlong < -1 && spd > 2) { r.Vx *= 0.97; r.Vy *= 0.97; } // skis sliding backwards scrub speed

            r.Vx += ax * dt; r.Vy += ay * dt;
            r.X += r.Vx * dt; r.Y += r.Vy * dt;
        }
    }
}
