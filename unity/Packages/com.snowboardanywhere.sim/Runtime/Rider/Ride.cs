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
        public double[] n = { 0, 0, 1 };
        public double ax, ay, hx, hy, lx, ly, spd;
        public Feel F = FEEL_BOARD;
        public double rock;
        public SnowState snow = new SnowState();
        public double powder, deepPow, gripBase, H, hardHold, bite, fall, gLat, dHeading, swing, plough, vAlong, latAcc;
    }

    /// <summary>Riding on the snow, one physics step (sim/rider/Ride.ts)</summary>
    public static class Ride
    {
        static readonly RideStep RS = new RideStep();

        /// <summary>One physics step riding on the snow: gravity along the slope, then the phases in order, the jump,
        /// following the ground and the collisions.</summary>
        public static void rideStep(Rider r, double dt, Input input, double[] n, double ground)
        {
            // gravity projected onto the slope plane: g_t = g - (g.n) n where g = (0,0,-G)
            double gn = -G * n[2];
            double ax = -gn * n[0], ay = -gn * n[1];
            double hx = Math.Sin(r.heading), hy = Math.Cos(r.heading);
            double lx = hy, ly = -hx; // right-hand lateral
            double spd = DetMath.hypot(r.vx, r.vy);
            var F = FEEL(r.discipline);

            double groomed = r.surface.groomed;
            double rock = r.surface.rock;
            var snow = r.snow;
            double powder = Math.Min(1, snow.powder + 0.5 * snow.chop + 0.5 * snow.slush);
            double deepPow = snow.powder * Math.Min(1, snow.depth / HARD_DEEP);
            double gripBase = (1.0 + GROOMED_BONUS * groomed - 0.5 * rock) * snow.grip * (1 + SQUAT_GRIP * r.squat) * (1 - PRESS_GRIP * Math.Abs(r.lean))
                * (r.@switch ? 1 - SWITCH_GRIP : 1);
            var c = RS;
            c.n = n; c.ax = ax; c.ay = ay; c.hx = hx; c.hy = hy; c.lx = lx; c.ly = ly; c.spd = spd; c.F = F;
            c.rock = rock; c.snow = snow; c.powder = powder; c.deepPow = deepPow; c.gripBase = gripBase;
            if (EdgeModel.carve(r, c, dt, input)) return;
            Brake.brake(r, c, dt, input);
            EdgeModel.grip(r, c, dt);
            drag(r, c, dt, input);
            glide(r, c, dt, input);
            if (Jumps.jump(r, dt, input, n, ground)) return;
            Jumps.followGround(r, dt, spd, n);
            Collision.rideCollide(r);
        }

        /// <summary>The drag, aerodynamic and snow (FEAT-053, FEAT-112, FEAT-148, FEAT-152), one on-snow step.</summary>
        static void drag(Rider r, RideStep c, double dt, Input input)
        {
            double spd = c.spd, H = c.H, latAcc = c.latAcc, plough = c.plough;
            var F = c.F; var snow = c.snow;
            double ax = c.ax, ay = c.ay;
            double aeroK = input.tuck ? F.aeroTuck : F.aero + (F.aeroTuck - F.aero) * SQUAT_AERO * r.squat;
            double deep = Math.Min(1, snow.depth / 0.3);
            double pd = snow.powder * deep, fwd = Math.Max(0, r.lean), back = Math.Max(0, -r.lean);
            double pressDrag = PRESS_DRAG * Math.Abs(r.lean) * spd * (1 + PD_NOSE_DRAG * pd * fwd - PD_TAIL_EASE * pd * back);
            double aero = aeroK * spd * spd * (r.boost ? 0.55 : 1) + pressDrag;
            double sinkSpeed = SINK_SPEED * (1 + SINK_NOSE_SPEED * fwd - SINK_TAIL * back);
            double sinkNow = Math.Min(1, pd * Math.Max(0, 1 - spd / sinkSpeed) * (1 + SINK_NOSE * fwd - SINK_TAIL * back));
            r.noseSink += (sinkNow - r.noseSink) * Math.Min(1, dt * 6);
            double snowDrag = snow.drag0 + snow.drag1 * spd
                + snow.powder * POWDER_DRAG * Math.Min(spd, PLANE_SPEED) * (0.6 + 0.6 * deep) + sinkNow * SINK_DRAG * G
                + 0.35 * r.skid * G * snow.skidScrub * (1 + H)
                + HARD_DRAG * H * Math.Abs(latAcc)
                + r.surface.shrub * (SHRUB_DRAG + SHRUB_DRAG_V * spd);
            double dragAcc = aero + snowDrag + plough;
            if (spd > 0.01)
            {
                double d = Math.Min(dragAcc * dt, spd);
                ax -= (r.vx / spd) * (d / dt); ay -= (r.vy / spd) * (d / dt);
            }
            c.ax = ax; c.ay = ay;
        }

        /// <summary>The tuck push and skating (FEAT-085), standing on the uphill edge, riding switch (FEAT-139), then the velocity and position.</summary>
        static void glide(Rider r, RideStep c, double dt, Input input)
        {
            var n = c.n; var F = c.F;
            double hx = c.hx, hy = c.hy, spd = c.spd, fall = c.fall, gLat = c.gLat, vAlong = c.vAlong;
            double ax = c.ax, ay = c.ay;
            // push on the flat when tucking below 3 m/s (skating)
            if (input.tuck && spd < 3 && r.slopeDeg < 8)
            {
                ax += hx * 2.0; ay += hy * 2.0;
            }
            // FEAT-085 / BUG-054: skate with the back foot out, a stroke every SKATE_PERIOD s
            if (r.skate == SkateState.on)
            {
                double before = r.skatePhase;
                r.skatePhase = (r.skatePhase + dt / SKATE_PERIOD) % 1;
                if (r.skatePhase < before) r.onSkateStroke?.Invoke(); // the boot plants
                double s = r.skatePhase < SKATE_PUSH ? Math.Sin(Math.PI * r.skatePhase / SKATE_PUSH) : 0;
                double a = SKATE_ACC * (0.55 / (0.5 * SKATE_PUSH)) * s * s * Math.Max(0, 1 - spd / SKATE_MAX);
                ax += hx * a; ay += hy * a;
                r.heading += input.steer * SKATE_YAW * s * dt;
            }
            // standing on the uphill edge: nearly stopped with the board across the fall line the edge holds (FEAT-134)
            if (spd < 0.3 && !input.tuck && fall > 0.03 && r.slopeDeg < 55 && r.skate == SkateState.none)
            {
                double across = Math.Abs(Math.Sin(r.boardYaw - Math.Atan2(n[0], n[1])));
                bool held = r.fallLine <= 0 || -DetMath.sign(gLat) * r.edge > STAND_EDGE * r.fallLine || r.brakeAmt > 0.5;
                if (across > 0.75 && held) { r.vx = r.vy = 0; ax = ay = 0; }
            }
            // FEAT-139: going backwards along the heading, the steering axis turns round to the direction of travel
            if (F.fakie && vAlong < -FAKIE_SPEED && r.brakeAmt == 0) r.turnRound();
            else if (!F.fakie && vAlong < -1 && spd > 2) { r.vx *= 0.97; r.vy *= 0.97; } // skis sliding backwards scrub speed

            r.vx += ax * dt; r.vy += ay * dt;
            r.x += r.vx * dt; r.y += r.vy * dt;
        }
    }
}
