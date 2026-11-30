using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The brake (sim/rider/Brake.ts; FEAT-065, FEAT-133, after Komissarov's snow-cutting model)</summary>
    public static class Brake
    {
        /// <summary>One on-snow step: swing the board across the direction of travel (a hockey stop), the steer working
        /// the swing and the edge, and the snow cut that brakes and turns the rider.</summary>
        public static void brake(Rider r, RideStep c, double dt, Input input)
        {
            var n = c.n; var F = c.F;
            double spd = c.spd, rock = c.rock, dHeading = c.dHeading;
            double ax = c.ax, ay = c.ay;
            if (spd > 0.5) r.travelYaw = Math.Atan2(r.vx, r.vy);
            else r.travelYaw += dHeading; // stopped: steering turns the board where it stands
            if (input.brake)
            {
                if (r.brakeSide == 0)
                {
                    r.brakeSide = input.steer > 0.1 ? 1 : input.steer < -0.1 ? -1 : r.edgeAngle * r.toeSign > 0.3 ? r.toeSign : -r.toeSign;
                    r.brakeGamma = r.discipline == Discipline.ski && spd < PLOUGH_SPEED ? 0 : STOP_GAMMA;
                    r.brakeMod = 0;
                }
                r.brakeAmt = Math.Min(1, r.brakeAmt + dt / SWING_IN);
            }
            else if (r.brakeAmt > 0)
            {
                if (spd < PARK_SPEED && r.brakeGamma > 0)
                {
                    // released while (nearly) stopped: stay standing across the hill
                    r.heading = r.boardYaw;
                    r.squareBoard();
                }
                else
                {
                    r.brakeAmt = Math.Max(0, r.brakeAmt - dt / SWING_OUT);
                    if (r.brakeAmt == 0) r.brakeSide = 0;
                }
            }
            // FEAT-133: steer works the brake while it is held: into the edge digs in, away lets it off
            double modWant = input.brake && r.brakeSide != 0 && r.brakeGamma > 0 ? Math.Max(-1, Math.Min(1, input.steer * r.brakeSide)) : 0;
            r.brakeMod += (modWant - r.brakeMod) * Math.Min(1, dt / BRAKE_MOD_IN);
            double swing = poseBoard(r);
            r.slip = spd > 0.5 ? RiderMath.wrap(r.boardYaw - Math.Atan2(r.vx, r.vy)) : 0;
            // while the board is swung the steering axis follows the direction of travel
            if (swing > 0 && spd > 0.5) r.heading += RiderMath.wrap(r.travelYaw - r.heading) * Math.Min(1, dt * HEAD_FOLLOW) * swing;
            // snow cut (FEAT-133): the edge resists the board's slide across itself with up to a = g cos(alpha) tan(Psi)
            double brakeAcc = 0, plough = 0;
            r.brakePsi = 0;
            if (swing > 0)
            {
                if (r.brakeGamma > 0)
                {
                    double cutMax = Math.Min(68, Math.Max(45, r.slopeDeg + 12)) * D2R;
                    double cut = 15 * D2R + (cutMax - 15 * D2R) * swing;
                    cut += r.brakeMod > 0 ? (Math.Min(68 * D2R, cutMax + PSI_DIG) - cut) * r.brakeMod : (Math.Max(cut, PSI_SOFT) - PSI_SOFT) * r.brakeMod;
                    double bx = Math.Cos(r.boardYaw), by = -Math.Sin(r.boardYaw); // the board's right-hand side
                    double fx = Math.Sin(r.boardYaw), fy = Math.Cos(r.boardYaw); // along the board
                    double nvx = r.vx + ax * dt, nvy = r.vy + ay * dt; // after this step's gravity
                    double aMax = Math.Min(BRAKE_MAX, G * n[2] * Math.Tan(cut)) * (1 - 0.4 * rock);
                    double aB = -Math.Max(-aMax, Math.Min(aMax, (nvx * bx + nvy * by) / dt));
                    double aF = -Math.Max(-aMax * BRAKE_TRENCH, Math.Min(aMax * BRAKE_TRENCH, (nvx * fx + nvy * fy) / BRAKE_TRENCH_T)) * swing;
                    ax += aB * bx + aF * fx; ay += aB * by + aF * fy;
                    brakeAcc = spd > 0.5 ? -(aB * (bx * r.vx + by * r.vy) + aF * (fx * r.vx + fy * r.vy)) / spd : aMax * Math.Sin(r.brakeGamma) * swing;
                    r.brakePsi = cut;
                }
                else plough = F.brake * G * swing;
            }
            r.brakeAcc = brakeAcc;
            r.scrape += (Math.Min(1, (brakeAcc * spd) / 50) - r.scrape) * Math.Min(1, dt * 10);
            c.ax = ax; c.ay = ay; c.swing = swing; c.plough = plough;
        }

        /// <summary>Set boardYaw from the heading and the brake swing; returns the eased swing (0..1).</summary>
        public static double poseBoard(Rider r)
        {
            double a = r.brakeAmt;
            double e = a * a * (3 - 2 * a);
            if (e == 0 || r.brakeSide == 0) { r.boardYaw = r.heading; return 0; }
            double target = r.travelYaw + r.brakeSide * stopAngle(r);
            r.boardYaw = r.heading + RiderMath.wrap(target - r.heading) * e;
            return e;
        }

        /// <summary>FEAT-133: the board angle to travel this brake is swinging to (0 = snowplough)</summary>
        static double stopAngle(Rider r)
        {
            if (r.brakeGamma <= 0) return 0;
            double m = r.brakeMod;
            return m >= 0 ? STOP_GAMMA + (GAMMA_HARD - STOP_GAMMA) * m : STOP_GAMMA + (STOP_GAMMA - GAMMA_SOFT) * m;
        }
    }
}
