using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>BUG-141: RockBumpAt's answer</summary>
    public sealed class RockBump
    {
        public double B, Gx, Gy;
        public RockDome Dome;
    }

    /// <summary>Ground height and collisions (sim/rider/Collision.ts)</summary>
    public static class Collision
    {
        static readonly RockDome RD = new RockDome();
        static readonly RockBump RB = new RockBump { Dome = RD };

        /// <summary>BUG-141: on Realistic a rock is ground you ride up and over: `b` how far its dome stands over the snow
        /// here and `gx`, `gy` its slope; null on Arcade, off the board and with no collider</summary>
        public static RockBump RockBumpAt(Rider r, double x, double y)
        {
            if (r.JumpMode != JumpMode.Real || r.Collider == null || r.IsOnFoot || r.Crashed > 0) return null;
            var d = r.Collider.rockDome(x, y, RockSpan, RD);
            RB.B = d.h; RB.Gx = d.gx; RB.Gy = d.gy;
            return RB;
        }

        /// <summary>BUG-045: terrain or a bridge deck (BUG-141: or a rock on Realistic), or the top of a building</summary>
        public static double GroundAt(Rider r, double x, double y, double z)
        {
            double g = r.Pack.groundHeight(x, y, z);
            if (r.SnowPatch != null) g += r.SnowPatch.Bank(x, y);
            if (r.Collider == null) return g;
            var rb = RockBumpAt(r, x, y);
            if (rb != null) g += rb.B;
            double f = r.Collider.floorAt(x, y, z, 0.05);
            return f > g ? f : g;
        }

        /// <summary>the rise per metre of a patch's bank at (x, y) along x and y, from samples 0.1 m either side</summary>
        public static void BankSlope(ISnowPatch p, double x, double y, out double gx, out double gy)
        {
            const double e = 0.1;
            gx = (p.Bank(x + e, y) - p.Bank(x - e, y)) / (2 * e);
            gy = (p.Bank(x, y + e) - p.Bank(x, y - e)) / (2 * e);
        }

        /// <summary>the normal <paramref name="n"/> tilted by the slope of a patch's bank at (x, y), if there is one</summary>
        static void TiltByBank(ISnowPatch p, double x, double y, double[] n)
        {
            BankSlope(p, x, y, out double gx, out double gy);
            if (gx == 0 && gy == 0) return;
            double nz = Math.Max(0.2, n[2]), hx = -n[0] / nz + gx, hy = -n[1] / nz + gy, l = Geom2D.Length(hx, hy, 1);
            n[0] = -hx / l; n[1] = -hy / l; n[2] = 1 / l;
        }

        /// <summary>BUG-141: the ground's normal with a rock's dome on Realistic, as GroundAt's height</summary>
        public static double[] GroundNormalAt(Rider r, double x, double y, double z, double[] @out = null)
        {
            var n = r.Pack.groundNormal(x, y, @out, z);
            if (r.SnowPatch != null) TiltByBank(r.SnowPatch, x, y, n);
            var rb = RockBumpAt(r, x, y);
            if (rb != null && rb.B > 0)
            {
                double nz = Math.Max(0.2, n[2]), hx = -n[0] / nz + rb.Gx, hy = -n[1] / nz + rb.Gy, l = Geom2D.Length(hx, hy, 1);
                n[0] = -hx / l; n[1] = -hy / l; n[2] = 1 / l;
            }
            return n;
        }

        /// <summary>BUG-141: stepping onto a rock's dome on Realistic, met square on where its rim is a face: back off its
        /// edge, bounced, thrown over 7 m/s. True when it stopped you.</summary>
        static bool RockFace(Rider r)
        {
            var rb = RockBumpAt(r, r.X, r.Y);
            bool on = rb != null && rb.B > 0;
            bool was = r.RockOn; r.RockOn = on;
            if (!on || was) return false;
            var D = rb.Dome;
            double dx = r.X - D.cx, dy = r.Y - D.cy, len = Geom2D.Length(dx, dy), d = len > 0 ? len : 1e-3, nx = dx / d, ny = dy / d;
            double sp = Geom2D.Length(r.Vx, r.Vy), spd = sp > 0 ? sp : 1, vn = r.Vx * nx + r.Vy * ny, headOn = Math.Max(0, -vn / spd);
            if (2 * D.H / D.r * headOn <= Tuning.RockFace) return false;
            r.LastHit = "wall"; r.HitSpeed = -vn; r.RockOn = false;
            r.X = D.cx + nx * (D.r + 0.01); r.Y = D.cy + ny * (D.r + 0.01); r.Z = r.Pack.groundHeight(r.X, r.Y);
            if (-vn > 7) r.Crash(1.2, 0);
            r.Vx -= 1.4 * vn * nx; r.Vy -= 1.4 * vn * ny; r.Vx *= 0.6; r.Vy *= 0.6;
            return true;
        }

        /// <summary>Riding into trees, rocks and walls: ride up a rampable rock, slide along a glancing hit, bounce off (or crash on) a square one.</summary>
        public static void RideCollide(Rider r)
        {
            if (r.Collider == null) return;
            if (r.JumpMode == JumpMode.Real && RockFace(r)) return;
            var hit = r.Collider.resolve(r.X, r.Y, r.Z, BodyR);
            if (hit == null) return;
            if (hit.inside) { r.X = hit.x; r.Y = hit.y; }
            double vn = r.Vx * hit.nx + r.Vy * hit.ny;
            double sp = Geom2D.Length(r.Vx, r.Vy), spdNow = sp > 0 ? sp : 1;
            double headOn = -vn / spdNow;
            if (!(vn < 0)) return; // moving into the obstacle only
            bool real = r.JumpMode == JumpMode.Real;
            if (real && hit.kind == 1 && !double.IsNaN(hit.ground)) return;
            if (hit.kind == 1 && !real)
            {
                r.LastHit = "ramp";
                double h = Math.Max(0.3, hit.top - r.Z);
                double launch = Math.Min(0.9, 0.25 + 0.9 * headOn) * Math.Min(1, h / 1.5);
                r.Vz = Math.Max(r.Vz, spdNow * launch * RockRampArcadeKick + RockRampArcadeBase);
                r.Vx *= 1 - RockRampArcadeLoss * headOn; r.Vy *= 1 - RockRampArcadeLoss * headOn;
                r.Z = Math.Max(r.Z, hit.top - 0.3);
                double tuck = r.TuckDir; // a flip held into the rock carries on
                r.LeaveSnow(LateOpen);
                r.TuckDir = tuck;
                r.LandingShock = 0.3;
            }
            else Strike(r, hit, vn, headOn);
        }

        /// <summary>
        /// The ground a rider in the air comes down on this step, from `was` high: <see cref="GroundAt"/>, and on Realistic a roof
        /// he fell past within the step, which would otherwise put him inside the building.
        /// </summary>
        public static double AirGround(Rider r, double was)
        {
            double g = GroundAt(r, r.X, r.Y, r.Z);
            return r.Collider == null || r.JumpMode != JumpMode.Real ? g : Math.Max(g, r.Collider.floorAt(r.X, r.Y, was, 0.05));
        }

        /// <summary>
        /// Flying into trees, walls and people, on Realistic: a hit as on the snow, his climb or drop kept. Arcade flies through.
        /// </summary>
        public static void AirCollide(Rider r)
        {
            if (r.Collider == null || r.JumpMode != JumpMode.Real) return;
            var hit = r.Collider.resolve(r.X, r.Y, r.Z, BodyR, Aloft.Flying);
            if (hit == null) return;
            if (hit.inside) { r.X = hit.x; r.Y = hit.y; }
            double vn = r.Vx * hit.nx + r.Vy * hit.ny;
            if (!(vn < 0)) return;
            double line = Math.Atan2(r.Vx, r.Vy);
            if (!Strike(r, hit, vn, -vn / Geom2D.Length(r.Vx, r.Vy))) return;
            // no edge to bring the board round to the new line up here, so the glance does: he lands as straight as he flew
            double turn = RiderMath.Wrap(Math.Atan2(r.Vx, r.Vy) - line);
            r.Heading += turn; r.BoardYaw += turn; r.TravelYaw += turn;
        }

        /// <summary>
        /// Into something solid at `vn` (m/s, under 0) along its normal, `headOn` of the speed: slide along a glancing hit (true),
        /// bounce off a square one, or crash on it when fast.
        /// </summary>
        static bool Strike(Rider r, Hit hit, double vn, double headOn)
        {
            if (headOn < 0.5)
            {
                r.LastHit = "graze"; r.HitSpeed = -vn;
                r.X = hit.x; r.Y = hit.y;
                r.Vx -= vn * hit.nx; r.Vy -= vn * hit.ny;
                r.Vx *= 0.85; r.Vy *= 0.85;
                r.LandingShock = 0.25;
                return true;
            }
            r.LastHit = "wall"; r.HitSpeed = -vn;
            r.X = hit.x; r.Y = hit.y;
            if (-vn > 7) r.Crash(1.2, 0);
            r.Vx -= 1.4 * vn * hit.nx; r.Vy -= 1.4 * vn * hit.ny;
            r.Vx *= 0.6; r.Vy *= 0.6;
            return false;
        }

        static double Into(Hit hit, double vx, double vy) => Math.Min(0, vx * hit.nx + vy * hit.ny);

        /// <summary>On-foot collisions: push out of trunks, rocks, walls and railings and stop going into them.</summary>
        public static void Collide(Rider r, double rad, bool walking = false)
        {
            if (r.Collider == null) return;
            var hit = r.Collider.resolve(r.X, r.Y, r.Z, rad);
            if (hit == null) return;
            if (walking && hit.ledge && !hit.inside)
            {
                double px = hit.x - hit.nx * (rad + 0.15), py = hit.y - hit.ny * (rad + 0.15);
                double top = r.Collider.floorAt(px, py, r.Z, StepUp);
                if (top > r.Z && !double.IsInfinity(top) && !double.IsNaN(top) && (r.WalkVx * hit.nx + r.WalkVy * hit.ny) < 0)
                {
                    r.MantleFrom[0] = hit.x; r.MantleFrom[1] = hit.y; r.MantleFrom[2] = r.Z;
                    r.MantleTo[0] = px; r.MantleTo[1] = py; r.MantleTo[2] = top;
                    r.X = hit.x; r.Y = hit.y; r.StepT = 1e-3;
                    return;
                }
            }
            r.X = hit.x; r.Y = hit.y;
            double d = Into(hit, r.Vx, r.Vy); r.Vx -= d * hit.nx; r.Vy -= d * hit.ny;
            d = Into(hit, r.WalkVx, r.WalkVy); r.WalkVx -= d * hit.nx; r.WalkVy -= d * hit.ny;
            d = Into(hit, r.SlideVx, r.SlideVy); r.SlideVx -= d * hit.nx; r.SlideVy -= d * hit.ny;
        }
    }
}
