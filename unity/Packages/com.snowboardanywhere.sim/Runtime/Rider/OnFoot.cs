using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-067 on foot: strapping in and out, walking, climbing and slipping (sim/rider/OnFoot.ts)</summary>
    public static class OnFoot
    {
        /// <summary>How far a boot sinks (m): 70% of the snow depth under the rider, at least 4 mm.</summary>
        public static double bootSink(SnowState snow) => Math.Max(0.004, snow.depth * 0.7);

        static double ease(double t) => t * t * (3 - 2 * t);

        /// <summary>Unstrapping or strapping in: stand where you are while the bindings are worked.</summary>
        public static void strapStep(Rider r, double dt, double ground)
        {
            double f = Math.Exp(-dt * 8);
            r.vx *= f; r.vy *= f;
            r.x += r.vx * dt; r.y += r.vy * dt;
            r.z = ground; r.vz = 0; r.onGround = true;
            r.speed = DetMath.hypot(r.vx, r.vy);
            r.edge = 0; r.turnRadius = double.PositiveInfinity; r.turnRate = 0; r.carveAcc = 0; r.lateralG = 0; r.skid = 0; r.jumpCharge = 0; r.landingShock = 0;
            r.sink = bootSink(r.snow);
            r.squareBoard();
            r.strapT += dt;
            if (r.strapState == StrapState.off && r.strapT >= UNSTRAP_TIME)
            {
                r.strapState = StrapState.none; r.onFoot = true; r.strapT = 0;
                r.stamina = STAMINA; r.tired = false;
                r.walkVx = r.vx; r.walkVy = r.vy; r.slideVx = r.slideVy = 0;
            }
            else if (r.strapState == StrapState.on && r.strapT >= STRAP_TIME)
            {
                r.strapState = StrapState.none; r.onFoot = false; r.strapT = 0;
                r.vx = r.vy = 0; r.speed = 0;
                // FEAT-139: strapped in the normal stance; goofy is drawn turned round, so the heading turns round under it
                r.@switch = false;
                if (r.toeSign < 0) { r.heading += Math.PI; r.squareBoard(); }
            }
        }

        /// <summary>
        /// On foot (FEAT-067). Steer turns, tuck walks forward, brake walks backward slowly, grab sprints for a few
        /// seconds of stamina, jump hops. Speed falls with the uphill grade and the boot sink; too steep you slide back.
        /// </summary>
        public static void walkStep(Rider r, double dt, Input input, double[] n, double ground)
        {
            r.sink = bootSink(r.snow);
            r.edge = 0; r.turnRadius = double.PositiveInfinity; r.turnRate = 0; r.carveAcc = 0; r.lateralG = 0; r.skid = 0; r.jumpCharge = 0;
            r.landingShock = Math.Max(0, r.landingShock - dt * 3);
            r.squareBoard();
            // hop on the press edge
            bool hop = input.jumpHeld && !r.hopHeld;
            r.hopHeld = input.jumpHeld;
            // BUG-045: a mantle in progress: up the wall first, then over the edge, then stand
            if (r.mantle > 0)
            {
                r.mantle = Math.Min(1, r.mantle + dt / MANTLE_TIME);
                double[] a = r.mantleFrom, b = r.mantleTo;
                double m = r.mantle;
                double up = Math.Min(1, m / 0.6), over = Math.Max(0, (m - 0.45) / 0.55);
                r.x = a[0] + (b[0] - a[0]) * ease(over); r.y = a[1] + (b[1] - a[1]) * ease(over);
                r.z = a[2] + (b[2] - a[2]) * ease(up);
                r.vx = r.vy = r.vz = r.walkVx = r.walkVy = r.slideVx = r.slideVy = 0; r.speed = 0;
                r.onGround = true;
                if (r.mantle >= 1) r.mantle = 0;
                return;
            }
            // BUG-045: a step up onto a low ledge, eased so the camera and board do not pop
            if (r.stepT > 0)
            {
                r.stepT = Math.Min(1, r.stepT + dt / STEP_TIME);
                double[] a = r.mantleFrom, b = r.mantleTo;
                double m = r.stepT;
                double up = Math.Min(1, m / 0.6);
                r.x = a[0] + (b[0] - a[0]) * m; r.y = a[1] + (b[1] - a[1]) * m;
                r.z = a[2] + (b[2] - a[2]) * ease(up);
                r.vz = 0; r.onGround = true;
                r.speed = DetMath.hypot(r.walkVx, r.walkVy);
                r.distance += r.speed * dt;
                if (r.stepT >= 1) r.stepT = 0;
                return;
            }
            // BUG-045: jump into a chest-high ledge to climb onto it
            if (hop && r.onGround && r.collider != null)
            {
                double hx0 = Math.Sin(r.heading), hy0 = Math.Cos(r.heading);
                double px = r.x + hx0 * MANTLE_PROBE, py = r.y + hy0 * MANTLE_PROBE;
                double top = r.collider.floorAt(px, py, r.z, CLIMB_UP);
                if (top > r.z + STEP_UP * 0.5)
                {
                    r.mantleFrom[0] = r.x; r.mantleFrom[1] = r.y; r.mantleFrom[2] = r.z;
                    r.mantleTo[0] = r.x + hx0 * (MANTLE_PROBE + 0.2); r.mantleTo[1] = r.y + hy0 * (MANTLE_PROBE + 0.2); r.mantleTo[2] = top;
                    if (r.collider.floorAt(r.mantleTo[0], r.mantleTo[1], r.z, CLIMB_UP) < top) { r.mantleTo[0] = px; r.mantleTo[1] = py; }
                    r.mantle = 1e-3;
                    return;
                }
            }
            if (!r.onGround)
            {
                r.vz -= G * dt;
                r.x += r.vx * dt; r.y += r.vy * dt; r.z += r.vz * dt;
                r.airTime += dt;
                double g2 = Collision.groundAt(r, r.x, r.y, r.z);
                if (r.z <= g2) { r.z = g2; r.vz = 0; r.onGround = true; r.airTime = 0; r.landingShock = 0.3; }
                Collision.collide(r, 0.3);
                r.speed = DetMath.hypot(r.vx, r.vy);
                return;
            }
            r.heading += input.steer * (r.sprinting ? 2.0 : 2.6) * dt;
            double hx = Math.Sin(r.heading), hy = Math.Cos(r.heading);
            double fwd = input.tuck ? 1 : input.brake ? -1 : 0;
            // grade along the way you are walking, at body scale (+ = uphill)
            var pack = r.pack;
            double dir = fwd < 0 ? -1 : 1, hl = BODY_L / 2;
            double rise = pack.groundHeight(r.x + hx * hl * dir, r.y + hy * hl * dir) - pack.groundHeight(r.x - hx * hl * dir, r.y - hy * hl * dir);
            double grade = double.IsNaN(rise) ? 0 : rise / BODY_L;
            double steep = Math.Atan(Math.Max(0, grade)) / D2R;
            r.walkSlopeDeg = Math.Atan(grade) / D2R;
            r.crawling = fwd > 0 && steep >= CLIMB_MAX && steep < CRAWL_MAX;
            // stamina: a few seconds of sprint, then a run until it comes back
            bool wantSprint = input.grab && fwd > 0;
            if (r.stamina <= 0) r.tired = true;
            if (r.tired && r.stamina >= STAMINA_RESUME) r.tired = false;
            r.sprinting = wantSprint && !r.tired && r.speed > (r.crawling ? 0.15 : 0.5);
            if (r.sprinting) r.stamina = Math.Max(0, r.stamina - dt);
            else r.stamina = Math.Min(STAMINA, r.stamina + dt * (fwd == 0 ? 0.8 : 0.45));
            double sprintF = wantSprint && !r.tired ? CRAWL_SPRINT : 1;
            double @base;
            if (r.crawling)
                @base = CRAWL * sprintF * Math.Max(CRAWL_FLOOR, Math.Min(1, (CRAWL_MAX - steep) / 8)) * Math.Max(SINK_FLOOR, 1 - CRAWL_SINK * SINK_SLOW * r.sink);
            else
            {
                double slopeF = grade > 0 ? Math.Max(0.4, 1 - 0.8 * grade) : Math.Max(0.7, 1 + 0.6 * grade);
                @base = fwd > 0 ? (wantSprint ? (r.tired ? JOG : SPRINT) : WALK) : fwd < 0 ? -BACK : 0;
                @base *= slopeF * Math.Max(SINK_FLOOR, 1 - SINK_SLOW * r.sink);
            }
            if (fwd > 0 && grade > 0 && steep < CRAWL_MAX) @base = Math.Max(@base, CLIMB_MIN_PACE * sprintF);
            @base *= 1 - 0.6 * r.squat; // hunkered down (FEAT-111): a slow duck walk
            bool climbingTooSteep = fwd != 0 && steep >= CRAWL_MAX;
            if (climbingTooSteep && r.slipT <= 0) r.slipT = 0.7;
            if (r.slipT > 0) { r.slipT -= dt; @base = 0; r.crawling = false; r.sprinting = false; }
            // walk velocity eases toward the target (quicker to stop than to start)
            double tx = hx * @base, ty = hy * @base;
            double k = 1 - Math.Exp(-dt * (@base == 0 ? 10 : 6));
            r.walkVx += (tx - r.walkVx) * k; r.walkVy += (ty - r.walkVy) * k;
            // slipping: too steep to climb (and trying to) or to stand on at all, both at body scale
            double fall = DetMath.hypot(n[0], n[1]);
            double fallDeg = 0;
            if (fall > 0.05)
            {
                double dx = (n[0] / fall) * hl, dy = (n[1] / fall) * hl; // downhill
                double drop = pack.groundHeight(r.x - dx, r.y - dy) - pack.groundHeight(r.x + dx, r.y + dy);
                fallDeg = double.IsNaN(drop) ? 0 : Math.Atan(Math.Max(0, drop) / BODY_L) / D2R;
            }
            if ((r.slipT > 0 || fallDeg > CRAWL_MAX) && fall > 0.05)
            {
                double th = Math.Max(steep, fallDeg) * D2R;
                double a = Math.Max(2.5, G * (Math.Sin(th) - Math.Cos(th) * Math.Tan(30 * D2R)));
                r.slideVx += (n[0] / fall) * a * dt; r.slideVy += (n[1] / fall) * a * dt;
                double sl = DetMath.hypot(r.slideVx, r.slideVy);
                if (sl > 5) { r.slideVx *= 5 / sl; r.slideVy *= 5 / sl; }
            }
            else
            {
                double f = Math.Exp(-dt * 5);
                r.slideVx *= f; r.slideVy *= f;
            }
            r.vx = r.walkVx + r.slideVx; r.vy = r.walkVy + r.slideVy;
            r.x += r.vx * dt; r.y += r.vy * dt;
            r.z = Collision.groundAt(r, r.x, r.y, r.z);
            r.vz = 0;
            if (hop) { r.vz = 2.6; r.onGround = false; r.airTime = 0; r.z += 0.02; }
            Collision.collide(r, 0.3, true);
            r.speed = DetMath.hypot(r.vx, r.vy);
            r.distance += r.speed * dt;
            double work = r.sprinting || r.crawling ? 1 : (fwd != 0 && grade > 0.15 ? Math.Min(0.7, grade) : 0) + (r.tired ? 0.4 : 0);
            r.exertion += (Math.Min(1, work) - r.exertion) * Math.Min(1, dt * (work > r.exertion ? 0.8 : 0.25));
        }
    }
}
