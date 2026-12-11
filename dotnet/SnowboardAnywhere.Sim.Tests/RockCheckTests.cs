using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tuning;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS rock check (game/tools/rockcheck.mjs). Colliders (BUG-149): every variant of each type placed by
    /// RockShape.Place on flat snow and on slopes; the collider must cover what is drawn above the snow, top out at its
    /// highest point, and a rock that barely shows has none. Riding (BUG-141): straight and slanting into one rock on flat
    /// snow and down a 30 degree slope through the rider's 60 fps update loop, in each jump mode.
    /// </summary>
    public class RockCheckTests
    {
        const double FRAME = 1.0 / 60, G = 9.81;

        static readonly string[] Types = { "outcrop", "boulder", "talus" };

        /// <summary>
        /// sizes 1.5, 2.5 (Vail's median) and 6, spun 8 ways: points standing 0.2 m or more above the snow sit inside the
        /// collider (within the rider's body radius of it), and its top is the highest point drawn
        /// </summary>
        [Test]
        public void CollidersCoverTheDrawnRocks()
        {
            var M = new double[16];
            foreach (double deg in new double[] { 0, 15, 30, 40 })
            {
                double a = deg * D, t = Math.Tan(a); // the snow falls toward +y: z = -t * y
                var nn = new[] { 0, Math.Sin(a), Math.Cos(a) };
                for (int ty = 0; ty < 3; ty++)
                {
                    int rocks = 0, withCol = 0, pts = 0, outside = 0, shown = 0, missing = 0;
                    double topErr = 0;
                    for (int v = 0; v < RockShape.Variants; v++)
                        foreach (double size in new[] { 1.5, 2.5, 6 })
                            for (int k = 0; k < 8; k++)
                            {
                                rocks++;
                                var P = RockShape.Variant(v).Points;
                                RockShape.Place(M, 0, 0, 0, size, k * Math.PI / 4, ty, nn);
                                bool has = RockShape.Fit(P, M, 0, 0, 0, nn, out var c);
                                double most = 0, hi = double.NegativeInfinity;
                                for (int i = 0; i < P.Length; i += 3)
                                {
                                    double px = M[0] * P[i] + M[4] * P[i + 1] + M[8] * P[i + 2] + M[12], pz = M[1] * P[i] + M[5] * P[i + 1] + M[9] * P[i + 2] + M[13];
                                    double py = -(M[2] * P[i] + M[6] * P[i + 1] + M[10] * P[i + 2] + M[14]), above = pz + t * py;
                                    most = Math.Max(most, above);
                                    if (above >= 0.05) hi = Math.Max(hi, pz);
                                    if (above < 0.2) continue;
                                    pts++;
                                    if (!has || DetMath.hypot(px - c.X, py - c.Y) > c.Radius + 0.4) outside++;
                                }
                                if (most >= RockShape.MinTop) shown++;
                                if (most >= RockShape.MinTop && !has) missing++;
                                if (has) { withCol++; topErr = Math.Max(topErr, Math.Abs(c.Top - hi)); }
                            }
                    check($"{Types[ty]} on {deg} deg snow: the collider covers the drawn rock", missing == 0 && outside <= 0.02 * pts && topErr < 1e-3,
                        $"{shown} of {rocks} show, {withCol} colliders, {outside} of {pts} points 0.2 m up outside one, top off by {m(topErr)}");
                }
            }
        }

        struct Run { public double under, above, kept, peakAir; public bool crossed, back, crashed, onRock; public string hit; }

        /// <summary>ride straight down (+y) at `v` m/s into a rock standing `H` m above the snow at its centre, `R` m round,
        /// its centre `off` m to the side, on a `deg` slope</summary>
        static Run ride(JumpMode mode, double v, double H, double R, double off = 0, double deg = 0)
        {
            double t = Math.Tan(deg * D), c = Math.Cos(deg * D), at = 12, g0 = -t * at;
            var col = new Collider();
            var rd = new RockDome();
            col.add(off, at, R, g0 - 1, g0 + H, 1, mode == JumpMode.Real ? g0 : double.NaN);
            var r = new Rider(new PlaneGround(deg), col) { JumpMode = mode };
            r.Reset(0, 0, 0);
            var inp = new Input { Tuck = true };
            for (int i = 0; i < 20; i++) r.Update(FRAME, inp);
            r.Vx = 0; r.Vy = v * c; r.Vz = -v * Math.Sin(deg * D);
            var a = new Run { hit = "" };
            for (int k = 0; k < 600; k++)
            {
                if (deg == 0 && r.Y < at - R - 1) { r.Vx = 0; r.Vy = v; }
                r.Update(FRAME, inp);
                double snow = -t * r.Y, b = mode == JumpMode.Real ? col.rockDome(r.X, r.Y, RockSpan, rd).h : 0;
                if (b > 0.05) a.under = Math.Max(a.under, snow + b - r.Z);
                a.above = Math.Max(a.above, (r.Z - snow) * c);
                if (r.Y > at + R) a.peakAir = Math.Max(a.peakAir, (r.Z - snow) * c);
                a.back |= r.Vy < -0.2; a.crashed |= r.Crashed > 0; a.onRock |= r.Surface.Rock > 0.5;
                if (a.hit == "" && r.LastHit != "") a.hit = r.LastHit;
                if (a.kept == 0 && r.Y > at + R + 1) a.kept = DetMath.hypot(r.Vx, r.Vy, r.Vz) / v;
            }
            a.crossed = r.Y > at + R;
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
                    var a = ride(JumpMode.Real, v, H, R);
                    check($"Real {v} m/s square into a {H} m rock ({R} m round): up and over, never through or above it", a.crossed && !a.crashed && !a.back && a.onRock && a.under < 0.03 && a.above <= H + 0.03, say(a));
                }
            // the low slab of Drew's clip on Vail: barely out of the snow, a small footprint
            foreach (double deg in new double[] { 0, 30 })
                foreach (double v in new double[] { 8, 15, 25 })
                {
                    var a = ride(JumpMode.Real, v, 0.25, 0.45, deg: deg);
                    check($"Real {v} m/s {(deg != 0 ? "down a 30 deg slope " : "")}square into a low slab (0.25 m, 0.45 m round): a bump, ridden over", a.crossed && !a.crashed && a.under < 0.03 && a.above <= 0.28, say(a));
                }
            var slow = ride(JumpMode.Real, 2, 0.5, 3);
            check("Real 0.5 m rock at 2 m/s: too slow, stalls and slides back, never through it", !slow.crossed && slow.back && !slow.crashed && slow.under < 0.03, say(slow));
        }

        [Test]
        public void RealSteepRocks()
        {
            var steep = ride(JumpMode.Real, 14, 2, 3.6); // its rim 48 deg
            check("Real steep 2 m rock (48 deg rim) square at 14 m/s: stops you like a trunk, thrown", !steep.crossed && steep.crashed && steep.hit == "wall" && steep.above < 0.05, say(steep));
            var slant = ride(JumpMode.Real, 14, 2, 3.6, off: 0.9 * (3.6 + 0.4));
            check("Real steep 2 m rock met on a slanting line at 14 m/s: never through or above it", !slant.crashed && slant.under < 0.03 && slant.above <= 2.03, say(slant));
            foreach (double v in new double[] { 8, 14, 25 })
            {
                var a = ride(JumpMode.Real, v, 2, 3.6, deg: 30);
                check($"Real {v} m/s down a 30 deg slope square into a steep 2 m rock (48 deg rim): stops you like a trunk, never through it", !a.crossed && a.under < 0.03 && a.hit == "wall", say(a));
            }
            foreach (double v in new double[] { 8, 14, 25 })
                foreach (var (H, R) in new[] { (0.5, 3.0), (0.9, 4.0) })
                {
                    var a = ride(JumpMode.Real, v, H, R, deg: 30);
                    check($"Real {v} m/s down a 30 deg slope into a {H} m rock ({R} m round): never through or above it", !a.crashed && a.under < 0.03 && a.above <= H + 0.05 && a.peakAir <= H + 0.05, $"{say(a)}, past it {m(a.peakAir)} off the snow");
                }
        }

        [Test]
        public void ArcadeKicker()
        {
            // the old kicker, vz = v * min(0.9, 0.25 + 0.9) * 0.5 + 1.5 off a 1.5 m+ rock hit square
            foreach (double v in new double[] { 10, 20, 30 })
            {
                var a = ride(JumpMode.Arcade, v, 1.6, 1);
                double vz = v * 0.9 * RockRampArcadeKick + RockRampArcadeBase, want = 1.6 - 0.3 + vz * vz / (2 * G);
                check($"Arcade {v} m/s into a 1.6 m rock still launches you", a.hit == "ramp" && !a.crashed && Math.Abs(a.above - want) < 0.35, $"peak {m(a.above)}, expected about {m(want)}");
            }
        }
    }
}
