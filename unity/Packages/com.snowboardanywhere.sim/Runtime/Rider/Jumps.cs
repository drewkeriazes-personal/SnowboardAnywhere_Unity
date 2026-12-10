using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Jumps, the air and leaving the snow (sim/rider/Jumps.ts)</summary>
    public static class Jumps
    {
        static readonly double[] N2 = new double[3], NT = new double[3];

        /// <summary>One step in the air: gravity, spin and flip control, then the landing when the ground comes up.</summary>
        public static void airStep(Rider r, double dt, Input input)
        {
            r.lateralG *= Math.Exp(-dt * 4);
            // the board squares up quickly once off the snow
            r.brakeAmt = Math.Max(0, r.brakeAmt - dt / 0.15);
            r.brakeAcc = 0; r.scrape *= Math.Exp(-dt * 10); r.slip = 0;
            r.edge *= Math.Exp(-dt * 5); r.edgeTarget = 0; r.brakePsi *= Math.Exp(-dt * 8); r.turnRadius = double.PositiveInfinity; r.turnRate = 0; r.carveAcc = 0;
            if (r.brakeAmt == 0) r.brakeSide = 0;
            r.hardCarve = Math.Max(0, r.hardCarve - dt / HARD_IN); r.hardDrive = 0; r.carveShort = 0; // FEAT-148
            r.vz -= G * dt;
            // air control: spin with steer
            double spinRate = input.steer * JUMP_POP(r.jumpMode).spin;
            r.spin += spinRate * dt;
            r.heading += spinRate * dt;
            // FEAT-110: Up/W pitches forward (front flip), Down/S back (backflip)
            double want = (input.tuck ? 1 : 0) - (input.brake ? 1 : 0);
            // FEAT-311: the tuck speeds up only the rotation there was when it started (angular momentum conserved)
            if (want != r.tuckDir) { r.tuckDir = want; r.tuckT = want * r.flipRate >= 0 ? 0 : TUCK_TIME; r.tuckRate = Math.Abs(r.flipRate); }
            if (want != 0 && r.tuckT < TUCK_TIME)
            {
                r.tuckT += dt;
                double t = Math.Min(1, r.tuckT / TUCK_TIME), s = t * t * (3 - 2 * t);
                r.flipRate = want * Math.Min(FLIP_RATE, r.tuckRate * I_OPEN / (I_OPEN + (I_TUCK - I_OPEN) * s));
            }
            else if (want != 0) r.flipRate += (want * FLIP_RATE - r.flipRate) * Math.Min(1, dt * FLIP_EASE);
            else r.flipRate *= Math.Exp(-dt * FLIP_DECAY);
            r.flip += r.flipRate * dt;
            r.x += r.vx * dt; r.y += r.vy * dt; r.z += r.vz * dt;
            r.travelYaw += spinRate * dt; // spin carries the swung board round with it
            Brake.poseBoard(r);
            r.airTime += dt;
            double g2 = Collision.groundAt(r, r.x, r.y, r.z);
            if (r.z <= g2) Tricks.land(r, g2, input);
            r.speed = Geom2D.Length(r.vx, r.vy, r.vz);
        }

        /// <summary>Hold to charge, release to pop (impulse along the normal plus the slope direction). True when it popped.</summary>
        public static bool jump(Rider r, double dt, Input input, double[] n, double ground)
        {
            if (input.jumpHeld) r.jumpCharge = Math.Min(1, r.jumpCharge + dt * 1.6);
            if (input.jumpReleased && r.jumpCharge > 0.1)
            {
                var P = JUMP_POP(r.jumpMode);
                double spring = r.squat >= 0.6 || r.squatUp < SQUAT_SPRING_WINDOW ? P.squat : 1;
                double flex = Math.Abs(r.lean) > 0.5 ? P.ollie : 1;
                double pop = (P.@base + P.charge * r.jumpCharge) * spring * flex;
                if (P.slopeKick) { r.vx += n[0] * pop; r.vy += n[1] * pop; r.vz = n[2] * pop + Math.Max(0, -(r.vx * n[0] + r.vy * n[1])); }
                else { r.vx += n[0] * pop; r.vy += n[1] * pop; r.vz += n[2] * pop; }
                r.onGround = false; r.airTime = 0; r.spin = 0; r.flip = 0; r.flipRate = 0; r.jumpCharge = 0;
                r.flipRate = flex > 1 ? r.lean * P.pitch : 0; // an ollie leaves you rotating back a little, a nollie forward
                r.tuckDir = 0;
                if (r.pressing) Press.endPress(r, PressEnd.clean); // FEAT-140: popped out of a press
                r.z = ground + 0.05;
                return true;
            }
            if (!input.jumpHeld) r.jumpCharge = Math.Max(0, r.jumpCharge - dt * 3);
            return false;
        }

        /// <summary>Follow the ground after a step on the snow, and leave it over a convex rollover at speed (`spd` the
        /// speed before the step, `n` the ground normal it started on).</summary>
        public static void followGround(Rider r, double dt, double spd, double[] n)
        {
            var pack = r.pack;
            double g2 = Collision.groundAt(r, r.x, r.y, r.z);
            var n2 = Collision.groundNormalAt(r, r.x, r.y, r.z, N2);
            double vzSurf = -(r.vx * n2[0] + r.vy * n2[1]) / Math.Max(0.2, n2[2]);
            double ballistic = r.vz - G * dt;
            // FEAT-059: on a bump field the legs absorb only about 2 g
            double bumps = Math.Min(1, r.surface.moguls / 0.4);
            double lift = TAKEOFF_LIFT - (TAKEOFF_LIFT - 0.2) * bumps;
            // FEAT-277: a real lip bends over sharply along the line of travel; there the margin shrinks
            if (bumps < 1 && ballistic > spd * LIP_RISE && ballistic > vzSurf + LIP_LIFT && ballistic <= vzSurf + lift && spd > 6)
                lift += (LIP_LIFT - lift) * lipShare(r) * (1 - bumps);
            if (ballistic > vzSurf + lift && spd > 6)
            {
                // the ground drops away faster than we fall: airborne
                r.onGround = false; r.airTime = 0; r.spin = 0; r.flip = 0; r.flipRate = 0; r.tuckDir = 0;
                r.z = Math.Max(r.z, g2 + 0.02);
                double vzFace = -(r.vx * n[0] + r.vy * n[1]) / Math.Max(0.2, n[2]) - G * dt;
                double keep = Math.Max(vzSurf, Math.Min(ballistic, vzFace));
                r.vz = vzSurf + (keep - vzSurf) * (1 - bumps);
                // BUG-141: off a rock's dome you never leave climbing faster than the snow under it
                var rb = Collision.rockBumpAt(r, r.x, r.y);
                if (rb != null && rb.b > 0)
                {
                    var nt = pack.groundNormal(r.x, r.y, NT, r.z);
                    r.vz = Math.Min(r.vz, -(r.vx * nt[0] + r.vy * nt[1]) / Math.Max(0.2, nt[2]));
                }
                // leaving a lip climbing with the board pre-loaded springs you up a little more
                if (bumps < 1 && r.vz > spd * LIP_RISE)
                {
                    double flex = LIP_FLEX * Math.Max(0, Math.Abs(r.lean) - 0.5) / 0.5;
                    r.vz += LIP_PRELOAD * Math.Max(r.jumpCharge, flex) * (1 - bumps);
                    r.jumpCharge = 0; // the held jump is spent on the lip
                }
            }
            else
            {
                r.z = g2;
                r.vz = vzSurf;
            }
            r.speed = Geom2D.Length(r.vx, r.vy);
            r.maxSpeed = Math.Max(r.maxSpeed, r.speed);
            r.distance += spd * dt;
            r.landingShock = Math.Max(0, r.landingShock - dt * 3);
        }

        /// <summary>FEAT-277: how much the snow here is a lip, 0 (open snow) to 1: the slope behind minus the slope ahead
        /// along the line of travel, each a least-squares fit at 1 to LIP_SPAN m. Terrain only.</summary>
        static double lipShare(Rider r)
        {
            var p = r.pack;
            double h = Geom2D.Length(r.vx, r.vy), ux = r.vx / h, uy = r.vy / h;
            double h0 = p.groundHeight(r.x, r.y, r.z);
            double back = 0, ahead = 0, kk = 0;
            for (int i = 1; i <= LIP_SAMPLES; i++)
            {
                double d = LIP_SPAN * i / LIP_SAMPLES;
                back += (h0 - p.groundHeight(r.x - ux * d, r.y - uy * d, r.z)) * d;
                ahead += (p.groundHeight(r.x + ux * d, r.y + uy * d, r.z) - h0) * d;
                kk += d * d;
            }
            double bend = (back - ahead) / kk;
            double t = Math.Min(1, Math.Max(0, (bend - LIP_BEND0) / (LIP_BEND1 - LIP_BEND0)));
            return t * t * (3 - 2 * t);
        }
    }
}
