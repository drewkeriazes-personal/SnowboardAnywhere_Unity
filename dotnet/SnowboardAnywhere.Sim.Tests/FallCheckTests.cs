using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS fall line check (game/tools/fallcheck.mjs, FEAT-134, FEAT-288): a flat board across a slope
    /// side-slips and swings toward the fall line unless the uphill edge is held; standing needs the uphill edge; the
    /// downhill edge catches; Assisted and Off soften it; the crash slide runs on down the hill, stops at a trunk or a
    /// person and falls off a cliff. Same rides and pass criteria.
    /// </summary>
    public class FallCheckTests
    {
        const double EAST = Math.PI / 2;

        /// <summary>start at `v` m/s along `dir` on a groomed `deg` slope with the fall line setting `fallLine`</summary>
        static Rider start(double deg, double v, double dir, double fallLine, double moguls = 0)
        {
            var r = new Rider(RideGround.Incline(deg, moguls), null) { FallLine = fallLine };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, dir);
            r.Vx = Math.Sin(dir) * v; r.Vy = Math.Cos(dir) * v;
            r.Vz = -Math.Tan(deg * D) * r.Vy;
            return r;
        }

        static double toFall(Rider r) => Math.Abs(wrap(r.Heading)) / D;

        struct Trav { public Rider r; public double toFall, maxToFall, vy, skid, tDown, speed; public bool crashed; }

        /// <summary>traverse east (the fall line to the left) at `v` m/s with `steer` held for `T` s</summary>
        static Trav traverse(double deg, double v, double fallLine, double steer = 0, double T = 3)
        {
            var r = start(deg, v, EAST, fallLine);
            var inp = input(); inp.Steer = steer;
            double t = 0, skid = 0, tDown = double.NaN, maxToFall = 0;
            bool crashed = false;
            while (t < T)
            {
                r.Update(DT, inp); t += DT;
                skid = Math.Max(skid, r.Skid);
                maxToFall = Math.Max(maxToFall, toFall(r));
                if (double.IsNaN(tDown) && Math.Abs(wrap(r.Heading)) < 30 * D) tDown = t;
                if (r.Crashed > 0) crashed = true;
            }
            return new Trav { r = r, toFall = toFall(r), maxToFall = maxToFall, vy = r.Vy, skid = skid, tDown = tDown, crashed = crashed, speed = r.Speed };
        }

        static string tf(bool b) => b ? "true" : "false";

        [Test]
        public void TraverseAndUphillEdge()
        {
            Trav real30 = traverse(30, 8, 1), real8 = traverse(8, 8, 1), off30 = traverse(30, 8, 0), assist30 = traverse(30, 8, 0.5);
            foreach (var (k, s) in new[] { ("realistic 30 deg", real30), ("realistic 8 deg", real8), ("assisted 30 deg", assist30), ("off 30 deg", off30) })
                TestContext.WriteLine($"  {k,-17}: {f(s.toFall, 0)} deg from the fall line, vy {f(s.vy, 1)} m/s, skid {f(s.skid)}, within 30 deg at {(double.IsNaN(s.tDown) ? "never" : f(s.tDown) + " s")}");
            check("realistic: a flat board on 30 deg drifts down and comes round toward the fall line, not at once", real30.toFall < 30 && real30.vy > 3 && real30.tDown > 1.2 && real30.tDown < 2.5 && !real30.crashed, $"{f(real30.toFall, 0)} deg, vy {f(real30.vy, 1)}, skid {f(real30.skid)}, down at {f(real30.tDown)} s, crashed {tf(real30.crashed)}");
            check("realistic: on a gentle 8 deg the pull is mild", real8.toFall > 2 * real30.toFall && (double.IsNaN(real8.tDown) || real8.tDown > 2 * real30.tDown), $"{f(real8.toFall, 0)} deg from the fall line after 3 s");
            check("assisted: between realistic and off", assist30.toFall > real30.toFall && assist30.toFall < off30.toFall && assist30.vy > off30.vy, $"{f(assist30.toFall, 0)} deg, vy {f(assist30.vy, 1)}");
            check("off: a flat board traverses on rails as before", off30.toFall > 85 && Math.Abs(off30.vy) < 1 && off30.skid < 0.05, $"{f(off30.toFall, 0)} deg, vy {f(off30.vy, 1)}, skid {f(off30.skid)}");

            Trav hold = traverse(30, 8, 1, 0.3), more = traverse(30, 8, 1, 0.7);
            TestContext.WriteLine($"uphill edge on 30 deg: steer 0.3 -> {f(hold.toFall, 0)} deg from the fall line, vy {f(hold.vy, 1)}, skid {f(hold.skid)}, edge {f(Math.Abs(hold.r.Edge) / D, 0)} deg; steer 0.7 -> up to {f(more.maxToFall, 0)} deg from the fall line (carving uphill), {f(more.speed, 1)} m/s after 3 s");
            check("a little uphill edge holds the traverse (or climbs a little)", hold.toFall > 75 && hold.vy < 1.5 && hold.skid < 0.3, $"{f(hold.toFall, 0)} deg from the fall line, vy {f(hold.vy, 1)}, skid {f(hold.skid)}");
            check("more uphill edge carves up the hill", more.maxToFall > 120 && more.speed < hold.speed, $"up to {f(more.maxToFall, 0)} deg, {f(more.speed, 1)} m/s");
        }

        [Test]
        public void ClimbFallsBackIntoSwitch()
        {
            (double minNose, double tSwitch, bool sw, double toFall, double speed) climb(double dirDeg, double v, double deg = 20, double T = 5)
            {
                var r = start(deg, v, dirDeg * D, 1);
                var inp = input();
                double minNose = 180, tSwitch = double.NaN, t = 0;
                while (t < T)
                {
                    r.Update(DT, inp); t += DT;
                    if (!r.Switch) minNose = Math.Min(minNose, toFall(r));
                    else if (double.IsNaN(tSwitch)) tSwitch = t;
                }
                return (minNose, tSwitch, r.Switch, toFall(r), r.Speed);
            }
            var up = climb(165, 6); var steep = climb(150, 6); var across = climb(110, 8);
            foreach (var (k, s) in new[] { ("165 deg at 6 m/s", up), ("150 deg at 6 m/s", steep), ("110 deg at 8 m/s", across) })
                TestContext.WriteLine($"  climb {k} on 20 deg: nose came within {f(s.minNose, 0)} deg of downhill before switch, {(s.sw ? $"switch at {f(s.tSwitch)} s" : "no switch")}, ends {f(s.toFall, 0)} deg from the fall line at {f(s.speed, 1)} m/s");
            check("nearly straight up: slides back into switch, the nose stays up the hill", up.sw && up.minNose > 135 && up.toFall < 30, $"nose {f(up.minNose, 0)} deg, switch {tf(up.sw)}, ends {f(up.toFall, 0)} deg");
            check("a steep climb also falls back into switch", steep.sw && steep.minNose > 110 && steep.toFall < 30, $"nose {f(steep.minNose, 0)} deg, switch {tf(steep.sw)}, ends {f(steep.toFall, 0)} deg");
            check("a climb across the hill comes round nose first", !across.sw && across.toFall < 45, $"switch {tf(across.sw)}, ends {f(across.toFall, 0)} deg");
        }

        [Test]
        public void FlatBaseCatch()
        {
            (bool crashed, double t, double skid, string hit, double side, double moved) slip(double fallLine, double steer, double moguls, double T = 4)
            {
                var r = start(30, 0, EAST, fallLine, moguls);
                var inp = input(); inp.Steer = steer;
                double t = 0, skid = 0;
                while (t < T && r.Crashed <= 0) { r.Update(DT, inp); t += DT; skid = Math.Max(skid, r.Skid); }
                return (r.Crashed > 0, t, skid, r.LastHit, r.CrashSide, DetMath.hypot(r.X, r.Y));
            }
            var bumps = slip(1, 0, 0.4); var bumpsHeld = slip(1, 0.3, 0.4); var bumpsAssist = slip(0.5, 0, 0.4); var groomed = slip(1, 0, 0);
            TestContext.WriteLine($"flat side-slip from a stand on 30 deg: moguls {(bumps.crashed ? $"catch at {f(bumps.t)} s ({bumps.hit}, side {bumps.side})" : "no catch")}, skid {f(bumps.skid)}; with a little uphill edge {(bumpsHeld.crashed ? "catch" : $"no catch, {f(bumpsHeld.moved)} m")}; assisted {(bumpsAssist.crashed ? "catch" : "no catch")}; groomer {(groomed.crashed ? $"catch at {f(groomed.t)} s" : "no catch")} in 4 s");
            check("flat across the slope with nothing pressed it side-slips", bumps.skid > 0.3, $"skid {f(bumps.skid)}");
            check("realistic: side-slipping flat through moguls catches the downhill edge, falling downhill", bumps.crashed && bumps.hit == "catch" && bumps.side == -1, bumps.crashed ? $"{f(bumps.t)} s, side {bumps.side}" : "no catch");
            check("a little uphill edge keeps the downhill edge off the snow", !bumpsHeld.crashed, bumpsHeld.crashed ? $"caught at {f(bumpsHeld.t)} s" : "no catch");
            check("assisted: no flat-base catch", !bumpsAssist.crashed, bumpsAssist.crashed ? "caught" : "no catch");
            Trav real30 = traverse(30, 8, 1), real8 = traverse(8, 8, 1);
            check("a flat traverse at speed on a groomer never catches", !real30.crashed && !real8.crashed, $"30 deg {tf(real30.crashed)}, 8 deg {tf(real8.crashed)}");
        }

        [Test]
        public void StandingAcrossTheHill()
        {
            (double moved, double down, double turned, double speed) stand(double fallLine, double steer, double T = 3)
            {
                var r = start(25, 0, EAST, fallLine);
                var inp = input(); inp.Steer = steer;
                for (int i = 0; i < T * 120; i++)
                {
                    // steering downhill: let go once the board points within 20 deg of the fall line, as a rider would
                    if (steer < 0 && Math.Abs(wrap(r.Heading)) < 20 * D) inp.Steer = 0;
                    r.Update(DT, inp);
                }
                return (DetMath.hypot(r.X, r.Y), r.Y, Math.Abs(wrap(r.Heading - EAST)) / D, r.Speed);
            }
            var loose = stand(1, 0); var held = stand(1, 1); var off = stand(0, 0); var run = stand(1, -1);
            var aLoose = stand(0.5, 0); var aLight = stand(0.5, 0.3); var rLight = stand(1, 0.3); var aFull = stand(0.5, 1);
            TestContext.WriteLine($"assisted on 25 deg for 3 s: no input {f(aLoose.moved)} m; light uphill edge {f(aLight.moved * 100, 1)} cm (realistic {f(rLight.moved)} m); full edge {f(aFull.moved * 100, 1)} cm, board turned {f(aFull.turned, 1)} deg");
            TestContext.WriteLine($"standing on 25 deg for 3 s: no input {f(loose.moved)} m (down {f(loose.down)}); uphill edge held {f(held.moved * 100, 1)} cm, board turned {f(held.turned, 1)} deg; off, no input {f(off.moved * 100, 1)} cm; steer downhill {f(run.speed, 1)} m/s");
            check("realistic: let go of the edge and you start to slide", loose.moved > 0.5 && loose.down > 0.3, $"{f(loose.moved)} m, {f(loose.down)} m downhill");
            check("realistic: holding the uphill edge stands still without spinning the board", held.moved < 0.05 && held.turned < 5, $"{f(held.moved * 100, 1)} cm, turned {f(held.turned, 1)} deg");
            check("assisted: with no input it slides, less than realistic", aLoose.moved > 0.2 && aLoose.moved < loose.moved, $"{f(aLoose.moved)} m against {f(loose.moved)} m");
            check("assisted: a light uphill edge stands still, where realistic needs more", aLight.moved < 0.05 && rLight.moved > 0.5, $"{f(aLight.moved * 100, 1)} cm against {f(rLight.moved)} m");
            check("assisted: holding the uphill edge stands still without spinning the board", aFull.moved < 0.05 && aFull.turned < 5, $"{f(aFull.moved * 100, 1)} cm, turned {f(aFull.turned, 1)} deg");
            check("off: stands still with no input as before", off.moved < 0.05, $"{f(off.moved * 100, 1)} cm");
            check("steering downhill from a stand turns the board and runs", run.speed > 2, $"{f(run.speed, 1)} m/s after 3 s");
        }

        [Test]
        public void EdgeCatches()
        {
            // mid side-slip (board across the hill, sliding straight down it at 4 m/s) roll onto the downhill (left) edge
            (bool crashed, double t, double speed, double across) slam(double fallLine, double steer)
            {
                var r = start(30, 0, EAST, fallLine);
                r.Vy = 4; r.Vz = -Math.Tan(30 * D) * r.Vy;
                var inp = input(); inp.Steer = steer;
                double t = 0;
                while (t < 1 && r.Crashed <= 0) { r.Update(DT, inp); t += DT; }
                return (r.Crashed > 0, t, r.Speed, toFall(r));
            }
            var real = slam(1, -1); var uphill = slam(1, 0.3); var assist = slam(0.5, -1);
            TestContext.WriteLine($"side-slipping down 30 deg at 4 m/s, board across: downhill edge {(real.crashed ? $"slams at {f(real.t)} s" : "no crash")} (realistic), {(assist.crashed ? "slams" : "no crash")} (assisted); a little uphill edge {(uphill.crashed ? "slams" : $"holds, {f(uphill.speed, 1)} m/s and {f(uphill.across, 0)} deg from the fall line after 1 s")}");
            check("realistic: catching the downhill edge in a side-slip is a slam", real.crashed && real.t < 0.5, real.crashed ? $"{f(real.t)} s" : "no crash");
            check("a little uphill edge in the same slide checks it instead", !uphill.crashed && uphill.speed < 2 && uphill.across > 60, uphill.crashed ? "crashed" : $"{f(uphill.speed, 1)} m/s, {f(uphill.across, 0)} deg after 1 s");
            check("assisted: no edge catch", !assist.crashed, assist.crashed ? "crashed" : "no crash");

            // turning onto the downhill edge out of a clean traverse (steady, or keyboard taps) is just a turn
            (bool crashed, double toFall) turnOut(bool taps)
            {
                var r = start(30, 10, EAST, 1);
                var inp = input();
                double t = 0;
                while (t < 3 && r.Crashed <= 0) { inp.Steer = t < 1.5 ? (taps ? ((t % 0.5) < 0.2 ? 1 : 0) : 0.4) : -1; r.Update(DT, inp); t += DT; }
                return (r.Crashed > 0, toFall(r));
            }
            var outSteady = turnOut(false); var outTaps = turnOut(true);
            TestContext.WriteLine($"downhill edge out of a clean 10 m/s traverse on 30 deg: steady {(outSteady.crashed ? "slams" : $"turns, {f(outSteady.toFall, 0)} deg from the fall line after")}; keyboard taps {(outTaps.crashed ? "slams" : "turns")}");
            check("turning onto the downhill edge out of a clean traverse is just a turn", !outSteady.crashed && !outTaps.crashed, $"steady {tf(outSteady.crashed)}, taps {tf(outTaps.crashed)}");

            // sliding sideways at 4 m/s on the flat: the leading edge catches, the trailing edge stops it
            (bool crashed, double t, double side) flatSlide(double steer)
            {
                var r = start(0, 0, EAST, 1);
                r.Vy = 4;
                var inp = input(); inp.Steer = steer;
                double t = 0;
                while (t < 1 && r.Crashed <= 0) { r.Update(DT, inp); t += DT; }
                return (r.Crashed > 0, t, r.CrashSide);
            }
            var lead = flatSlide(-1); var trail = flatSlide(1);
            TestContext.WriteLine($"sliding sideways on the flat at 4 m/s: leading edge {(lead.crashed ? $"slams at {f(lead.t)} s (side {lead.side})" : "no crash")}, trailing edge {(trail.crashed ? "slams" : "stops it")}");
            check("sliding sideways onto the leading edge slams on the flat too, over that edge", lead.crashed && lead.side == -1, lead.crashed ? $"{f(lead.t)} s, side {lead.side}" : "no crash");
            check("the trailing edge in the same slide never catches", !trail.crashed, trail.crashed ? "crashed" : "no crash");
        }

        [Test]
        public void LinkedCarvesNeverCatch()
        {
            (bool crashed, double minSpeed) linked(double fallLine)
            {
                var r = start(15, 20, 0, fallLine);
                var inp = input();
                bool crashed = false;
                double minSpeed = 99;
                for (int i = 0; i < 720; i++) { inp.Steer = (i / 120) % 2 != 0 ? -1 : 1; r.Update(DT, inp); if (r.Crashed > 0) crashed = true; minSpeed = Math.Min(minSpeed, r.Speed); }
                return (crashed, minSpeed);
            }
            var on = linked(1); var off = linked(0);
            TestContext.WriteLine($"linked 1 s full carves from 20 m/s on 15 deg for 6 s: slowest {f(on.minSpeed, 1)} m/s realistic, {f(off.minSpeed, 1)} m/s off");
            check("linked carves at speed never catch an edge", !on.crashed, on.crashed ? "crashed" : "no crash");
            // linked turns finished right across a steep slope (even past it) change onto the downhill edge every time
            int steepCatches = 0, steepRuns = 0;
            foreach (double deg in new[] { 20.0, 30, 35 }) foreach (double v in new[] { 8.0, 15 }) foreach (double swing in new[] { 85.0, 100 }) foreach (double amt in new[] { 1, 0.6 })
            {
                var r = start(deg, v, 0, 1);
                var inp = input(); inp.Steer = amt; steepRuns++;
                for (int i = 0; i < 120 * 10 && r.Crashed <= 0; i++)
                {
                    double h = wrap(r.Heading) / D;
                    if (inp.Steer > 0 && h > swing) inp.Steer = -amt; else if (inp.Steer < 0 && h < -swing) inp.Steer = amt;
                    r.Update(DT, inp);
                }
                if (r.Crashed > 0) steepCatches++;
            }
            check("linked turns finished across a steep slope never catch", steepCatches == 0, $"{steepCatches} of {steepRuns} runs caught");
            check("linked carves scrub little extra speed with the fall line on", on.minSpeed > off.minSpeed - 1.5, $"{f(on.minSpeed, 1)} vs {f(off.minSpeed, 1)} m/s");
        }

        sealed class Slide { public Rider r; public double t, v0, speed1, speed3, end, dist, drop, maxVUp, maxY; public bool wasAir; public List<double> trail; }

        /// <summary>crash at `v` m/s along `dir` on a `deg` plane (or on `pack`, with `collider`); the slide</summary>
        static Slide slide(double deg, double v, double dir = 0, double fallLine = 1, IGround pack = null, ICollider collider = null)
        {
            var r = new Rider(pack ?? RideGround.Incline(deg), collider) { FallLine = fallLine };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, dir);
            r.Vx = Math.Sin(dir) * v; r.Vy = Math.Cos(dir) * v;
            r.Crash(1.3);
            double v0 = r.Speed, z0 = r.Z, t = 0, speed1 = double.NaN, speed3 = double.NaN, maxVUp = double.NegativeInfinity, maxY = double.NegativeInfinity;
            bool wasAir = false;
            var inp = input();
            var trail = new List<double>();
            while (r.Crashed > 0 && t < 10)
            {
                r.Update(DT, inp); t += DT;
                if (double.IsNaN(speed1) && t >= 1) speed1 = r.Speed;
                if (double.IsNaN(speed3) && t >= 3) speed3 = r.Speed;
                maxVUp = Math.Max(maxVUp, -r.Vy * Math.Cos(dir)); // the uphill part of the slide (dir 0 is downhill)
                maxY = Math.Max(maxY, r.Y);
                if (r.CrashAir) wasAir = true;
                trail.Add(r.X); trail.Add(r.Y); trail.Add(r.Z);
            }
            return new Slide { r = r, t = t, v0 = v0, speed1 = speed1, speed3 = speed3, end = r.Speed, dist = DetMath.hypot(r.X, r.Y), drop = z0 - r.Z, maxVUp = maxVUp, wasAir = wasAir, maxY = maxY, trail = trail };
        }

        static string fmt(Slide s) => $"{f(s.dist, 1)} m in {f(s.t)} s, {f(s.v0, 1)} m/s after the impact, {(double.IsNaN(s.speed1) ? "-" : f(s.speed1, 1))} m/s at 1 s, {(double.IsNaN(s.speed3) ? "-" : f(s.speed3, 1))} at 3 s, up at {f(s.end, 1)} m/s";

        /// <summary>a trunk 20 m down the fall line (radius 0.3, pushed out to 0.3 + the body's radius); BUG-141: no rocks</summary>
        sealed class Trunk : ICollider
        {
            public const double Y = 20;
            public RockDome rockDome(double x, double y, double span, RockDome @out) { @out.h = 0; @out.gx = 0; @out.gy = 0; return @out; }
            public double floorAt(double x, double y, double z, double reach) => double.NegativeInfinity;
            public double brushAt(double x, double y, double z, double r) => 0;
            public double segmentHit(double ax, double ay, double az, double bx, double by, double bz, double pad = 0.4) => 1;
            public Hit resolve(double x, double y, double z, double rad, Aloft aloft = Aloft.No)
            {
                double dx = x, dy = y - Y, d = DetMath.hypot(dx, dy), R = 0.3 + rad;
                if (d >= R) return null;
                double nx = d > 1e-6 ? dx / d : 0, ny = d > 1e-6 ? dy / d : -1;
                return new Hit { x = nx * R, y = Y + ny * R, nx = nx, ny = ny, kind = 0, inside = false, top = z + 10, ledge = false, ground = double.NaN };
            }
        }

        [Test]
        public void CrashSlide()
        {
            Slide blue = slide(20, 20), green = slide(10, 20), black = slide(30, 20), flat = slide(0, 20), uphill = slide(20, 12, Math.PI), assist = slide(20, 20, 0, 0.5);
            TestContext.WriteLine("crash slide from 20 m/s straight down the fall line:");
            foreach (var (k, s) in new[] { ("green 10 deg", green), ("blue 20 deg", blue), ("black 30 deg", black), ("flat", flat), ("blue, assisted", assist) }) TestContext.WriteLine($"  {k,-15}: {fmt(s)}");
            TestContext.WriteLine($"  uphill on 20 deg from 12 m/s: {fmt(uphill)}");
            check("the impact takes about a quarter of the speed", Math.Abs(blue.v0 - 15) < 0.01, $"{f(blue.v0, 1)} m/s from 20");
            check("blue: the body slides on well down the hill (tens of metres, not about 7)", blue.dist > 30 && blue.dist < 90 && blue.speed1 > 10, fmt(blue));
            check("green: slows and stops much sooner than on the blue", green.dist < 0.7 * blue.dist && green.speed3 < 0.6 * blue.speed3 && green.t < blue.t - 0.5, $"{fmt(green)}; blue {f(blue.speed3, 1)} m/s at 3 s");
            check("black: the slide is capped, no soft lock", black.t <= 6.05 && black.end == 0 && black.dist > blue.dist, fmt(black));
            check("flat: a crash on the flat still stops", flat.end < 2 && flat.t < 3 && flat.dist < 25, fmt(flat));
            check("uphill: slows to a stop and is never pushed back up the hill", uphill.maxVUp <= uphill.v0 + 1e-6 && uphill.end < 2 && uphill.t < 2.5, fmt(uphill));
            var all = new[] { blue, green, black, flat, uphill };
            check("never up while still moving fast", all.All(s => s.end < 2), string.Join(", ", all.Select(s => f(s.end, 1))));
            check("assisted: a shorter slide than realistic", assist.dist < 0.8 * blue.dist, $"{f(assist.dist, 1)} m against {f(blue.dist, 1)} m");
            // the same crash twice lands on the same metre (replays and recordings rerun the sim)
            var again = slide(20, 20);
            check("the slide is deterministic", again.trail.SequenceEqual(blue.trail), $"{again.trail.Count / 3} and {blue.trail.Count / 3} steps");

            var trunk = slide(20, 20, 0, 1, null, new Trunk());
            TestContext.WriteLine($"  blue with a trunk 20 m down: {fmt(trunk)}, furthest {f(trunk.maxY, 1)} m down");
            check("a crash into a trunk still stops at the trunk", trunk.maxY < Trunk.Y && trunk.dist < Trunk.Y + 1, $"furthest {f(trunk.maxY, 1)} m down, ends {f(trunk.r.Y, 1)} m");
            // FEAT-307: a sitting snowboarder 20 m down, the parts StaticPeople puts in the real Collider (kind 0, like a trunk)
            var people = new Collider();
            double sz = -Math.Tan(20 * D) * Trunk.Y;
            people.add(0, Trunk.Y, 0.45, sz - 1, sz + 1.1, 0);
            people.add(0.6, Trunk.Y + 0.42, 0.3, sz - 1, sz + 0.35, 0); people.add(-0.6, Trunk.Y + 0.42, 0.3, sz - 1, sz + 0.35, 0);
            var person = slide(20, 20, 0, 1, null, people);
            TestContext.WriteLine($"  blue with a sitting person 20 m down: {fmt(person)}, furthest {f(person.maxY, 1)} m down");
            check("a crash into a static person stops at the person, like a trunk", person.maxY < Trunk.Y && person.dist < Trunk.Y + 1, $"furthest {f(person.maxY, 1)} m down, ends {f(person.r.Y, 1)} m");

            // a 20 deg slope with a 12 m cliff band 15 m down
            double t20 = Math.Tan(20 * D), k20 = 1 / DetMath.hypot(t20, 1);
            const double CLIFF_Y = 15;
            Func<double, double, double> cliffH = (x, y) => -t20 * y - (y > CLIFF_Y ? 12 : 0);
            var cliff = new RideGround(cliffH, (x, y, o) => { o[0] = 0; o[1] = t20 * k20; o[2] = k20; });
            var offCliff = slide(20, 20, 0, 1, cliff);
            double cliffTop = -t20 * CLIFF_Y;
            // glued to the face would put the body at the foot at once; falling, it is still above the foot a step past the edge
            int i = 0; while (i < offCliff.trail.Count && offCliff.trail[i + 1] <= CLIFF_Y + 1) i += 3;
            double pastZ = offCliff.trail[i + 2], footZ = cliffH(0, offCliff.trail[i + 1]);
            TestContext.WriteLine($"  blue over a 12 m cliff band: {fmt(offCliff)}, {f(pastZ - footZ, 1)} m above the snow 1 m past the edge, {f(offCliff.drop, 1)} m down in all");
            check("a crash over a cliff falls off it instead of sticking to the face", offCliff.wasAir && pastZ - footZ > 2 && offCliff.drop > -cliffTop + 12, $"airborne {tf(offCliff.wasAir)}, {f(pastZ - footZ, 1)} m above the snow past the edge");
        }
    }
}
