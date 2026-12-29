using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS lip check (game/tools/lipcheck.mjs, FEAT-277): lips, side hits, kickers and rollers on exact
    /// profiles against projectile physics, and open snow (DEM noise, rollovers, cat tracks, rises, run-outs) launching
    /// no more than main did before FEAT-277 (none of them left the snow). Same surfaces, seeds and pass criteria.
    /// </summary>
    public class LipCheckTests
    {
        const double G = 9.81;

        struct Piece { public double len, a, b; }
        static Piece line(double len, double deg) => new Piece { len = len, a = deg, b = deg };
        /// <summary>a curve of radius about `R` m from grade `a` to `b` (deg)</summary>
        static Piece bend(double R, double a, double b) => new Piece { len = R * Math.Abs(Math.Sin(b * D) - Math.Sin(a * D)), a = a, b = b };

        /// <summary>a profile along the travel: pieces whose grade goes linearly from a to b; exact z(s) and slope(s)</summary>
        sealed class Profile
        {
            readonly Piece[] p;
            readonly double[] st, zs;
            readonly double s0, z0;

            public Profile(Piece[] pieces, double s0 = 0, double z0 = 0)
            {
                p = pieces; this.s0 = s0; this.z0 = z0;
                st = new double[p.Length + 1]; zs = new double[p.Length + 1];
                double s = s0, z = z0;
                for (int i = 0; i < p.Length; i++) { st[i] = s; zs[i] = z; z = rise(p[i], p[i].len) + z; s += p[i].len; }
                st[p.Length] = s; zs[p.Length] = z;
            }

            static double rise(Piece q, double u)
            {
                double a = q.a * D, b = q.b * D;
                if (a == b) return Math.Tan(a) * u;
                double k = (b - a) / q.len;
                return (Math.Log(Math.Cos(a)) - Math.Log(Math.Cos(a + k * u))) / k;
            }

            int find(double s) { int i = 0; while (i < p.Length - 1 && s >= st[i + 1]) i++; return i; }
            public double at(int i) => st[i];

            public double z(double s)
            {
                if (s <= s0) return z0 + Math.Tan(p[0].a * D) * (s - s0);
                int n = p.Length;
                if (s >= st[n]) return zs[n] + Math.Tan(p[n - 1].b * D) * (s - st[n]);
                int i = find(s);
                return zs[i] + rise(p[i], s - st[i]);
            }

            public double slope(double s)
            {
                if (s <= s0) return Math.Tan(p[0].a * D);
                int n = p.Length;
                if (s >= st[n]) return Math.Tan(p[n - 1].b * D);
                int i = find(s);
                return Math.Tan((p[i].a + (p[i].b - p[i].a) * (s - st[i]) / p[i].len) * D);
            }
        }

        /// <summary>a profile laid along +y (north): the same for every x</summary>
        static IGround alongY(Profile P) => FnGround.FromGrad((x, y) => P.z(y), (x, y) => (0, P.slope(y)));

        /// <summary>a plane falling to +y at `deg` plus a seeded Gaussian height of `sd` m at every 1 m node, bilinear, normals over +-1 m</summary>
        static IGround demPlane(double deg, double sd, int seed)
        {
            double t = Math.Tan(deg * D);
            double hash(double i, double j, double k)
            {
                int h = DetMath.toInt32(i * 374761393 + j * 668265263 + (seed * 3 + k) * 2147483647);
                h = DetMath.imul(h ^ (int)((uint)h >> 13), 1274126177);
                h ^= (int)((uint)h >> 16);
                return ((uint)h + 0.5) / 4294967296;
            }
            double node(double i, double j) => sd * Math.Sqrt(-2 * Math.Log(hash(i, j, 0))) * Math.Cos(2 * Math.PI * hash(i, j, 1));
            double hh(double x, double y)
            {
                double i = Math.Floor(x), j = Math.Floor(y), ax = x - i, ay = y - j;
                double n = (node(i, j) * (1 - ax) + node(i + 1, j) * ax) * (1 - ay) + (node(i, j + 1) * (1 - ax) + node(i + 1, j + 1) * ax) * ay;
                return -t * y + n;
            }
            return FnGround.FromGrad(hh, (x, y) => ((hh(x + 1, y) - hh(x - 1, y)) / 2, (hh(x, y + 1) - hh(x, y - 1)) / 2));
        }

        /// <summary>the bend along the travel at (x, y), for the takeoff report only (FEAT-277's lipShare)</summary>
        static double bendAt(IGround p, double x, double y, double vx, double vy)
        {
            double l = DetMath.orElse(DetMath.hypot(vx, vy), 1), ux = vx / l, uy = vy / l, h0 = p.groundHeight(x, y);
            double back = 0, ahead = 0, kk = 0;
            foreach (double d in new double[] { 1, 2, 3 })
            {
                back += (h0 - p.groundHeight(x - ux * d, y - uy * d)) * d;
                ahead += (p.groundHeight(x + ux * d, y + uy * d) - h0) * d;
                kk += d * d;
            }
            return (back - ahead) / kk;
        }

        sealed class Air { public double x, y, t, peak, vz, v, bend; public string where = ""; }

        sealed class RunResult
        {
            public List<Air> airs = new List<Air>();
            public int takeoffs, @long;
            public double longest, lipVh = double.NaN, lipV = double.NaN, vMin = double.PositiveInfinity, vMax;
            public bool crashed;
        }

        /// <summary>ride `p` from (x, y) along `heading` at horizontal speed `v` on groomed snow for `secs`, `drive` setting the input</summary>
        static RunResult ride(IGround p, double v, double secs, double x = 0, double y = 0, double heading = 0, Action<double, Rider, Input> drive = null, double? lip = null)
        {
            var r = new Rider(p, null) { PressMode = PressMode.Off }; // the press balance is presscheck's; here only the lean counts
            r.Surface.Groomed = 1;
            r.Reset(x, y, heading);
            r.Z = p.groundHeight(x, y);
            r.Vx = Math.Sin(heading) * v; r.Vy = Math.Cos(heading) * v;
            var n = p.groundNormal(x, y);
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            var inp = input();
            var res = new RunResult();
            Air air = null;
            bool wasOn = true;
            for (double t = 0; t < secs; t += DT)
            {
                drive?.Invoke(t, r, inp);
                r.Update(DT, inp);
                if (r.Crashed > 0) res.crashed = true;
                if (r.OnGround && lip.HasValue && r.Y < lip.Value) { res.lipVh = DetMath.hypot(r.Vx, r.Vy); res.lipV = DetMath.hypot(r.Vx, r.Vy, r.Vz); }
                if (wasOn && !r.OnGround) { air = new Air { x = r.X, y = r.Y, vz = r.Vz, v = r.Speed, bend = bendAt(p, r.X, r.Y, r.Vx, r.Vy) }; res.airs.Add(air); }
                if (!r.OnGround && air != null) { air.t += DT; air.peak = Math.Max(air.peak, r.Z - p.groundHeight(r.X, r.Y)); }
                wasOn = r.OnGround;
                res.vMin = Math.Min(res.vMin, r.Speed); res.vMax = Math.Max(res.vMax, r.Speed);
            }
            res.takeoffs = res.airs.Count;
            res.@long = res.airs.Count(a => a.t > 0.15);
            res.longest = res.airs.Aggregate(0.0, (m, a) => Math.Max(m, a.t));
            return res;
        }

        /// <summary>the first air that starts within 1 m of the lip, or a zero one</summary>
        static Air offLip(RunResult run, double lip) => run.airs.FirstOrDefault(a => a.y > lip - 0.2 && a.y < lip + 1) ?? new Air { y = double.NaN };

        /// <summary>projectile physics off (s0, z0) at `vh` horizontal and `vz0` vertical over P: the time to land and the peak</summary>
        static (double t, double peak) flight(Profile P, double s0, double z0, double vh, double vz0)
        {
            double peak = 0;
            for (double t = 1e-4; t < 20; t += 1e-4)
            {
                double s = s0 + vh * t, above = z0 + vz0 * t - G * t * t / 2 - P.z(s);
                if (above <= 0) return (t, peak);
                peak = Math.Max(peak, above);
            }
            return (double.PositiveInfinity, peak);
        }

        static string takeoffList(List<Air> airs, int n = 6) => string.Join("; ", airs.Take(n).Select(a => $"{a.where}at ({f(a.x, 1)}, {f(a.y, 1)}) vz {f(a.vz)} m/s at {f(a.v, 1)} m/s, bend {f(a.bend)}, {f(a.t)} s"));
        static string describe(RunResult run, Air a) => $"{f(a.t)} s air, peak {f(a.peak)} m, takeoff vz {f(a.vz)} m/s, lip {f(run.lipV)} m/s ({f(run.lipVh)} horizontal), {run.takeoffs} takeoff(s){(run.crashed ? ", CRASHED" : "")}";

        /// <summary>open snow must not launch you more than main (before FEAT-277), where none of these left the snow</summary>
        static void noMore(string label, RunResult run, int baseTakeoffs = 0, int baseLong = 0, double baseLongest = 0)
        {
            bool ok = run.takeoffs <= baseTakeoffs + (baseTakeoffs >= 3 ? 1 : 0) && run.@long <= baseLong && run.longest <= baseLongest + 2 * DT + 1e-9;
            if (!ok && run.airs.Count > 0) TestContext.WriteLine($"       takeoffs: {takeoffList(run.airs)}");
            check($"{label}: no more air than main", ok && !run.crashed,
                $"{run.takeoffs} takeoffs (main {baseTakeoffs}), {run.@long} over 0.15 s (main {baseLong}), longest {f(run.longest)} s (main {f(baseLongest)}){(run.crashed ? ", CRASHED" : "")}");
        }

        /// <summary>add run `b` into the total `a`, its airs tagged `where`</summary>
        static RunResult addRun(RunResult a, RunResult b, string where)
        {
            a.takeoffs += b.takeoffs; a.@long += b.@long; a.longest = Math.Max(a.longest, b.longest); a.crashed |= b.crashed;
            a.vMin = Math.Min(a.vMin, b.vMin); a.vMax = Math.Max(a.vMax, b.vMax);
            foreach (var air in b.airs) a.airs.Add(new Air { x = air.x, y = air.y, t = air.t, peak = air.peak, vz = air.vz, v = air.v, bend = air.bend, where = where + air.where });
            return a;
        }

        [Test]
        public void SideHit()
        {
            // on the flat: 10 m run-in, a 4 m radius transition up to 15 deg, 2.5 m of face, a sharp lip, flat past it
            var P = new Profile(new[] { line(10, 0), bend(4, 0, 15), line(2.5, 15), line(40, 0) });
            double LIP = P.at(3), v0 = 11;
            var p = alongY(P);
            RunResult go(Action<double, Rider, Input> drive) => ride(p, v0, 4, drive: drive, lip: LIP);
            RunResult plain = go(null), jumped = go((t, r, i) => i.JumpHeld = true), pressed = go((t, r, i) => i.Lean = 0.8);
            Air a1 = offLip(plain, LIP), a2 = offLip(jumped, LIP), a3 = offLip(pressed, LIP);
            var want = flight(P, LIP, P.z(LIP), plain.lipVh, plain.lipVh * Math.Tan(15 * D));
            TestContext.WriteLine($"side hit, 15 deg face 2.5 m long, 4 m transition, flat beyond (physics at {f(plain.lipVh)} m/s: {f(want.t)} s, peak {f(want.peak)} m):");
            TestContext.WriteLine($"  no input:   {describe(plain, a1)}");
            TestContext.WriteLine($"  jump held:  {describe(jumped, a2)}");
            TestContext.WriteLine($"  press 0.8:  {describe(pressed, a3)}");
            check("side hit at 10 m/s with no input: 0.3 to 0.6 s of air, within 15% of projectile physics", a1.t >= 0.3 && a1.t <= 0.6 && Math.Abs(a1.t - want.t) <= 0.15 * want.t && !plain.crashed, $"{f(a1.t)} s against {f(want.t)} s");
            check("jump held through the lip: at least 0.08 s more air", a2.t >= a1.t + 0.08 && !jumped.crashed, $"{f(a2.t)} s against {f(a1.t)} s (+{f(a2.t - a1.t)})");
            check("press through the lip: more air than none, no more than the jump held", a3.t >= a1.t + 2 * DT && a3.t <= a2.t + DT && !pressed.crashed, $"{f(a3.t)} s against {f(a1.t)} and {f(a2.t)} s");
        }

        [Test]
        public void Kicker()
        {
            // a 15 deg run-in, a 12 m radius transition to a 25 deg lip (2 m of face), a 12 m table, a 32 deg landing, a run-out
            var P = new Profile(new[] { line(12, -15), bend(12, -15, 25), line(2, 25), line(12, 0), line(70, -32), bend(30, -32, 0), line(60, 0) });
            double LIP = P.at(3), v0 = 20.6;
            var p = alongY(P);
            RunResult plain = ride(p, v0, 8, lip: LIP, drive: (t, r, i) => i.Squat = !r.OnGround), jumped = ride(p, v0, 8, lip: LIP, drive: (t, r, i) => i.JumpHeld = true);
            Air a1 = offLip(plain, LIP), a2 = offLip(jumped, LIP);
            var want = flight(P, LIP, P.z(LIP), plain.lipVh, plain.lipVh * Math.Tan(25 * D));
            TestContext.WriteLine($"kicker, 25 deg lip, 12 m table, 32 deg landing (physics at {f(plain.lipVh)} m/s: {f(want.t)} s, peak {f(want.peak)} m):");
            TestContext.WriteLine($"  no input:   {describe(plain, a1)}");
            TestContext.WriteLine($"  jump held:  {describe(jumped, a2)}");
            check("kicker at 20 m/s: air within 15% of projectile physics", Math.Abs(a1.t - want.t) <= 0.15 * want.t && !plain.crashed, $"{f(a1.t)} s against {f(want.t)} s");
            check("kicker: a held jump adds under 20% of the air (speed and angle send you, not the pop)", a2.t >= a1.t - DT && a2.t - a1.t < 0.2 * a1.t,
                $"{f(a2.t)} s against {f(a1.t)} s (+{f(100 * (a2.t - a1.t) / Math.Max(a1.t, 1e-9), 0)}%)");
        }

        [Test]
        public void GroomerWithDemNoise()
        {
            foreach (double sd in new[] { 0.05, 0.1 })
            {
                RunResult s = new RunResult(), c = new RunResult();
                foreach (int seed in new[] { 1, 2, 3 })
                {
                    var p = demPlane(20, sd, seed);
                    addRun(s, ride(p, 15, 15, x: 0.37 + seed * 11, drive: (t, r, i) => i.Tuck = r.Speed < 25), $"seed {seed} ");
                    addRun(c, ride(p, 15, 15, x: 0.37 + seed * 11, drive: (t, r, i) => { i.Steer = Math.Floor(t / 1.25) % 2 != 0 ? -0.7 : 0.7; i.Tuck = r.Speed < 20; }), $"seed {seed} ");
                }
                string cm = f(sd * 100, 0);
                TestContext.WriteLine($"20 deg groomer, {cm} cm noise on a 1 m grid, 3 seeds x 15 s: straight {s.takeoffs} takeoffs, longest {f(s.longest)} s ({f(s.vMin)} to {f(s.vMax)} m/s); linked carves {c.takeoffs} takeoffs, longest {f(c.longest)} s ({f(c.vMin)} to {f(c.vMax)} m/s)");
                noMore($"groomer with {cm} cm DEM noise, straight tuck", s);
                noMore($"groomer with {cm} cm DEM noise, linked carves", c);
            }
        }

        [Test]
        public void RolloverAndCatTrack()
        {
            // a convex rollover: 10 deg rolling to 25 deg over 18 m; at 20 m/s physics keeps you on the snow
            var R = new Profile(new[] { line(20, -10), new Piece { len = 18, a = -10, b = -25 }, line(60, -25) });
            var run = ride(alongY(R), 20, 4);
            TestContext.WriteLine($"rollover 10 to 25 deg over 18 m at 20 m/s: {run.takeoffs} takeoffs, longest {f(run.longest)} s, {f(run.vMin)} to {f(run.vMax)} m/s");
            noMore("rollover at 20 m/s", run);
            check("rollover at 20 m/s: physics keeps you on the snow (no air over 0.15 s)", run.@long == 0, $"longest {f(run.longest)} s");

            // a 3.5 m flat cat track cut across a 25 deg slope falling to +y
            var P = new Profile(new[] { line(30, -25), line(3.5, 0), line(60, -25) });
            var p = alongY(P);
            double A = P.at(1), B = P.at(2), EAST = Math.PI / 2;
            var along = ride(p, 10, 4, y: (A + B) / 2, heading: EAST);
            var drift = ride(p, 10, 4, y: A + 0.3, heading: EAST - 5 * D); // across the edge at under 1 m/s, so no lip
            TestContext.WriteLine($"cat track along at 10 m/s: {along.takeoffs} takeoffs, longest {f(along.longest)} s; drifting off its edge at 5 deg: {drift.takeoffs} takeoffs, longest {f(drift.longest)} s{(drift.crashed ? ", crashed" : "")}");
            noMore("cat track, along it at 10 m/s", along);
            noMore("cat track, drifting off the downhill edge at 5 deg", drift);
            // crossing it down the fall line: the shelf is a lip (flat onto 25 deg)
            var cross = ride(p, 15 * Math.Cos(25 * D), 4, y: A - 8, lip: B);
            var a = offLip(cross, B);
            var want = flight(P, B, P.z(B), cross.lipVh, 0);
            TestContext.WriteLine($"cat track crossed down the fall line (physics at {f(cross.lipVh)} m/s: {f(want.t)} s, peak {f(want.peak)} m): {describe(cross, a)}");
            check("cat track crossed at 15 m/s: off the shelf within 15% of projectile physics", Math.Abs(a.t - want.t) <= 0.15 * want.t && !cross.crashed, $"{f(a.t)} s against {f(want.t)} s");
        }

        [Test]
        public void RisesAndRunOut()
        {
            // the flat and 2 to 6 deg rises ridden into at 18 m/s, 4 seeds each; 15 and 20 cm are stress levels, printed only
            foreach (double sd in new[] { 0.08, 0.1, 0.15, 0.2 })
            {
                var all = new RunResult();
                var per = new List<string>();
                foreach (int deg in new[] { 0, 2, 4, 6 })
                {
                    var g = new RunResult();
                    foreach (int seed in new[] { 1, 2, 3, 4 }) addRun(g, ride(demPlane(-deg, sd, seed + 10 * deg), 18, 4, x: 0.37 + seed * 7), $"{deg} deg seed {seed} ");
                    addRun(all, g, "");
                    per.Add($"{deg} deg {g.takeoffs}/{g.@long}/{f(g.longest)} s");
                }
                string cm = f(sd * 100, 0);
                TestContext.WriteLine($"flat and rises, {cm} cm noise, 4 seeds x 4 s from 18 m/s (takeoffs / over 0.15 s / longest): {string.Join(", ", per)}; {f(all.vMin, 1)} to {f(all.vMax, 1)} m/s; {all.takeoffs} takeoffs and {all.@long} airs over 0.15 s more than main");
                if (sd <= 0.1) noMore($"flat and 2 to 6 deg rises with {cm} cm DEM noise, straight", all);
                else if (all.airs.Count > 0) TestContext.WriteLine($"       takeoffs: {takeoffList(all.airs)}");
            }
            // a 2 deg falling run-out with 10 cm noise, straight from 16 m/s, 4 seeds
            var ro = new RunResult();
            foreach (int seed in new[] { 1, 2, 3, 4 }) addRun(ro, ride(demPlane(2, 0.1, seed + 50), 16, 5, x: 0.37 + seed * 7), $"seed {seed} ");
            TestContext.WriteLine($"2 deg run-out, 10 cm noise, 4 seeds x 5 s from 16 m/s: {ro.takeoffs} takeoffs, longest {f(ro.longest)} s, {f(ro.vMin, 1)} to {f(ro.vMax, 1)} m/s");
            noMore("2 deg run-out with 10 cm DEM noise", ro);
        }

        [Test]
        public void Rollers()
        {
            // a roller on a 20 deg descent: a 3 m face at -5 or +5 deg, then a sharp break back to -20 deg
            foreach (double face in new double[] { -5, 5 })
            {
                var P = new Profile(new[] { line(15, -20), bend(8, -20, face), line(3, face), line(80, -20) });
                double LIP = P.at(3);
                var run = ride(alongY(P), 16, 5, lip: LIP);
                var a = offLip(run, LIP);
                var want = flight(P, LIP, P.z(LIP), run.lipVh, run.lipVh * Math.Tan(face * D));
                string sf = (face > 0 ? "+" : "") + face;
                TestContext.WriteLine($"roller on 20 deg, 3 m face at {sf} deg (physics at {f(run.lipVh)} m/s: {f(want.t)} s, peak {f(want.peak)} m): {describe(run, a)}");
                check($"roller with a {sf} deg face on a 20 deg run: air within 15% of projectile physics", Math.Abs(a.t - want.t) <= 0.15 * want.t && !run.crashed, $"{f(a.t)} s against {f(want.t)} s");
            }
        }
    }
}
