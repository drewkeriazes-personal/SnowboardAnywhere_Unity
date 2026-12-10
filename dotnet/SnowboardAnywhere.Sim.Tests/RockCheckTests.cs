using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tuning;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the riding half of the TS rock check (game/tools/rockcheck.mjs, BUG-141): straight and slanting into one
    /// rock on flat snow and down a 30 degree slope through the rider's 60 fps update loop, in each jump mode. The
    /// collider-against-drawn-rock half (BUG-149) builds world/Rocks.ts meshes and fits their colliders, which is
    /// render-side and comes with the rock streaming (U-29).
    /// </summary>
    public class RockCheckTests
    {
        const double FRAME = 1.0 / 60, G = 9.81;

        struct Run { public double under, above, kept, peakAir; public bool crossed, back, crashed, onRock; public string hit; }

        /// <summary>ride straight down (+y) at `v` m/s into a rock standing `H` m above the snow at its centre, `R` m round,
        /// its centre `off` m to the side, on a `deg` slope</summary>
        static Run ride(JumpMode mode, double v, double H, double R, double off = 0, double deg = 0)
        {
            double t = Math.Tan(deg * D), c = Math.Cos(deg * D), at = 12, g0 = -t * at;
            var col = new Collider();
            var rd = new RockDome();
            col.add(off, at, R, g0 - 1, g0 + H, 1, mode == JumpMode.real ? g0 : double.NaN);
            var r = new Rider(new PlaneGround(deg), col) { jumpMode = mode };
            r.reset(0, 0, 0);
            var inp = new Input { tuck = true };
            for (int i = 0; i < 20; i++) r.update(FRAME, inp);
            r.vx = 0; r.vy = v * c; r.vz = -v * Math.Sin(deg * D);
            var a = new Run { hit = "" };
            for (int k = 0; k < 600; k++)
            {
                if (deg == 0 && r.y < at - R - 1) { r.vx = 0; r.vy = v; }
                r.update(FRAME, inp);
                double snow = -t * r.y, b = mode == JumpMode.real ? col.rockDome(r.x, r.y, ROCK_SPAN, rd).h : 0;
                if (b > 0.05) a.under = Math.Max(a.under, snow + b - r.z);
                a.above = Math.Max(a.above, (r.z - snow) * c);
                if (r.y > at + R) a.peakAir = Math.Max(a.peakAir, (r.z - snow) * c);
                a.back |= r.vy < -0.2; a.crashed |= r.crashed > 0; a.onRock |= r.surface.rock > 0.5;
                if (a.hit == "" && r.lastHit != "") a.hit = r.lastHit;
                if (a.kept == 0 && r.y > at + R + 1) a.kept = DetMath.hypot(r.vx, r.vy, r.vz) / v;
            }
            a.crossed = r.y > at + R;
            return a;
        }

        static string m(double x) => $"{f(x)} m";
        static string say(Run a) => $"under the rock {m(a.under)}, top {m(a.above)} off the snow, {(a.crossed ? "crossed" : "did not cross")}{(a.back ? ", slid back" : "")}{(a.crashed ? ", thrown" : "")}{(a.hit != "" ? $", hit {a.hit}" : "")}{(a.kept != 0 ? $", kept {f(a.kept * 100, 0)}%" : "")}";

        [Test]
        public void RealGentleRocks()
        {
            // the rocks Rocks.ts draws, standing H above the snow at the centre, R round: low humps to Vail's big slabs
            foreach (double v in new double[] { 8, 14, 25 })
                foreach (var (H, R) in new[] { (0.2, 1.4), (0.5, 3.0), (0.9, 4.0), (2.0, 6.0) })
                {
                    var a = ride(JumpMode.real, v, H, R);
                    check($"Real {v} m/s square into a {H} m rock ({R} m round): up and over, never through or above it", a.crossed && !a.crashed && !a.back && a.onRock && a.under < 0.03 && a.above <= H + 0.03, say(a));
                }
            // the low slab of Drew's clip on Vail: barely out of the snow, a small footprint
            foreach (double deg in new double[] { 0, 30 })
                foreach (double v in new double[] { 8, 15, 25 })
                {
                    var a = ride(JumpMode.real, v, 0.25, 0.45, deg: deg);
                    check($"Real {v} m/s {(deg != 0 ? "down a 30 deg slope " : "")}square into a low slab (0.25 m, 0.45 m round): a bump, ridden over", a.crossed && !a.crashed && a.under < 0.03 && a.above <= 0.28, say(a));
                }
            var slow = ride(JumpMode.real, 2, 0.5, 3);
            check("Real 0.5 m rock at 2 m/s: too slow, stalls and slides back, never through it", !slow.crossed && slow.back && !slow.crashed && slow.under < 0.03, say(slow));
        }

        [Test]
        public void RealSteepRocks()
        {
            var steep = ride(JumpMode.real, 14, 2, 3.6); // its rim 48 deg
            check("Real steep 2 m rock (48 deg rim) square at 14 m/s: stops you like a trunk, thrown", !steep.crossed && steep.crashed && steep.hit == "wall" && steep.above < 0.05, say(steep));
            var slant = ride(JumpMode.real, 14, 2, 3.6, off: 0.9 * (3.6 + 0.4));
            check("Real steep 2 m rock met on a slanting line at 14 m/s: never through or above it", !slant.crashed && slant.under < 0.03 && slant.above <= 2.03, say(slant));
            foreach (double v in new double[] { 8, 14, 25 })
            {
                var a = ride(JumpMode.real, v, 2, 3.6, deg: 30);
                check($"Real {v} m/s down a 30 deg slope square into a steep 2 m rock (48 deg rim): stops you like a trunk, never through it", !a.crossed && a.under < 0.03 && a.hit == "wall", say(a));
            }
            foreach (double v in new double[] { 8, 14, 25 })
                foreach (var (H, R) in new[] { (0.5, 3.0), (0.9, 4.0) })
                {
                    var a = ride(JumpMode.real, v, H, R, deg: 30);
                    check($"Real {v} m/s down a 30 deg slope into a {H} m rock ({R} m round): never through or above it", !a.crashed && a.under < 0.03 && a.above <= H + 0.05 && a.peakAir <= H + 0.05, $"{say(a)}, past it {m(a.peakAir)} off the snow");
                }
        }

        [Test]
        public void ArcadeKicker()
        {
            // the old kicker, vz = v * min(0.9, 0.25 + 0.9) * 0.5 + 1.5 off a 1.5 m+ rock hit square
            foreach (double v in new double[] { 10, 20, 30 })
            {
                var a = ride(JumpMode.arcade, v, 1.6, 1);
                double vz = v * 0.9 * ROCK_RAMP_ARCADE_KICK + ROCK_RAMP_ARCADE_BASE, want = 1.6 - 0.3 + vz * vz / (2 * G);
                check($"Arcade {v} m/s into a 1.6 m rock still launches you", a.hit == "ramp" && !a.crashed && Math.Abs(a.above - want) < 0.35, $"peak {m(a.above)}, expected about {m(want)}");
            }
        }
    }
}
