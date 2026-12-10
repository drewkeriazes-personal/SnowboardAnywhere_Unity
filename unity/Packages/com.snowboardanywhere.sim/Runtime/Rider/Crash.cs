using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-288: crashing and the crash slide (sim/rider/Crash.ts)</summary>
    public static class Crash
    {
        static readonly double[] N2 = new double[3];

        /// <summary>Start a crash: down for at least `minTime` s, the speed cut once by `loss`.</summary>
        public static void startCrash(Rider r, double minTime, double loss = CRASH_LOSS)
        {
            if (r.crashed <= 0)
            {
                r.crashT = 0; r.crashAir = false;
                r.vx *= 1 - loss; r.vy *= 1 - loss;
                r.speed = Geom2D.Length(r.vx, r.vy);
            }
            r.crashed = Math.Max(r.crashed, minTime);
        }

        /// <summary>body-on-snow friction now: tumbling, then sliding, by the snow here and the fall line setting</summary>
        public static double crashMu(Rider r)
        {
            var s = r.snow;
            double w = s.groomed + s.powder + s.chop + s.ice + s.slush + s.rock;
            double snow = w > 0 ? (s.groomed * CRASH_MU_GROOMED + s.powder * CRASH_MU_POWDER + s.chop * CRASH_MU_CHOP
                + s.ice * CRASH_MU_ICE + s.slush * CRASH_MU_SLUSH + s.rock * CRASH_MU_ROCK) / w : 1;
            double tumble = Math.Min(1, Math.Max(0, 1 - (r.crashT - CRASH_TUMBLE_T) / CRASH_TUMBLE_EASE));
            double assist = 1 + CRASH_ASSIST_MU * (1 - Math.Min(1, Math.Max(0, r.fallLine)));
            return (CRASH_MU_SLIDE + (CRASH_MU_TUMBLE - CRASH_MU_SLIDE) * tumble) * snow * assist;
        }

        /// <summary>
        /// One crashed step. Along the snow the body slides (gravity down the fall line, Coulomb friction, a little drag);
        /// off a drop it falls and lands again; trunks, rocks and walls still stop it. The crash ends once the minimum
        /// time is up and the body is down to CRASH_UP_SPEED on the snow, or at CRASH_MAX.
        /// </summary>
        public static void crashStep(Rider r, double dt, double[] n)
        {
            bool first = r.crashT == 0;
            r.crashT += dt;
            r.crashed -= dt;
            r.hardCarve = r.hardDrive = r.carveShort = r.washout = 0;
            if (r.crashAir)
            {
                r.vz -= G * dt;
                r.x += r.vx * dt; r.y += r.vy * dt; r.z += r.vz * dt;
                double g = Collision.groundAt(r, r.x, r.y, r.z);
                if (r.z <= g)
                {
                    // landed: the snow takes the speed into it, and a share of the slide with it
                    var n2 = r.pack.groundNormal(r.x, r.y, N2, r.z);
                    double vn = r.vx * n2[0] + r.vy * n2[1] + r.vz * n2[2];
                    if (vn < 0) { r.vx -= vn * n2[0]; r.vy -= vn * n2[1]; }
                    double keep = Math.Max(0, 1 - CRASH_LAND_DRAG * Math.Max(0, -vn));
                    r.vx *= keep; r.vy *= keep;
                    r.z = g; r.crashAir = false;
                    r.vz = -(r.vx * n2[0] + r.vy * n2[1]) / Math.Max(0.2, n2[2]);
                }
            }
            else
            {
                double mu = r.crashMu = crashMu(r);
                double gx = G * n[2] * n[0], gy = G * n[2] * n[1];
                double vx = r.vx + gx * dt, vy = r.vy + gy * dt;
                double spd = Geom2D.Length(vx, vy);
                double arrest = r.crashT > CRASH_ARREST_T ? CRASH_ARREST * Math.Min(1, r.crashT - CRASH_ARREST_T) : 0;
                double dec = (mu * G * n[2] + CRASH_DRAG * spd * spd + arrest) * dt;
                double k = spd > 1e-6 ? Math.Max(0, spd - dec) / spd : 0;
                vx *= k; vy *= k;
                r.vx = vx; r.vy = vy;
                r.x += vx * dt; r.y += vy * dt;
                // follow the snow, or leave it where it drops away faster than the body falls
                double g2 = Collision.groundAt(r, r.x, r.y, r.z);
                var n2 = r.pack.groundNormal(r.x, r.y, N2, r.z);
                double vzSurf = -(vx * n2[0] + vy * n2[1]) / Math.Max(0.2, n2[2]);
                double ballistic = r.vz - G * dt;
                bool rollover = ballistic > vzSurf + TAKEOFF_LIFT && spd > CRASH_ROLLOVER_SPEED;
                bool drop = g2 < r.z + ballistic * dt - CRASH_DROP;
                if (!first && (rollover || drop))
                {
                    r.crashAir = true;
                    r.vz = ballistic;
                    r.z = Math.Max(r.z + r.vz * dt, g2 + 0.02);
                }
                else { r.z = g2; r.vz = vzSurf; }
            }
            // trunks, rocks, walls and people: push out and take the speed into them
            if (r.collider != null)
            {
                var hit = r.collider.resolve(r.x, r.y, r.z, BODY_R);
                if (hit != null)
                {
                    r.x = hit.x; r.y = hit.y;
                    double vn = r.vx * hit.nx + r.vy * hit.ny;
                    if (vn < 0)
                    {
                        double sp = Geom2D.Length(r.vx, r.vy), spd = sp > 0 ? sp : 1;
                        double headOn = -vn / spd;
                        r.vx -= vn * hit.nx; r.vy -= vn * hit.ny;
                        r.vx *= 1 - CRASH_HIT_LOSS * headOn; r.vy *= 1 - CRASH_HIT_LOSS * headOn;
                        if (-vn > CRASH_WALL_SPEED) { r.lastHit = "wall"; r.hitSpeed = Math.Max(r.hitSpeed, -vn); }
                    }
                }
            }
            r.speed = Geom2D.Length(r.vx, r.vy);
            r.squareBoard();
            bool capped = r.crashT >= CRASH_MAX;
            if (r.crashed > 0) return;
            if ((r.speed < CRASH_UP_SPEED && !r.crashAir) || (capped && !r.crashAir))
            {
                if (capped) { r.vx = r.vy = 0; r.speed = 0; }
                r.crashed = 0; r.crashFall = 0; r.crashSide = 0;
            }
            else r.crashed = 1e-3; // still sliding (or falling): stay down
        }
    }
}
