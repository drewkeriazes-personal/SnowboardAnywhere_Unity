using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The brake (sim/rider/Brake.ts; FEAT-065, FEAT-133, after Komissarov's snow-cutting model)</summary>
    public static class Brake
    {
        /// <summary>One on-snow step: swing the board across the direction of travel (a hockey stop), the steer working
        /// the swing and the edge, and the snow cut that brakes and turns the rider.</summary>
        public static void BrakeStep(Rider r, RideStep c, double dt, Input input)
        {
            var F = c.F;
            double spd = c.Spd, dHeading = c.DHeading;
            if (Butter.Step(r, c, dt, input)) return;
            double ax = c.Ax, ay = c.Ay;
            var snow = r.Triggers;
            if (spd > 0.5) r.TravelYaw = Math.Atan2(r.Vx, r.Vy);
            else r.TravelYaw += dHeading; // stopped: steering turns the board where it stands
            // a part-pressed brake swings the board part way: the swing eases to the depth, and back down to it at the
            // release rate when the trigger is let part way off
            double depth = input.Brake ? Math.Clamp(input.BrakeDepth, 0, 1) : 0;
            bool held = depth > 0;
            if (snow.Side != 0) Swing.Turn(r, dt);
            else if (held)
            {
                snow.Swung = false;
                if (r.BrakeSide == 0)
                {
                    r.BrakeSide = PickSide(r, input);
                    r.BrakeGamma = r.Discipline == Discipline.Ski && spd < PloughSpeed ? 0 : StopGamma;
                    r.BrakeMod = 0;
                }
                r.BrakeAmt = r.BrakeAmt < depth ? Math.Min(depth, r.BrakeAmt + dt / SwingIn) : Math.Max(depth, r.BrakeAmt - dt / SwingOut);
            }
            else if (r.BrakeAmt > 0)
            {
                if (spd < ParkSpeed && r.BrakeGamma > 0)
                {
                    // released while (nearly) stopped: stay standing across the hill
                    r.Heading = r.BoardYaw;
                    r.SquareBoard();
                }
                else if (snow.Swung) Swing.Back(r, dt);
                else
                {
                    r.BrakeAmt = Math.Max(0, r.BrakeAmt - dt / SwingOut);
                    if (r.BrakeAmt == 0) r.BrakeSide = 0;
                }
            }
            // FEAT-133: steer works the brake while it is held: into the edge digs in, away lets it off
            double bite = 1;
            double modWant = held && r.BrakeSide != 0 && r.BrakeGamma > 0 ? Math.Max(-1, Math.Min(1, input.Steer * r.BrakeSide)) : 0;
            if (snow.Swung) bite = Swing.PressEdge(r, dt);
            else r.BrakeMod += (modWant - r.BrakeMod) * Math.Min(1, dt / BrakeModIn);
            double swing = PoseBoard(r);
            r.Slip = spd > 0.5 ? RiderMath.Wrap(r.BoardYaw - Math.Atan2(r.Vx, r.Vy)) : 0;
            // while the board is swung the steering axis follows the direction of travel
            if (swing > 0 && spd > 0.5) r.Heading += RiderMath.Wrap(r.TravelYaw - r.Heading) * Math.Min(1, dt * HeadFollow) * swing;
            // snow cut (FEAT-133): the edge resists the board's slide across itself with up to a = g cos(alpha) tan(Psi)
            double brakeAcc = 0, plough = 0;
            r.BrakePsi = 0;
            if (swing > 0)
            {
                if (r.BrakeGamma > 0)
                {
                    double cutMax = Steepest(r);
                    double cut = Shallow + (cutMax - Shallow) * swing;
                    cut += r.BrakeMod > 0 ? (Dug(cutMax) - cut) * r.BrakeMod : (Math.Max(cut, PsiSoft) - PsiSoft) * r.BrakeMod;
                    double bx = Math.Cos(r.BoardYaw), by = -Math.Sin(r.BoardYaw); // the board's right-hand side
                    double fx = Math.Sin(r.BoardYaw), fy = Math.Cos(r.BoardYaw); // along the board
                    double nvx = r.Vx + ax * dt, nvy = r.Vy + ay * dt; // after this step's gravity
                    double aMax = Holds(c, cut) * bite;
                    double aB = -Math.Max(-aMax, Math.Min(aMax, (nvx * bx + nvy * by) / dt));
                    double aF = -Math.Max(-aMax * BrakeTrench, Math.Min(aMax * BrakeTrench, (nvx * fx + nvy * fy) / BrakeTrenchT)) * swing;
                    double sx = aB * bx + aF * fx, sy = aB * by + aF * fy;
                    brakeAcc = spd > 0.5 ? -(aB * (bx * r.Vx + by * r.Vy) + aF * (fx * r.Vx + fy * r.Vy)) / spd : aMax * Math.Sin(r.BrakeGamma) * swing;
                    if (snow.Swung && spd > 0.5)
                    {
                        double tx = r.Vx / spd, ty = r.Vy / spd, along = sx * tx + sy * ty, side = sx * ty - sy * tx;
                        Swing.Line(r, c, dt, swing, input, ref along, ref side);
                        sx = along * tx + side * ty; sy = along * ty - side * tx;
                        brakeAcc = -along;
                    }
                    ax += sx; ay += sy;
                    r.BrakePsi = cut;
                }
                else plough = F.Brake * G * swing;
            }
            r.BrakeAcc = brakeAcc;
            r.Scrape += (Math.Min(1, (brakeAcc * spd) / 50) - r.Scrape) * Math.Min(1, dt * 10);
            c.Ax = ax; c.Ay = ay; c.Swing = swing; c.Plough = plough;
        }

        /// <summary>how far over the board cuts the snow (rad): as it starts across, all the way across, and dug in from there</summary>
        internal const double Shallow = 15 * D2R;
        const double Deepest = 68;
        internal static double Steepest(Rider r) => Math.Min(Deepest, Math.Max(45, r.SlopeDeg + 12)) * D2R;
        internal static double Dug(double steepest) => Math.Min(Deepest * D2R, steepest + PsiDig);

        /// <summary>the most this snow holds a board tipped `cut` against (m/s^2)</summary>
        internal static double Holds(RideStep c, double cut) => Math.Min(BrakeMax, G * c.N[2] * Math.Tan(cut)) * (1 - 0.4 * c.Rock);

        /// <summary>the side of the travel the nose swings to: the steer's, else the toe side on a toe edge and the heel side</summary>
        internal static double PickSide(Rider r, Input input) =>
            input.Steer > 0.1 ? 1 : input.Steer < -0.1 ? -1 : r.EdgeAngle * r.ToeSign > 0.3 ? r.ToeSign : -r.ToeSign;

        /// <summary>Set BoardYaw from the heading and the brake swing; returns the eased swing (0..1).</summary>
        public static double PoseBoard(Rider r)
        {
            double a = r.BrakeAmt;
            double e = a * a * (3 - 2 * a);
            if (e == 0 || r.BrakeSide == 0) { r.BoardYaw = r.Heading; return 0; }
            double target = r.TravelYaw + r.BrakeSide * StopAngle(r);
            r.BoardYaw = r.Heading + RiderMath.Wrap(target - r.Heading) * e;
            return e;
        }

        /// <summary>FEAT-133: the board angle to travel this brake is swinging to (0 = snowplough)</summary>
        internal static double StopAngle(Rider r)
        {
            if (r.BrakeGamma <= 0) return 0;
            double m = r.Triggers.Swung ? 0 : r.BrakeMod; // dug in from a trigger the edge bites and the board stays where it is
            return m >= 0 ? StopGamma + (GammaHard - StopGamma) * m : StopGamma + (StopGamma - GammaSoft) * m;
        }
    }
}
