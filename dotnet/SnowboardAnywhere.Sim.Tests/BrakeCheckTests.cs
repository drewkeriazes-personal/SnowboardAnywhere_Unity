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
        static Stop stop(double deg, double v, Discipline disc = Discipline.Board, double steer = 0)
        {
            var r = brakeStart(deg, v, 0, disc);
            var inp = input(); inp.Brake = true; inp.Steer = steer;
            double t = 0, gamma03 = double.NaN, x0 = r.X, y0 = r.Y, peak = 0;
            while (t < 10)
            {
                r.Update(DT, inp); t += DT;
                if (Math.Abs(t - 0.3) < DT / 2) gamma03 = Math.Abs(angle(r.BoardYaw - Math.Atan2(r.Vx, r.Vy)));
                peak = Math.Max(peak, r.BrakeAcc);
                if (r.Speed < 0.3) break;
            }
            return new Stop { r = r, t = t, dist = DetMath.hypot(r.X - x0, r.Y - y0), gamma03 = gamma03, peak = peak };
        }

        [Test]
        public void HockeyStop()
        {
            foreach (var deg in new[] { 5, 15, 25, 35, 45 })
            {
                var s = stop(deg, 10);
                TestContext.WriteLine($"{deg,2} deg: stop {f(s.t)} s over {f(s.dist, 1)} m, board {f(s.gamma03, 0)} deg off travel at 0.3 s, peak {f(s.peak, 1)} m/s^2, side {s.r.BrakeSide}");
            }
            var p = stop(15, 10);
            check("15 deg stop matches the 45-degree-edge target", p.t > 1.3 && p.t < 2.0 && p.dist > 6 && p.dist < 10, $"{f(p.t)} s, {f(p.dist, 1)} m");
            check("board swings across in a fraction of a second", p.gamma03 > 75, $"{f(p.gamma03, 0)} deg off travel at 0.3 s");
            check("default stance is heelside", p.r.BrakeSide == -1, $"side {p.r.BrakeSide}");
            check("steer right picks toeside", stop(15, 10, Discipline.Board, 1).r.BrakeSide == 1, "");
            var steep = stop(40, 10);
            check("a 40 deg pitch still stops", steep.t < 6, $"{f(steep.t)} s over {f(steep.dist, 1)} m");
        }

        [Test]
        public void StandsAcrossTheHillThenRidesOff()
        {
            var r = stop(15, 10).r;
            var inp = input();
            inp.Brake = true;
            for (int i = 0; i < 30; i++) r.Update(DT, inp);
            inp.Brake = false;
            // FEAT-134: standing on the slope means holding the uphill edge (steer into the hill)
            inp.Steer = DetMath.sign(Math.Sin(r.BoardYaw));
            double x0 = r.X, y0 = r.Y;
            for (int i = 0; i < 360; i++) r.Update(DT, inp);
            double moved = DetMath.hypot(r.X - x0, r.Y - y0), across = Math.Abs(Math.Sin(r.BoardYaw));
            check("stands still across the hill after release, holding the uphill edge", moved < 0.05 && across > 0.9, $"moved {f(moved * 100, 1)} cm in 3 s, board {f(angle(r.BoardYaw), 0)} deg from the fall line");
            // let go of the edge and the board starts to slide (fall line realistic); with it off it stands as before
            inp.Steer = 0;
            for (int i = 0; i < 240; i++) r.Update(DT, inp);
            double crept = DetMath.hypot(r.X - x0, r.Y - y0);
            var r0 = stop(15, 10).r; r0.FallLine = 0;
            var held = input(); held.Brake = true;
            for (int i = 0; i < 30; i++) r0.Update(DT, held);
            double x1 = r0.X, y1 = r0.Y;
            for (int i = 0; i < 360; i++) r0.Update(DT, input());
            double stood = DetMath.hypot(r0.X - x1, r0.Y - y1);
            check("letting the edge go starts a slide (realistic); fall line off stands with no input", crept > 0.3 && stood < 0.05, $"{f(crept)} m in 2 s realistic, {f(stood * 100, 1)} cm in 3 s off");
            inp.Steer = DetMath.sign(Math.Sin(r.BoardYaw));
            for (int i = 0; i < 240; i++) r.Update(DT, inp); // back on the edge, slowing to a stand
            // turn back down the fall line and ride off
            inp.Steer = r.BoardYaw > 0 ? -1 : 1;
            for (int i = 0; i < 360 && Math.Abs(angle(r.Heading)) > 10; i++) r.Update(DT, inp);
            inp.Steer = 0;
            for (int i = 0; i < 240; i++) r.Update(DT, inp);
            check("steering toward the fall line rides off again", r.Speed > 3, $"{f(r.Speed, 1)} m/s 2 s after pointing downhill");
        }

        [Test]
        public void ShortDabSwingsBack()
        {
            var r = brakeStart(15, 15);
            var inp = input(); inp.Brake = true;
            for (int i = 0; i < 36; i++) r.Update(DT, inp);
            double mid = Math.Abs(angle(r.BoardYaw - Math.Atan2(r.Vx, r.Vy)));
            inp.Brake = false;
            for (int i = 0; i < 60; i++) r.Update(DT, inp);
            double after = Math.Abs(angle(r.BoardYaw - Math.Atan2(r.Vx, r.Vy)));
            check("board swings back to travel after a short brake", mid > 60 && after < 3 && r.Speed > 5, $"{f(mid, 0)} deg while braking, {f(after, 1)} deg after release, still {f(r.Speed, 1)} m/s");
        }

        [Test]
        public void NoBrakeBoardOnHeading()
        {
            var r = brakeStart(15, 10);
            var inp = input();
            for (int i = 0; i < 240; i++) r.Update(DT, inp);
            check("no brake: board stays on the heading", r.BoardYaw == r.Heading && r.Scrape < 0.01, $"yaw {f(angle(r.BoardYaw))}, heading {f(angle(r.Heading))}");
        }

        [Test]
        public void Skis()
        {
            var fast = stop(15, 10, Discipline.Ski);
            var slow = stop(15, 3, Discipline.Ski);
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
            var inp = input(); inp.Brake = true;
            double t = 0, tStop = double.NaN, turnAt = double.NaN, speedAt = double.NaN, turnEnd = 0, x0 = r.X, y0 = r.Y;
            while (t < T)
            {
                if (t > 0.05) inp.Steer = mod * r.BrakeSide;
                r.Update(DT, inp); t += DT;
                if (r.Speed > 0.5) turnEnd = angle(Math.Atan2(r.Vx, r.Vy));
                if (Math.Abs(t - tAt) < DT / 2) { turnAt = turnEnd; speedAt = r.Speed; }
                if (r.Speed < 0.3) { tStop = t; break; }
            }
            return new Mod { r = r, t = tStop, dist = DetMath.hypot(r.X - x0, r.Y - y0), turnAt = turnAt, speedAt = speedAt, turnEnd = turnEnd, side = r.BrakeSide };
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
            check("a soft edge side-slips down a steep pitch", double.IsNaN(soft.t) && soft.r.Vy > 1, $"{f(soft.r.Speed, 1)} m/s after 3 s, vy {f(soft.r.Vy, 1)}");
            check("a hard edge holds on it", !double.IsNaN(hard.t) && hard.t < 2.5, double.IsNaN(hard.t) ? $"{f(hard.r.Speed, 1)} m/s after 3 s" : $"{f(hard.t)} s");
        }

        [Test]
        public void ReleaseOutOfSkiddedTurn()
        {
            var r = brakeStart(10, 12);
            var inp = input(); inp.Brake = true;
            for (int i = 0; i < 120; i++) { if (i > 6) inp.Steer = -r.BrakeSide; r.Update(DT, inp); }
            double vMid = r.Speed;
            inp.Brake = false; inp.Steer = 0;
            double jolt = 0;
            for (int i = 0; i < 60; i++) { double h0 = r.Heading; r.Update(DT, inp); jolt = Math.Max(jolt, Math.Abs(angle(r.Heading - h0)) / DT); }
            double off = Math.Abs(angle(r.Heading - Math.Atan2(r.Vx, r.Vy))), yaw = Math.Abs(angle(r.BoardYaw - r.Heading));
            check("release rolls back onto the new line without a jolt", off < 5 && yaw < 3 && r.Speed > 0.8 * vMid && jolt < 200, $"{f(off, 1)} deg off travel, {f(jolt, 0)} deg/s peak");
        }
    }
}
