using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Jumps, the air and leaving the snow (sim/rider/Jumps.ts)</summary>
    public static class Jumps
    {
        static readonly double[] N2 = new double[3], NT = new double[3];

        /// <summary>One step in the air: gravity, spin and flip control, then the landing when the ground comes up.</summary>
        public static void AirStep(Rider r, double dt, Input input)
        {
            r.LateralG *= Math.Exp(-dt * 4);
            // the board squares up quickly once off the snow
            r.BrakeAmt = Math.Max(0, r.BrakeAmt - dt / 0.15);
            r.BrakeAcc = 0; r.Scrape *= Math.Exp(-dt * 10); r.Slip = 0;
            r.Edge *= Math.Exp(-dt * 5); r.EdgeTarget = 0; r.BrakePsi *= Math.Exp(-dt * 8); r.TurnRadius = double.PositiveInfinity; r.TurnRate = 0; r.CarveAcc = 0;
            if (r.BrakeAmt == 0) r.BrakeSide = 0;
            r.HardCarve = Math.Max(0, r.HardCarve - dt / HardIn); r.HardDrive = 0; r.CarveShort = 0; // FEAT-148
            r.Vz -= G * dt;
            // air control: the steer spins only as far as the wind-up coiled on the snow lets it (no wind-up, no spin),
            // so a hop off a bump mid-turn holds its heading and lands on the line
            double spinRate = input.Steer * JumpPopFor(r.JumpMode).Spin * Math.Abs(r.SpinCharge);
            r.Spin += spinRate * dt;
            r.Heading += spinRate * dt;
            // FEAT-110: Up/W pitches forward (front flip), Down/S back (backflip)
            double want = (input.Tuck ? 1 : 0) - (input.Brake ? 1 : 0);
            // FEAT-311: the tuck speeds up only the rotation there was when it started (angular momentum conserved)
            if (want != r.TuckDir) { r.TuckDir = want; r.TuckT = want * r.FlipRate >= 0 ? 0 : TuckTime; r.TuckRate = Math.Abs(r.FlipRate); }
            if (want != 0 && r.TuckT < TuckTime)
            {
                r.TuckT += dt;
                double t = Math.Min(1, r.TuckT / TuckTime), s = t * t * (3 - 2 * t);
                r.FlipRate = want * Math.Min(FlipRate, r.TuckRate * InertiaOpen / (InertiaOpen + (InertiaTuck - InertiaOpen) * s));
            }
            else if (want != 0) r.FlipRate += (want * FlipRate - r.FlipRate) * Math.Min(1, dt * FlipEase);
            else r.FlipRate *= Math.Exp(-dt * FlipDecay);
            r.Flip += r.FlipRate * dt;
            double px = r.X, py = r.Y, pz = r.Z;
            r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z += r.Vz * dt;
            r.TravelYaw += spinRate * dt; // spin carries the swung board round with it
            Brake.PoseBoard(r);
            r.AirTime += dt;
            if (Grind.Catch(r, px, py, pz)) return; // onto a rail or box
            double g2 = Collision.GroundAt(r, r.X, r.Y, r.Z);
            if (r.Z <= g2) Tricks.Land(r, g2, input);
            r.Speed = Geom2D.Length(r.Vx, r.Vy, r.Vz);
        }

        /// <summary>
        /// Hold to charge, release to pop (impulse along the normal plus the slope direction). True when it popped. With
        /// `keepCoil` (on a rail) the spin's wind-up holds instead of letting go, so a spin carried on spins off.
        /// </summary>
        public static bool Jump(Rider r, double dt, Input input, double[] n, double ground, bool keepCoil = false)
        {
            bool charging = input.JumpHeld && !r.JumpCancelled;
            if (charging) JumpHold.Charge(r, dt);
            // the spin's wind-up, as the press leans the ollie's: a turn held while the jump charges coils the body that
            // way (signed as the steer), and the pop unleashes it; otherwise the coil lets go
            if (charging && input.Steer != 0)
                r.SpinCharge = Math.Max(-1, Math.Min(1, r.SpinCharge + input.Steer * dt / SpinWindTime));
            else if (!keepCoil) r.SpinCharge -= Math.Sign(r.SpinCharge) * Math.Min(Math.Abs(r.SpinCharge), dt / SpinWindFade);
            if (input.JumpReleased && r.JumpCharge > 0.1)
            {
                var P = JumpPopFor(r.JumpMode);
                double spring = r.Squat >= 0.6 || r.SquatUp < SquatSpringWindow ? P.Squat : 1;
                // a load keeps the ollie's flex by how near the meter's middle it is let go
                double share = JumpHold.PopShare(r);
                double flex = Math.Abs(r.Lean) > 0.5 ? 1 + (P.Ollie - 1) * share : 1;
                double pop = (P.Base + P.Charge * r.JumpCharge) * spring * flex;
                if (P.SlopeKick) { r.Vx += n[0] * pop; r.Vy += n[1] * pop; r.Vz = n[2] * pop + Math.Max(0, -(r.Vx * n[0] + r.Vy * n[1])); }
                else { r.Vx += n[0] * pop; r.Vy += n[1] * pop; r.Vz += n[2] * pop; }
                r.OnGround = false; r.AirTime = 0; r.Spin = 0; r.Flip = 0; r.FlipRate = 0; r.SpendJump();
                r.FlipRate = flex > 1 ? r.Lean * P.Pitch * share : 0; // an ollie leaves you rotating back a little, a nollie forward
                r.TuckDir = 0;
                if (r.Pressing) Press.EndPress(r, PressEnd.Clean); // FEAT-140: popped out of a press
                r.Z = ground + 0.05;
                return true;
            }
            if (!input.JumpHeld) r.JumpCharge = Math.Max(0, r.JumpCharge - dt * 3);
            return false;
        }

        /// <summary>how fast a snow bank turns a board riding into it (per s), and the bank height (m) where it turns fully</summary>
        const double BermTurnRate = 5, BermFull = 0.3;

        /// <summary>
        /// A ghost's snow bank turns a board riding into it along the run, as a luge wall does, instead of letting it
        /// climb over: the part of the travel up the bank is bent away, speed kept, and the board's heading turns with it.
        /// </summary>
        static void BermTurn(Rider r, double dt)
        {
            var p = r.SnowPatch;
            if (p == null) return;
            double h = p.Bank(r.X, r.Y);
            if (h <= 0) return;
            Collision.BankSlope(p, r.X, r.Y, out double gx, out double gy);
            double gl = Geom2D.Length(gx, gy);
            if (gl < 1e-6) return;
            double ux = gx / gl, uy = gy / gl; // up the bank
            double into = r.Vx * ux + r.Vy * uy;
            if (into <= 0) return;
            double spd = Geom2D.Length(r.Vx, r.Vy), before = Math.Atan2(r.Vx, r.Vy);
            double k = Math.Min(1, BermTurnRate * dt * Math.Min(1, h / BermFull));
            r.Vx -= ux * into * k; r.Vy -= uy * into * k;
            double s2 = Geom2D.Length(r.Vx, r.Vy);
            if (s2 < 1e-6) return;
            r.Vx *= spd / s2; r.Vy *= spd / s2;
            double turn = Math.Atan2(r.Vx, r.Vy) - before;
            if (turn > Math.PI) turn -= 2 * Math.PI; else if (turn < -Math.PI) turn += 2 * Math.PI;
            r.Heading += turn; r.BoardYaw += turn;
        }

        /// <summary>Follow the ground after a step on the snow, and leave it over a convex rollover at speed (`spd` the
        /// speed before the step, `n` the ground normal it started on).</summary>
        public static void FollowGround(Rider r, double dt, double spd, double[] n)
        {
            var pack = r.Pack;
            double g2 = Collision.GroundAt(r, r.X, r.Y, r.Z);
            var n2 = Collision.GroundNormalAt(r, r.X, r.Y, r.Z, N2);
            double vzSurf = -(r.Vx * n2[0] + r.Vy * n2[1]) / Math.Max(0.2, n2[2]);
            double ballistic = r.Vz - G * dt;
            // FEAT-059: on a bump field the legs absorb only about 2 g
            double bumps = Math.Min(1, r.Surface.Moguls / 0.4);
            double lift = TakeoffLift - (TakeoffLift - 0.2) * bumps;
            // FEAT-277: a real lip bends over sharply along the line of travel; there the margin shrinks
            if (bumps < 1 && ballistic > spd * LipRise && ballistic > vzSurf + LipLift && ballistic <= vzSurf + lift && spd > 6)
                lift += (LipLift - lift) * LipShare(r) * (1 - bumps);
            if (ballistic > vzSurf + lift && spd > 6)
            {
                // the ground drops away faster than we fall: airborne
                r.OnGround = false; r.AirTime = 0; r.Spin = 0; r.Flip = 0; r.FlipRate = 0; r.TuckDir = 0;
                r.Z = Math.Max(r.Z, g2 + 0.02);
                double vzFace = -(r.Vx * n[0] + r.Vy * n[1]) / Math.Max(0.2, n[2]) - G * dt;
                double keep = Math.Max(vzSurf, Math.Min(ballistic, vzFace));
                r.Vz = vzSurf + (keep - vzSurf) * (1 - bumps);
                // BUG-141: off a rock's dome you never leave climbing faster than the snow under it
                var rb = Collision.RockBumpAt(r, r.X, r.Y);
                if (rb != null && rb.B > 0)
                {
                    var nt = pack.groundNormal(r.X, r.Y, NT, r.Z);
                    r.Vz = Math.Min(r.Vz, -(r.Vx * nt[0] + r.Vy * nt[1]) / Math.Max(0.2, nt[2]));
                }
                // off a ghost's snow bank, as off a rock's dome: never climbing faster than the ground under the bank,
                // also on the step that just went over its edge onto plain snow
                var bank = r.SnowPatch;
                if (bank != null && (bank.Bank(r.X, r.Y) > 0 || bank.Bank(r.X - r.Vx * dt, r.Y - r.Vy * dt) > 0))
                {
                    var nt = pack.groundNormal(r.X, r.Y, NT, r.Z);
                    r.Vz = Math.Min(r.Vz, -(r.Vx * nt[0] + r.Vy * nt[1]) / Math.Max(0.2, nt[2]));
                }
                // leaving a lip climbing with the board pre-loaded springs you up a little more
                if (bumps < 1 && r.Vz > spd * LipRise)
                {
                    double flex = LipFlex * Math.Max(0, Math.Abs(r.Lean) - 0.5) / 0.5;
                    r.Vz += LipPreload * Math.Max(r.JumpCharge, flex) * (1 - bumps);
                    r.SpendJump(); // the held jump is spent on the lip
                }
            }
            else
            {
                r.Z = g2;
                r.Vz = vzSurf;
                BermTurn(r, dt);
            }
            r.Speed = Geom2D.Length(r.Vx, r.Vy);
            r.MaxSpeed = Math.Max(r.MaxSpeed, r.Speed);
            r.Distance += spd * dt;
            r.LandingShock = Math.Max(0, r.LandingShock - dt * 3);
        }

        /// <summary>FEAT-277: how much the snow here is a lip, 0 (open snow) to 1: the slope behind minus the slope ahead
        /// along the line of travel, each a least-squares fit at 1 to LipSpan m. Terrain only.</summary>
        static double LipShare(Rider r)
        {
            var p = r.Pack;
            double h = Geom2D.Length(r.Vx, r.Vy), ux = r.Vx / h, uy = r.Vy / h;
            double h0 = p.groundHeight(r.X, r.Y, r.Z);
            double back = 0, ahead = 0, kk = 0;
            for (int i = 1; i <= LipSamples; i++)
            {
                double d = LipSpan * i / LipSamples;
                back += (h0 - p.groundHeight(r.X - ux * d, r.Y - uy * d, r.Z)) * d;
                ahead += (p.groundHeight(r.X + ux * d, r.Y + uy * d, r.Z) - h0) * d;
                kk += d * d;
            }
            double bend = (back - ahead) / kk;
            double t = Math.Min(1, Math.Max(0, (bend - LipBend0) / (LipBend1 - LipBend0)));
            return t * t * (3 - 2 * t);
        }
    }
}
