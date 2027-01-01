using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Jumps, the air and leaving the snow (sim/rider/Jumps.ts)</summary>
    public static class Jumps
    {
        static readonly double[] N2 = new double[3], NT = new double[3];

        /// <summary>One step in the air: gravity, spin and flip control, then the landing when the ground comes up, or a hit.</summary>
        public static void AirStep(Rider r, double dt, Input input)
        {
            LatePopStep(r, dt, input);
            RailAim.Step(r, dt, input);
            Turn(r, dt, input);
            r.Vz -= G * dt;
            double px = r.X, py = r.Y, pz = r.Z;
            r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z += r.Vz * dt;
            r.AirTime += dt;
            if (Grind.Catch(r, px, py, pz)) return; // onto a rail or box
            double g2 = Collision.AirGround(r, pz);
            if (r.Z <= g2) Tricks.Land(r, g2, input);
            else Collision.AirCollide(r); // what he lands against is the snow step's
            r.Speed = Geom2D.Length(r.Vx, r.Vy, r.Vz);
        }

        /// <summary>One step of what the rider does with himself in the air: the edge and the brake let go, and he spins and flips.</summary>
        internal static void Turn(Rider r, double dt, Input input)
        {
            r.LateralG *= Math.Exp(-dt * 4);
            // the board squares up quickly once off the snow, unless it is asked across a rail he is coming down on
            double late = Math.Clamp((r.AirTime - r.LateFrom) / LateEase, 0, 1), turn = AirSwing.Late(r, late);
            double steer = AirSwing.Step(r, dt, input.Steer, turn, out bool swings);
            if (!RailTurn.InTheHop(r, dt) && !swings) r.BrakeAmt = Math.Max(0, r.BrakeAmt - dt / 0.15);
            // coming down on a rail the triggers turn the board and the stick holds the line: only a spin he wound up spins him
            bool straight = AirSwing.Railed(r);
            r.BrakeAcc = 0; r.Scrape *= Math.Exp(-dt * 10); r.Slip = 0;
            r.Edge *= Math.Exp(-dt * 5); r.EdgeTarget = 0; r.BrakePsi *= Math.Exp(-dt * 8); r.TurnRadius = double.PositiveInfinity; r.TurnRate = 0; r.CarveAcc = 0;
            if (r.BrakeAmt == 0) r.BrakeSide = 0;
            r.HardCarve = Math.Max(0, r.HardCarve - dt / HardIn); r.HardDrive = 0; r.CarveShort = 0; // FEAT-148
            // air control: the steer spins as far as the wind-up coiled on the snow lets it, and with none only by the late
            // share, which a hop off a bump has none of, so it holds its heading and lands on the line
            var tune = r.AirTune;
            double coil = Math.Abs(r.SpinCharge);
            double spinRate = steer * JumpPopFor(r.JumpMode).Spin * (coil + (straight ? 0 : (1 - coil) * tune.Spin * turn));
            spinRate += r.Rail.Crooked ? RailTurn.Rate(r, dt) : AirSwing.Extra(r, dt, spinRate);
            r.SpinRate = spinRate;
            r.Spin += spinRate * dt;
            r.Heading += spinRate * dt;
            // FEAT-110: Up/W pitches forward (front flip), Down/S back (backflip)
            double want = straight ? 0 : (input.Tuck ? 1 : 0) - (input.Brake ? 1 : 0);
            if (!r.FlipLoaded && tune.Flip < 360) LateFlip(r, dt, want, tune.Flip * D2R, late);
            else Flip(r, dt, want);
            r.Flip += r.FlipRate * dt;
            r.TravelYaw += spinRate * dt; // spin carries the swung board round with it
            Brake.PoseBoard(r);
        }

        /// <summary>a flip with no nollie or ollie loaded: W / S (`want`) pitch the rider as far as `most` (rad) and hold there</summary>
        static void LateFlip(Rider r, double dt, double want, double most, double late)
        {
            if (want == 0) { r.FlipRate *= Math.Exp(-dt * FlipDecay); return; }
            double rate = want * late * Math.Min(FlipRate, LateFlipPull * Math.Max(0, most - want * r.Flip));
            r.FlipRate += (rate - r.FlipRate) * Math.Min(1, dt * FlipEase);
        }

        /// <summary>the flip rate toward `want` (+1 front, -1 back, 0 let go), through the tuck</summary>
        static void Flip(Rider r, double dt, double want)
        {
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
        }

        /// <summary>a jump let go just after the takeoff pops as from the lip; past the wait it is spent or lost as ever</summary>
        internal static void LatePopStep(Rider r, double dt, Input input)
        {
            var late = r.LatePop;
            if (!(late.Left > 0)) return;
            if (input.JumpReleased && r.JumpCharge > 0.1)
            {
                r.Vz -= late.Lift;
                Pop(r, late.N);
                r.PoppedKicker = r.OffKicker;
                return;
            }
            if (late.Left <= dt) r.EndLatePop();
            else late.Left -= dt;
        }

        /// <summary>where in the air a trick with no set-up starts to answer, for a rider leaving the snow here (Tuning.LateOpen)</summary>
        static double LateFrom(Rider r, bool built, double bumps)
        {
            if (built) return LateAtOnce;
            if (bumps >= LateBumps) return LateNever;
            return r.Vz > Geom2D.Length(r.Vx, r.Vy) * LipRise && LipShare(r) > 0.5 ? LateAtOnce : LateOpen;
        }

        internal static double Bumps(Rider r) => Math.Min(1, r.Surface.Moguls / 0.4);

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
            double winds = AirSwing.Winds(r, input.Steer);
            if (charging && winds != 0 && RailAim.Winds(r))
                r.SpinCharge = Math.Max(-1, Math.Min(1, r.SpinCharge + winds * dt / SpinWindTime));
            else if (!keepCoil) r.SpinCharge -= Math.Sign(r.SpinCharge) * Math.Min(Math.Abs(r.SpinCharge), dt / SpinWindFade);
            if (input.JumpReleased && r.JumpCharge > 0.1)
            {
                // on a jib the park is under the rail (keepCoil), else it is this snow
                var built = r.Built;
                bool park = keepCoil || (built != null && built.At(r.X, r.Y) != 0);
                double from = LateFrom(r, park, Bumps(r));
                double boost = 1;
                if (built != null && !keepCoil && r.Vz > 0)
                {
                    boost = built.LipBoost(r.X, r.Y, r.X, r.Y);
                    // let go on the last step of the face, which has carried him over the lip
                    if (!(boost > 1)) boost = built.LipBoost(r.X - r.Vx * dt, r.Y - r.Vy * dt, r.X, r.Y);
                }
                if (boost > 1) Boost(r, boost);
                r.LeaveSnow(from);
                r.PoppedKicker = boost > 1;
                Pop(r, n);
                r.Z = ground + 0.05;
                return true;
            }
            if (!input.JumpHeld) r.JumpCharge = Math.Max(0, r.JumpCharge - dt * 3);
            return false;
        }

        /// <summary>the held jump let go: its impulse along the snow's normal `n`, and the turn over a loaded nose or tail</summary>
        internal static void Pop(Rider r, double[] n)
        {
            var P = JumpPopFor(r.JumpMode);
            double spring = r.Squat >= 0.6 || r.SquatUp < SquatSpringWindow ? P.Squat : 1;
            // a load keeps the ollie's flex by how near the meter's middle it is let go
            double share = JumpHold.PopShare(r);
            r.FlipLoaded |= Math.Abs(r.Lean) > 0.5; // a late pop keeps what the takeoff had
            double flex = r.FlipLoaded ? 1 + (P.Ollie - 1) * share : 1;
            double pop = (P.Base + P.Charge * r.JumpCharge) * spring * flex * r.Feel.Pop;
            r.Vx += n[0] * pop; r.Vy += n[1] * pop;
            if (P.SlopeKick) r.Vz = n[2] * pop + Math.Max(0, -(r.Vx * n[0] + r.Vy * n[1]));
            else r.Vz += n[2] * pop;
            r.SpendJump();
            r.FlipRate = flex > 1 ? r.Lean * P.Pitch * share : 0; // an ollie leaves you rotating back a little, a nollie forward
            if (r.Pressing) Press.EndPress(r, PressEnd.Clean); // FEAT-140: popped out of a press
        }

        /// <summary>the most of the climb soft knees take: a flat lip still sends him over its deck</summary>
        const double SoakMost = 0.4;

        /// <summary>a kicker's launch: `boost` times the speed (JumpSpec.LipBoost), as far as the tune takes it</summary>
        static void Boost(Rider r, double boost)
        {
            double k = 1 + (boost - 1) * r.AirTune.Lip;
            r.Vx *= k; r.Vy *= k; r.Vz *= k;
            r.OffKicker = boost > 1;
        }

        /// <summary>
        /// what a drop of this many metres onto the flat makes of a landing out of this air, where a kicker's limits judge it; null
        /// anywhere else
        /// </summary>
        internal static LandingQuality? OffKicker(Rider r, double drop) =>
            r.OffKicker || r.PoppedKicker ? r.AirTune.OffKicker(drop, r.PoppedKicker) : null;

        /// <summary>
        /// Built snow turns the speed with it: after a step from the normal `n` onto `n2` the velocity loses its part into (or
        /// off) the new snow, as a landing does, so a ramp's curve trades speed for climb and a crease costs. Without it the
        /// speed over the map holds and every ramp adds some.
        /// </summary>
        static void TurnWithSnow(Rider r, double[] n, double[] n2)
        {
            double vz = -(r.Vx * n[0] + r.Vy * n[1]) / Math.Max(0.2, n[2]);
            double into = (r.Vx * n2[0] + r.Vy * n2[1] + vz * n2[2]) * r.AirTune.Ramp;
            r.Vx -= into * n2[0]; r.Vy -= into * n2[1];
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
        public static void FollowGround(Rider r, double dt, double spd, double[] n, Input input)
        {
            var pack = r.Pack;
            double g2 = Collision.GroundAt(r, r.X, r.Y, r.Z);
            var n2 = Collision.GroundNormalAt(r, r.X, r.Y, r.Z, N2);
            double vzSurf = -(r.Vx * n2[0] + r.Vy * n2[1]) / Math.Max(0.2, n2[2]);
            double ballistic = r.Vz - G * dt;
            // FEAT-059: on a bump field the legs absorb only about 2 g
            double bumps = Bumps(r);
            double lift = TakeoffLift - (TakeoffLift - 0.2) * bumps;
            double soft = r.Surface.Soft;
            if (soft > 0) lift += (SoftLiftStiff + (SoftLiftKnees - SoftLiftStiff) * r.Squat - lift) * soft;
            var built = r.Built;
            double px = r.X - r.Vx * dt, py = r.Y - r.Vy * dt;
            bool park = built != null && (built.At(px, py) != 0 || built.At(r.X, r.Y) != 0);
            double boost = park && r.AirTune.Lip > 0 ? built.LipBoost(px, py, r.X, r.Y) : 1;
            double least = boost > 1 ? KickerSpeed : TakeoffSpeed;
            // FEAT-277: a real lip bends over sharply along the line of travel; there the margin shrinks
            if (bumps < 1 && ballistic > spd * LipRise && ballistic > vzSurf + LipLift && ballistic <= vzSurf + lift && spd > least)
                lift += (LipLift - lift) * LipShare(r) * (1 - bumps);
            if (ballistic > vzSurf + lift && spd > least)
            {
                // the ground drops away faster than we fall: airborne
                r.LeaveSnow(LateOpen, Math.Abs(r.Lean) > 0.5);
                r.Z = Math.Max(r.Z, g2 + 0.02);
                double vzFace = -(r.Vx * n[0] + r.Vy * n[1]) / Math.Max(0.2, n[2]) - G * dt;
                double keep = Math.Max(vzSurf, Math.Min(ballistic, vzFace));
                r.Vz = vzSurf + (keep - vzSurf) * (1 - bumps) * (1 - soft * r.Squat); // soft knees take the kick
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
                r.LateFrom = LateFrom(r, park, bumps);
                if (boost > 1) Boost(r, boost);
                // leaving a lip climbing with the board pre-loaded springs you up a little more
                bool lip = bumps < 1 && r.Vz > spd * LipRise;
                double preload = 0;
                if (lip)
                {
                    double flex = LipFlex * Math.Max(0, Math.Abs(r.Lean) - 0.5) / 0.5;
                    preload = LipPreload * Math.Max(r.JumpCharge, flex) * (1 - bumps);
                    r.Vz += preload;
                    // knees held soft take some of the kicker's climb instead; with a jump charging they are a spring
                    if (r.OffKicker && !input.JumpHeld) r.Vz -= Math.Min(SoakMost * r.Vz, r.AirTune.Soak * r.Squat);
                }
                // the held jump is spent on the lip, unless it is let go right after it
                r.LatePop.Open(r.AirTune.Pop, n, preload, lip);
                if (lip && !(r.LatePop.Left > 0)) r.SpendJump();
            }
            else
            {
                r.Z = g2;
                if (park) { TurnWithSnow(r, n, n2); vzSurf = -(r.Vx * n2[0] + r.Vy * n2[1]) / Math.Max(0.2, n2[2]); }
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
