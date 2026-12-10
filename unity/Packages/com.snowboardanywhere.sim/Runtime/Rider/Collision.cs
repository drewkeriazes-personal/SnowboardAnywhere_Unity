using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>BUG-141: rockBumpAt's answer</summary>
    public sealed class RockBump
    {
        public double b, gx, gy;
        public RockDome dome;
    }

    /// <summary>Ground height and collisions (sim/rider/Collision.ts)</summary>
    public static class Collision
    {
        static readonly RockDome RD = new RockDome();
        static readonly RockBump RB = new RockBump { dome = RD };

        /// <summary>BUG-141: on Realistic a rock is ground you ride up and over: `b` how far its dome stands over the snow
        /// here and `gx`, `gy` its slope; null on Arcade, off the board and with no collider</summary>
        public static RockBump rockBumpAt(Rider r, double x, double y)
        {
            if (r.jumpMode != JumpMode.real || r.collider == null || r.onFoot || r.crashed > 0) return null;
            var d = r.collider.rockDome(x, y, ROCK_SPAN, RD);
            RB.b = d.h; RB.gx = d.gx; RB.gy = d.gy;
            return RB;
        }

        /// <summary>BUG-045: terrain or a bridge deck (BUG-141: or a rock on Realistic), or the top of a building</summary>
        public static double groundAt(Rider r, double x, double y, double z)
        {
            double g = r.pack.groundHeight(x, y, z);
            if (r.collider == null) return g;
            var rb = rockBumpAt(r, x, y);
            if (rb != null) g += rb.b;
            double f = r.collider.floorAt(x, y, z, 0.05);
            return f > g ? f : g;
        }

        /// <summary>BUG-141: the ground's normal with a rock's dome on Realistic, as groundAt's height</summary>
        public static double[] groundNormalAt(Rider r, double x, double y, double z, double[] @out = null)
        {
            var n = r.pack.groundNormal(x, y, @out, z);
            var rb = rockBumpAt(r, x, y);
            if (rb != null && rb.b > 0)
            {
                double nz = Math.Max(0.2, n[2]), hx = -n[0] / nz + rb.gx, hy = -n[1] / nz + rb.gy, l = Geom2D.Length(hx, hy, 1);
                n[0] = -hx / l; n[1] = -hy / l; n[2] = 1 / l;
            }
            return n;
        }

        /// <summary>BUG-141: stepping onto a rock's dome on Realistic, met square on where its rim is a face: back off its
        /// edge, bounced, thrown over 7 m/s. True when it stopped you.</summary>
        static bool rockFace(Rider r)
        {
            var rb = rockBumpAt(r, r.x, r.y);
            bool on = rb != null && rb.b > 0;
            bool was = r.rockOn; r.rockOn = on;
            if (!on || was) return false;
            var D = rb.dome;
            double dx = r.x - D.cx, dy = r.y - D.cy, len = Geom2D.Length(dx, dy), d = len > 0 ? len : 1e-3, nx = dx / d, ny = dy / d;
            double sp = Geom2D.Length(r.vx, r.vy), spd = sp > 0 ? sp : 1, vn = r.vx * nx + r.vy * ny, headOn = Math.Max(0, -vn / spd);
            if (2 * D.H / D.r * headOn <= ROCK_FACE) return false;
            r.lastHit = "wall"; r.hitSpeed = -vn; r.rockOn = false;
            r.x = D.cx + nx * (D.r + 0.01); r.y = D.cy + ny * (D.r + 0.01); r.z = r.pack.groundHeight(r.x, r.y);
            if (-vn > 7) r.crash(1.2, 0);
            r.vx -= 1.4 * vn * nx; r.vy -= 1.4 * vn * ny; r.vx *= 0.6; r.vy *= 0.6;
            return true;
        }

        /// <summary>Riding into trees, rocks and walls: ride up a rampable rock, slide along a glancing hit, bounce off (or crash on) a square one.</summary>
        public static void rideCollide(Rider r)
        {
            if (r.collider == null) return;
            if (r.jumpMode == JumpMode.real && rockFace(r)) return;
            var hit = r.collider.resolve(r.x, r.y, r.z, BODY_R);
            if (hit == null) return;
            if (hit.inside) { r.x = hit.x; r.y = hit.y; }
            double vn = r.vx * hit.nx + r.vy * hit.ny;
            double sp = Geom2D.Length(r.vx, r.vy), spdNow = sp > 0 ? sp : 1;
            double headOn = -vn / spdNow;
            if (!(vn < 0)) return; // moving into the obstacle only
            bool real = r.jumpMode == JumpMode.real;
            if (real && hit.kind == 1 && !double.IsNaN(hit.ground)) return;
            if (hit.kind == 1 && !real)
            {
                r.lastHit = "ramp";
                double h = Math.Max(0.3, hit.top - r.z);
                double launch = Math.Min(0.9, 0.25 + 0.9 * headOn) * Math.Min(1, h / 1.5);
                r.vz = Math.Max(r.vz, spdNow * launch * ROCK_RAMP_ARCADE_KICK + ROCK_RAMP_ARCADE_BASE);
                r.vx *= 1 - ROCK_RAMP_ARCADE_LOSS * headOn; r.vy *= 1 - ROCK_RAMP_ARCADE_LOSS * headOn;
                r.z = Math.Max(r.z, hit.top - 0.3);
                r.onGround = false; r.airTime = 0; r.spin = 0; r.flip = 0; r.flipRate = 0;
                r.landingShock = 0.3;
            }
            else if (headOn < 0.5)
            {
                r.lastHit = "graze"; r.hitSpeed = -vn;
                r.x = hit.x; r.y = hit.y;
                r.vx -= vn * hit.nx; r.vy -= vn * hit.ny;
                r.vx *= 0.85; r.vy *= 0.85;
                r.landingShock = 0.25;
            }
            else
            {
                r.lastHit = "wall"; r.hitSpeed = -vn;
                r.x = hit.x; r.y = hit.y;
                if (-vn > 7) r.crash(1.2, 0);
                r.vx -= 1.4 * vn * hit.nx; r.vy -= 1.4 * vn * hit.ny;
                r.vx *= 0.6; r.vy *= 0.6;
            }
        }

        static double into(Hit hit, double vx, double vy) => Math.Min(0, vx * hit.nx + vy * hit.ny);

        /// <summary>On-foot collisions: push out of trunks, rocks, walls and railings and stop going into them.</summary>
        public static void collide(Rider r, double rad, bool walking = false)
        {
            if (r.collider == null) return;
            var hit = r.collider.resolve(r.x, r.y, r.z, rad);
            if (hit == null) return;
            if (walking && hit.ledge && !hit.inside)
            {
                double px = hit.x - hit.nx * (rad + 0.15), py = hit.y - hit.ny * (rad + 0.15);
                double top = r.collider.floorAt(px, py, r.z, STEP_UP);
                if (top > r.z && !double.IsInfinity(top) && !double.IsNaN(top) && (r.walkVx * hit.nx + r.walkVy * hit.ny) < 0)
                {
                    r.mantleFrom[0] = hit.x; r.mantleFrom[1] = hit.y; r.mantleFrom[2] = r.z;
                    r.mantleTo[0] = px; r.mantleTo[1] = py; r.mantleTo[2] = top;
                    r.x = hit.x; r.y = hit.y; r.stepT = 1e-3;
                    return;
                }
            }
            r.x = hit.x; r.y = hit.y;
            double d = into(hit, r.vx, r.vy); r.vx -= d * hit.nx; r.vy -= d * hit.ny;
            d = into(hit, r.walkVx, r.walkVy); r.walkVx -= d * hit.nx; r.walkVy -= d * hit.ny;
            d = into(hit, r.slideVx, r.slideVy); r.slideVx -= d * hit.nx; r.slideVy -= d * hit.ny;
        }
    }
}
