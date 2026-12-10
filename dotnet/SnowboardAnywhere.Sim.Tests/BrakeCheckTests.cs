using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS brake check (game/tools/brakecheck.mjs, FEAT-065, FEAT-133): hockey-stop times and distances
    /// against Komissarov's figures, the swing, release, standing across the hill, and the steer working the edge.
    /// Same rides and pass criteria.
    /// </summary>
    public class BrakeCheckTests
    {
        struct Stop { public Rider r; public double t, dist, gamma03, peak; }

        /// <summary>hold brake from speed to a stop: time, distance, board angle to travel at 0.3 s</summary>
        static Stop stop(double deg, double v, Discipline disc = Discipline.board, double steer = 0)
        {
            var r = brakeStart(deg, v, 0, disc);
            var inp = input(); inp.brake = true; inp.steer = steer;
            double t = 0, gamma03 = double.NaN, x0 = r.x, y0 = r.y, peak = 0;
            while (t < 10)
            {
                r.update(DT, inp); t += DT;
                if (Math.Abs(t - 0.3) < DT / 2) gamma03 = Math.Abs(angle(r.boardYaw - Math.Atan2(r.vx, r.vy)));
                peak = Math.Max(peak, r.brakeAcc);
                if (r.speed < 0.3) break;
            }
            return new Stop { r = r, t = t, dist = DetMath.hypot(r.x - x0, r.y - y0), gamma03 = gamma03, peak = peak };
        }

        [Test]
        public void HockeyStop()
        {
            foreach (var deg in new[] { 5, 15, 25, 35, 45 })
            {
                var s = stop(deg, 10);
                TestContext.WriteLine($"{deg,2} deg: stop {f(s.t)} s over {f(s.dist, 1)} m, board {f(s.gamma03, 0)} deg off travel at 0.3 s, peak {f(s.peak, 1)} m/s^2, side {s.r.brakeSide}");
            }
            var p = stop(15, 10);
            check("15 deg stop matches the 45-degree-edge target", p.t > 1.3 && p.t < 2.0 && p.dist > 6 && p.dist < 10, $"{f(p.t)} s, {f(p.dist, 1)} m");
            check("board swings across in a fraction of a second", p.gamma03 > 75, $"{f(p.gamma03, 0)} deg off travel at 0.3 s");
            check("default stance is heelside", p.r.brakeSide == -1, $"side {p.r.brakeSide}");
            check("steer right picks toeside", stop(15, 10, Discipline.board, 1).r.brakeSide == 1, "");
            var steep = stop(40, 10);
            check("a 40 deg pitch still stops", steep.t < 6, $"{f(steep.t)} s over {f(steep.dist, 1)} m");
        }

        [Test]
        public void StandsAcrossTheHillThenRidesOff()
        {
            var r = stop(15, 10).r;
            var inp = input();
            inp.brake = true;
            for (int i = 0; i < 30; i++) r.update(DT, inp);
            inp.brake = false;
            // FEAT-134: standing on the slope means holding the uphill edge (steer into the hill)
            inp.steer = DetMath.sign(Math.Sin(r.boardYaw));
            double x0 = r.x, y0 = r.y;
            for (int i = 0; i < 360; i++) r.update(DT, inp);
            double moved = DetMath.hypot(r.x - x0, r.y - y0), across = Math.Abs(Math.Sin(r.boardYaw));
            check("stands still across the hill after release, holding the uphill edge", moved < 0.05 && across > 0.9, $"moved {f(moved * 100, 1)} cm in 3 s, board {f(angle(r.boardYaw), 0)} deg from the fall line");
            // let go of the edge and the board starts to slide (fall line realistic); with it off it stands as before
            inp.steer = 0;
            for (int i = 0; i < 240; i++) r.update(DT, inp);
            double crept = DetMath.hypot(r.x - x0, r.y - y0);
            var r0 = stop(15, 10).r; r0.fallLine = 0;
            var held = input(); held.brake = true;
            for (int i = 0; i < 30; i++) r0.update(DT, held);
            double x1 = r0.x, y1 = r0.y;
            for (int i = 0; i < 360; i++) r0.update(DT, input());
            double stood = DetMath.hypot(r0.x - x1, r0.y - y1);
            check("letting the edge go starts a slide (realistic); fall line off stands with no input", crept > 0.3 && stood < 0.05, $"{f(crept)} m in 2 s realistic, {f(stood * 100, 1)} cm in 3 s off");
            inp.steer = DetMath.sign(Math.Sin(r.boardYaw));
            for (int i = 0; i < 240; i++) r.update(DT, inp); // back on the edge, slowing to a stand
            // turn back down the fall line and ride off
            inp.steer = r.boardYaw > 0 ? -1 : 1;
            for (int i = 0; i < 360 && Math.Abs(angle(r.heading)) > 10; i++) r.update(DT, inp);
            inp.steer = 0;
            for (int i = 0; i < 240; i++) r.update(DT, inp);
            check("steering toward the fall line rides off again", r.speed > 3, $"{f(r.speed, 1)} m/s 2 s after pointing downhill");
        }

        [Test]
        public void ShortDabSwingsBack()
        {
            var r = brakeStart(15, 15);
            var inp = input(); inp.brake = true;
            for (int i = 0; i < 36; i++) r.update(DT, inp);
            double mid = Math.Abs(angle(r.boardYaw - Math.Atan2(r.vx, r.vy)));
            inp.brake = false;
            for (int i = 0; i < 60; i++) r.update(DT, inp);
            double after = Math.Abs(angle(r.boardYaw - Math.Atan2(r.vx, r.vy)));
            check("board swings back to travel after a short brake", mid > 60 && after < 3 && r.speed > 5, $"{f(mid, 0)} deg while braking, {f(after, 1)} deg after release, still {f(r.speed, 1)} m/s");
        }

        [Test]
        public void NoBrakeBoardOnHeading()
        {
            var r = brakeStart(15, 10);
            var inp = input();
            for (int i = 0; i < 240; i++) r.update(DT, inp);
            check("no brake: board stays on the heading", r.boardYaw == r.heading && r.scrape < 0.01, $"yaw {f(angle(r.boardYaw))}, heading {f(angle(r.heading))}");
        }

        [Test]
        public void Skis()
        {
            var fast = stop(15, 10, Discipline.ski);
            var slow = stop(15, 3, Discipline.ski);
            check("skis hockey stop at speed", fast.gamma03 > 75, $"{f(fast.gamma03, 0)} deg, stop {f(fast.t)} s over {f(fast.dist, 1)} m");
            check("skis snowplough when slow", slow.gamma03 < 10 && slow.t < 4, $"{f(slow.gamma03, 0)} deg, stop {f(slow.t)} s over {f(slow.dist, 1)} m");
        }

        // ---- FEAT-133: the brake's edge changes speed and direction
        struct Mod { public Rider r; public double t, dist, turnAt, speedAt, turnEnd, side; }

        /// <summary>brake from `v` m/s down a `deg` slope; after the stance is picked hold the steer at `mod` x the brake
        /// side (+1 into the edge, -1 away). The stop time (NaN if still moving after `T` s), the distance, and the travel
        /// direction's turn (deg) and speed at `tAt` s.</summary>
        static Mod stopMod(double deg, double v, double mod, double T = 6, double tAt = 1.5)
        {
            var r = brakeStart(deg, v);
            var inp = input(); inp.brake = true;
            double t = 0, tStop = double.NaN, turnAt = double.NaN, speedAt = double.NaN, turnEnd = 0, x0 = r.x, y0 = r.y;
            while (t < T)
            {
                if (t > 0.05) inp.steer = mod * r.brakeSide;
                r.update(DT, inp); t += DT;
                if (r.speed > 0.5) turnEnd = angle(Math.Atan2(r.vx, r.vy));
                if (Math.Abs(t - tAt) < DT / 2) { turnAt = turnEnd; speedAt = r.speed; }
                if (r.speed < 0.3) { tStop = t; break; }
            }
            return new Mod { r = r, t = tStop, dist = DetMath.hypot(r.x - x0, r.y - y0), turnAt = turnAt, speedAt = speedAt, turnEnd = turnEnd, side = r.brakeSide };
        }

        [Test]
        public void SteerWorksTheEdge()
        {
            Mod into = stopMod(15, 10, 1), plain = stopMod(15, 10, 0), away = stopMod(15, 10, -1);
            check("steering into the edge stops harder than a plain brake", into.t < plain.t && into.dist < plain.dist, $"{f(into.t)} s / {f(into.dist, 1)} m vs {f(plain.t)} s / {f(plain.dist, 1)} m");
            check("a plain brake stops about as quickly as before (1.3 to 2.0 s)", plain.t > 1.3 && plain.t < 2.0, $"{f(plain.t)} s");
            check("a plain hockey stop runs nearly straight (hook under 15 deg)", Math.Abs(plain.turnEnd) < 15, $"{f(plain.turnEnd, 0)} deg");
            check("steering away from the edge lets off the brake: no stop on 15 deg", double.IsNaN(away.t) || away.t > 2 * plain.t, double.IsNaN(away.t) ? "still moving at 6 s" : $"{f(away.t)} s");
            check("steering away gives a skidded turn toward the edge side", DetMath.sign(away.turnAt) == away.side && Math.Abs(away.turnAt) > 15 && Math.Abs(away.turnEnd) > 40, $"{f(away.turnAt, 0)} deg at 1.5 s, {f(away.turnEnd, 0)} deg by the stop (side {away.side})");
        }

        [Test]
        public void SkiddedTurnSlowsAndTurns()
        {
            var s = stopMod(8, 10, -1, 1.5);
            check("skidded turn slows and turns together", Math.Abs(s.turnAt) > 20 && s.speedAt < 8.5, $"{f(s.turnAt, 0)} deg, {f(s.speedAt, 1)} m/s");
        }

        [Test]
        public void SideSlip()
        {
            Mod soft = stopMod(35, 2, -1, 3), hard = stopMod(35, 2, 1, 3);
            check("a soft edge side-slips down a steep pitch", double.IsNaN(soft.t) && soft.r.vy > 1, $"{f(soft.r.speed, 1)} m/s after 3 s, vy {f(soft.r.vy, 1)}");
            check("a hard edge holds on it", !double.IsNaN(hard.t) && hard.t < 2.5, double.IsNaN(hard.t) ? $"{f(hard.r.speed, 1)} m/s after 3 s" : $"{f(hard.t)} s");
        }

        [Test]
        public void ReleaseOutOfSkiddedTurn()
        {
            var r = brakeStart(10, 12);
            var inp = input(); inp.brake = true;
            for (int i = 0; i < 120; i++) { if (i > 6) inp.steer = -r.brakeSide; r.update(DT, inp); }
            double vMid = r.speed;
            inp.brake = false; inp.steer = 0;
            double jolt = 0;
            for (int i = 0; i < 60; i++) { double h0 = r.heading; r.update(DT, inp); jolt = Math.Max(jolt, Math.Abs(angle(r.heading - h0)) / DT); }
            double off = Math.Abs(angle(r.heading - Math.Atan2(r.vx, r.vy))), yaw = Math.Abs(angle(r.boardYaw - r.heading));
            check("release rolls back onto the new line without a jolt", off < 5 && yaw < 3 && r.speed > 0.8 * vMid && jolt < 200, $"{f(off, 1)} deg off travel, {f(jolt, 0)} deg/s peak");
        }
    }
}
