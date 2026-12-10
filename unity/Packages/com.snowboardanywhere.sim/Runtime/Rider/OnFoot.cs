using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-067 on foot: strapping in and out, walking, climbing and slipping (sim/rider/OnFoot.ts)</summary>
    public static class OnFoot
    {
        /// <summary>How far a boot sinks (m): 70% of the snow depth under the rider, at least 4 mm.</summary>
        public static double BootSink(SnowState snow) => Math.Max(0.004, snow.depth * 0.7);

        static double Ease(double t) => t * t * (3 - 2 * t);

        /// <summary>Unstrapping or strapping in: stand where you are while the bindings are worked.</summary>
        public static void StrapStep(Rider r, double dt, double ground)
        {
            double f = Math.Exp(-dt * 8);
            r.Vx *= f; r.Vy *= f;
            r.X += r.Vx * dt; r.Y += r.Vy * dt;
            r.Z = ground; r.Vz = 0; r.OnGround = true;
            r.Speed = Geom2D.Length(r.Vx, r.Vy);
            r.Edge = 0; r.TurnRadius = double.PositiveInfinity; r.TurnRate = 0; r.CarveAcc = 0; r.LateralG = 0; r.Skid = 0; r.JumpCharge = 0; r.LandingShock = 0;
            r.Sink = BootSink(r.Snow);
            r.SquareBoard();
            r.StrapT += dt;
            if (r.StrapState == StrapState.Off && r.StrapT >= UnstrapTime)
            {
                r.StrapState = StrapState.None; r.IsOnFoot = true; r.StrapT = 0;
                r.Stamina = Stamina; r.Tired = false;
                r.WalkVx = r.Vx; r.WalkVy = r.Vy; r.SlideVx = r.SlideVy = 0;
            }
            else if (r.StrapState == StrapState.On && r.StrapT >= StrapTime)
            {
                r.StrapState = StrapState.None; r.IsOnFoot = false; r.StrapT = 0;
                r.Vx = r.Vy = 0; r.Speed = 0;
                // FEAT-139: strapped in the normal stance; goofy is drawn turned round, so the heading turns round under it
                r.Switch = false;
                if (r.ToeSign < 0) { r.Heading += Math.PI; r.SquareBoard(); }
            }
        }

        /// <summary>
        /// On foot (FEAT-067). Steer turns, tuck walks forward, brake walks backward slowly, grab sprints for a few
        /// seconds of stamina, jump hops. Speed falls with the uphill grade and the boot sink; too steep you slide back.
        /// </summary>
        public static void WalkStep(Rider r, double dt, Input input, double[] n, double ground)
        {
            r.Sink = BootSink(r.Snow);
            r.Edge = 0; r.TurnRadius = double.PositiveInfinity; r.TurnRate = 0; r.CarveAcc = 0; r.LateralG = 0; r.Skid = 0; r.JumpCharge = 0;
            r.LandingShock = Math.Max(0, r.LandingShock - dt * 3);
            r.SquareBoard();
            // hop on the press edge
            bool hop = input.JumpHeld && !r.HopHeld;
            r.HopHeld = input.JumpHeld;
            // BUG-045: a mantle in progress: up the wall first, then over the edge, then stand
            if (r.Mantle > 0)
            {
                r.Mantle = Math.Min(1, r.Mantle + dt / MantleTime);
                double[] a = r.MantleFrom, b = r.MantleTo;
                double m = r.Mantle;
                double up = Math.Min(1, m / 0.6), over = Math.Max(0, (m - 0.45) / 0.55);
                r.X = a[0] + (b[0] - a[0]) * Ease(over); r.Y = a[1] + (b[1] - a[1]) * Ease(over);
                r.Z = a[2] + (b[2] - a[2]) * Ease(up);
                r.Vx = r.Vy = r.Vz = r.WalkVx = r.WalkVy = r.SlideVx = r.SlideVy = 0; r.Speed = 0;
                r.OnGround = true;
                if (r.Mantle >= 1) r.Mantle = 0;
                return;
            }
            // BUG-045: a step up onto a low ledge, eased so the camera and board do not pop
            if (r.StepT > 0)
            {
                r.StepT = Math.Min(1, r.StepT + dt / StepTime);
                double[] a = r.MantleFrom, b = r.MantleTo;
                double m = r.StepT;
                double up = Math.Min(1, m / 0.6);
                r.X = a[0] + (b[0] - a[0]) * m; r.Y = a[1] + (b[1] - a[1]) * m;
                r.Z = a[2] + (b[2] - a[2]) * Ease(up);
                r.Vz = 0; r.OnGround = true;
                r.Speed = Geom2D.Length(r.WalkVx, r.WalkVy);
                r.Distance += r.Speed * dt;
                if (r.StepT >= 1) r.StepT = 0;
                return;
            }
            // BUG-045: jump into a chest-high ledge to climb onto it
            if (hop && r.OnGround && r.Collider != null)
            {
                double hx0 = Math.Sin(r.Heading), hy0 = Math.Cos(r.Heading);
                double px = r.X + hx0 * MantleProbe, py = r.Y + hy0 * MantleProbe;
                double top = r.Collider.floorAt(px, py, r.Z, ClimbUp);
                if (top > r.Z + StepUp * 0.5)
                {
                    r.MantleFrom[0] = r.X; r.MantleFrom[1] = r.Y; r.MantleFrom[2] = r.Z;
                    r.MantleTo[0] = r.X + hx0 * (MantleProbe + 0.2); r.MantleTo[1] = r.Y + hy0 * (MantleProbe + 0.2); r.MantleTo[2] = top;
                    if (r.Collider.floorAt(r.MantleTo[0], r.MantleTo[1], r.Z, ClimbUp) < top) { r.MantleTo[0] = px; r.MantleTo[1] = py; }
                    r.Mantle = 1e-3;
                    return;
                }
            }
            if (!r.OnGround)
            {
                r.Vz -= G * dt;
                r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z += r.Vz * dt;
                r.AirTime += dt;
                double g2 = Collision.GroundAt(r, r.X, r.Y, r.Z);
                if (r.Z <= g2) { r.Z = g2; r.Vz = 0; r.OnGround = true; r.AirTime = 0; r.LandingShock = 0.3; }
                Collision.Collide(r, 0.3);
                r.Speed = Geom2D.Length(r.Vx, r.Vy);
                return;
            }
            r.Heading += input.Steer * (r.Sprinting ? 2.0 : 2.6) * dt;
            double hx = Math.Sin(r.Heading), hy = Math.Cos(r.Heading);
            double fwd = input.Tuck ? 1 : input.Brake ? -1 : 0;
            // grade along the way you are walking, at body scale (+ = uphill)
            var pack = r.Pack;
            double dir = fwd < 0 ? -1 : 1, hl = BodyL / 2;
            double rise = pack.groundHeight(r.X + hx * hl * dir, r.Y + hy * hl * dir) - pack.groundHeight(r.X - hx * hl * dir, r.Y - hy * hl * dir);
            double grade = double.IsNaN(rise) ? 0 : rise / BodyL;
            double steep = Math.Atan(Math.Max(0, grade)) / D2R;
            r.WalkSlopeDeg = Math.Atan(grade) / D2R;
            r.Crawling = fwd > 0 && steep >= ClimbMax && steep < CrawlMax;
            // stamina: a few seconds of sprint, then a run until it comes back
            bool wantSprint = input.Grab && fwd > 0;
            if (r.Stamina <= 0) r.Tired = true;
            if (r.Tired && r.Stamina >= StaminaResume) r.Tired = false;
            r.Sprinting = wantSprint && !r.Tired && r.Speed > (r.Crawling ? 0.15 : 0.5);
            if (r.Sprinting) r.Stamina = Math.Max(0, r.Stamina - dt);
            else r.Stamina = Math.Min(Stamina, r.Stamina + dt * (fwd == 0 ? 0.8 : 0.45));
            double sprintF = wantSprint && !r.Tired ? CrawlSprint : 1;
            double @base;
            if (r.Crawling)
                @base = Crawl * sprintF * Math.Max(CrawlFloor, Math.Min(1, (CrawlMax - steep) / 8)) * Math.Max(SinkFloor, 1 - CrawlSink * SinkSlow * r.Sink);
            else
            {
                double slopeF = grade > 0 ? Math.Max(0.4, 1 - 0.8 * grade) : Math.Max(0.7, 1 + 0.6 * grade);
                @base = fwd > 0 ? (wantSprint ? (r.Tired ? Jog : Sprint) : Walk) : fwd < 0 ? -Back : 0;
                @base *= slopeF * Math.Max(SinkFloor, 1 - SinkSlow * r.Sink);
            }
            if (fwd > 0 && grade > 0 && steep < CrawlMax) @base = Math.Max(@base, ClimbMinPace * sprintF);
            @base *= 1 - 0.6 * r.Squat; // hunkered down (FEAT-111): a slow duck walk
            bool climbingTooSteep = fwd != 0 && steep >= CrawlMax;
            if (climbingTooSteep && r.SlipT <= 0) r.SlipT = 0.7;
            if (r.SlipT > 0) { r.SlipT -= dt; @base = 0; r.Crawling = false; r.Sprinting = false; }
            // walk velocity eases toward the target (quicker to stop than to start)
            double tx = hx * @base, ty = hy * @base;
            double k = 1 - Math.Exp(-dt * (@base == 0 ? 10 : 6));
            r.WalkVx += (tx - r.WalkVx) * k; r.WalkVy += (ty - r.WalkVy) * k;
            // slipping: too steep to climb (and trying to) or to stand on at all, both at body scale
            double fall = Geom2D.Length(n[0], n[1]);
            double fallDeg = 0;
            if (fall > 0.05)
            {
                double dx = (n[0] / fall) * hl, dy = (n[1] / fall) * hl; // downhill
                double drop = pack.groundHeight(r.X - dx, r.Y - dy) - pack.groundHeight(r.X + dx, r.Y + dy);
                fallDeg = double.IsNaN(drop) ? 0 : Math.Atan(Math.Max(0, drop) / BodyL) / D2R;
            }
            if ((r.SlipT > 0 || fallDeg > CrawlMax) && fall > 0.05)
            {
                double th = Math.Max(steep, fallDeg) * D2R;
                double a = Math.Max(2.5, G * (Math.Sin(th) - Math.Cos(th) * Math.Tan(30 * D2R)));
                r.SlideVx += (n[0] / fall) * a * dt; r.SlideVy += (n[1] / fall) * a * dt;
                double sl = Geom2D.Length(r.SlideVx, r.SlideVy);
                if (sl > 5) { r.SlideVx *= 5 / sl; r.SlideVy *= 5 / sl; }
            }
            else
            {
                double f = Math.Exp(-dt * 5);
                r.SlideVx *= f; r.SlideVy *= f;
            }
            r.Vx = r.WalkVx + r.SlideVx; r.Vy = r.WalkVy + r.SlideVy;
            r.X += r.Vx * dt; r.Y += r.Vy * dt;
            r.Z = Collision.GroundAt(r, r.X, r.Y, r.Z);
            r.Vz = 0;
            if (hop) { r.Vz = 2.6; r.OnGround = false; r.AirTime = 0; r.Z += 0.02; }
            Collision.Collide(r, 0.3, true);
            r.Speed = Geom2D.Length(r.Vx, r.Vy);
            r.Distance += r.Speed * dt;
            double work = r.Sprinting || r.Crawling ? 1 : (fwd != 0 && grade > 0.15 ? Math.Min(0.7, grade) : 0) + (r.Tired ? 0.4 : 0);
            r.Exertion += (Math.Min(1, work) - r.Exertion) * Math.Min(1, dt * (work > r.Exertion ? 0.8 : 0.25));
        }
    }
}
