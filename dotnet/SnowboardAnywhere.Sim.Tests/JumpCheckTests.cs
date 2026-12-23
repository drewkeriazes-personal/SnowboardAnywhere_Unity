using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS jump check (game/tools/jumpcheck.mjs, FEAT-311): pops on an exact flat plane through the rider's own
    /// update loop at 60 fps, in each jump mode, with the same rides and pass criteria.
    /// </summary>
    public class JumpCheckTests
    {
        const double FRAME = 1.0 / 60;

        static Input inp(double steer = 0, bool tuck = false, bool brake = false, bool jumpHeld = false, bool jumpReleased = false, bool squat = false, double lean = 0) =>
            new Input { Steer = steer, Tuck = tuck, Brake = brake, JumpHeld = jumpHeld, JumpReleased = jumpReleased, Squat = squat, Lean = lean };

        static Rider flatRider(JumpMode mode)
        {
            var r = new Rider(new PlaneGround(0), null) { JumpMode = mode };
            r.Reset(0, 0, 0);
            r.Vy = 8;
            return r;
        }

        struct Pop { public double peak, vz; public bool popped; }

        /// <summary>ride at 8 m/s on the flat, hold jump for `hold` s (with `lean` / `squat` held), release: the peak and takeoff vz</summary>
        static Pop pop(JumpMode mode, double hold, double lean = 0, bool squat = false)
        {
            var r = flatRider(mode);
            for (int i = 0; i < 60; i++) r.Update(FRAME, inp(squat: squat, lean: lean));
            int frames = (int)DetMath.round(hold / FRAME);
            for (int i = 0; i < frames; i++) r.Update(FRAME, inp(jumpHeld: true, squat: squat, lean: lean));
            double peak = 0;
            int k = 0;
            r.Update(FRAME, inp(jumpReleased: true, squat: squat, lean: lean));
            double vz = r.Vz;
            while (!r.OnGround && k++ < 600) { r.Update(FRAME, inp()); peak = Math.Max(peak, r.Z); }
            return new Pop { peak = peak, vz = vz, popped = k > 0 };
        }

        struct Nollie { public double f, fAt, last; public bool crashed; }

        /// <summary>squat nollie, then W in the air: "again" let go a frame and held again, "held" kept down, "off" let go</summary>
        static Nollie nollie(JumpMode mode, string how, double at = 0.15)
        {
            var r = flatRider(mode);
            for (int i = 0; i < 60; i++) r.Update(FRAME, inp(squat: true));
            for (int i = 0; i < 60; i++) r.Update(FRAME, inp(lean: 1, squat: true, jumpHeld: true));
            r.Update(FRAME, inp(lean: 1, squat: true, tuck: true, jumpReleased: true));
            if (how == "again") r.Update(FRAME, inp());
            double f = 0, last = 0, fAt = double.NaN;
            for (int k = 0; k < 600 && !r.OnGround; k++)
            {
                f = Math.Max(f, r.Flip); last = r.Flip;
                if (double.IsNaN(fAt) && r.AirTime >= at) fAt = r.Flip;
                r.Update(FRAME, inp(tuck: how != "off"));
            }
            return new Nollie { f = f, fAt = fAt, last = last, crashed = r.Crashed > 0 };
        }

        /// <summary>
        /// a full charge (squat ollie if `big`), the spin coiled with the steer held through the charge unless `coil` is
        /// false, and full steer through the air: the spin on the landing
        /// </summary>
        static double spin(JumpMode mode, bool big, bool coil = true)
        {
            var r = flatRider(mode);
            double lean = big ? -1 : 0;
            for (int i = 0; i < 60; i++) r.Update(FRAME, inp(squat: big));
            for (int i = 0; i < 60; i++) r.Update(FRAME, inp(steer: coil ? 1 : 0, lean: lean, squat: big, jumpHeld: true));
            r.Update(FRAME, inp(lean: lean, squat: big, jumpReleased: true));
            double s = 0;
            for (int k = 0; k < 600 && !r.OnGround; k++) { s = r.Spin; r.Update(FRAME, inp(steer: 1)); }
            return Math.Abs(s);
        }

        /// <summary>a full charge straight down a `deg` slope at `v`: the most clearance square to it and the air time</summary>
        static (double clear, double air) slopePop(JumpMode mode, double deg, double v)
        {
            double a = deg * D, t = Math.Tan(a), c = Math.Cos(a);
            var r = new Rider(new PlaneGround(deg), null) { JumpMode = mode };
            r.Reset(0, 0, 0); r.Vy = v * c; r.Vz = -v * Math.Sin(a);
            for (int i = 0; i < 60; i++) r.Update(FRAME, inp(jumpHeld: true));
            r.Update(FRAME, inp(jumpReleased: true));
            double clear = 0;
            int k = 0;
            for (; k < 900 && !r.OnGround; k++) { clear = Math.Max(clear, (r.Z + t * r.Y) * c); r.Update(FRAME, inp()); }
            return (clear, k * FRAME);
        }

        static string m(double x) => $"{f(x)} m";
        static string deg(double a) => $"{f(a / D, 0)} deg";

        [Test]
        public void PopHeights()
        {
            const double TAP = 0.1, FULL = 1.0;
            Pop at = pop(JumpMode.Arcade, TAP), af = pop(JumpMode.Arcade, FULL);
            Pop rt = pop(JumpMode.Real, TAP), rf = pop(JumpMode.Real, FULL), ro = pop(JumpMode.Real, FULL, lean: -1), rs = pop(JumpMode.Real, FULL, lean: -1, squat: true);
            foreach (var (name, p) in new[] { ("arcade tap", at), ("arcade full", af), ("arcade full ollie", pop(JumpMode.Arcade, FULL, lean: -1)), ("arcade full squat ollie", pop(JumpMode.Arcade, FULL, lean: -1, squat: true)), ("real   tap", rt), ("real   full", rf), ("real   full ollie", ro), ("real   full squat ollie", rs) })
                TestContext.WriteLine($"     {name,-24} peak {m(p.peak)}  takeoff {f(p.vz)} m/s");
            check("arcade tap unchanged", Math.Abs(at.peak - 0.57) < 0.06, m(at.peak));
            check("arcade full charge unchanged", Math.Abs(af.peak - 2.52) < 0.1, m(af.peak));
            check("real full charge at the high end of an expert ollie (0.38 to 0.48 m)", rf.peak > 0.38 && rf.peak < 0.48, m(rf.peak));
            check("real squat ollie at an expert best (0.55 to 0.65 m)", rs.peak > 0.55 && rs.peak < 0.65, m(rs.peak));
            check("real tap clearly smaller than a full charge", rt.peak < 0.5 * rf.peak, $"{m(rt.peak)} against {m(rf.peak)}");
            check("real tap still pops", rt.popped && rt.peak > 0.08, m(rt.peak));
            check("real ollie still higher than a plain pop", ro.peak > rf.peak, $"{m(ro.peak)} against {m(rf.peak)}");
        }

        [Test]
        public void FlipsAndSpins()
        {
            double fr = nollie(JumpMode.Real, "again").f, fa = nollie(JumpMode.Arcade, "again").f;
            check("real: no front flip off flat snow (short of 300 deg, the crash window)", fr < 300 * D, deg(fr));
            check("arcade: a front flip off flat snow still goes round", fa > 2 * Math.PI, deg(fa));
            var held = nollie(JumpMode.Real, "held");
            check("real: W kept down from a nollie barely turns before the tuck is in (under 12 deg at 0.15 s)", held.fAt < 12 * D, deg(held.fAt));
            check("real: and then flips on, too late to land off flat snow (you land on your face)", held.crashed && held.last > 60 * D, $"{deg(held.last)} at the landing");
            foreach (var mode in new[] { JumpMode.Real, JumpMode.Arcade })
            {
                var h = nollie(mode, "off");
                check($"{mode}: a nollie with W let go at the pop lands near level", !h.crashed && Math.Abs(h.last) < 35 * D, $"{deg(h.last)} at the landing{(h.crashed ? ", crashed" : "")}");
            }
            double s1 = spin(JumpMode.Real, false), s2 = spin(JumpMode.Real, true);
            check("real: a full charge spins a 180", s1 > Math.PI, deg(s1));
            check("real: no 360 off flat snow, even from a squat ollie", s2 < 300 * D, deg(s2));
            double s0 = spin(JumpMode.Real, false, coil: false);
            check("real: no wind-up, no spin: the steer in the air alone barely turns the rider", s0 < 10 * D, deg(s0));
        }

        /// <summary>
        /// A slight turn held down a mogul field: every hop off a bump lands within a few degrees of the line it left on
        /// (the steer adds no spin without a wind-up) and none crashes
        /// </summary>
        [Test]
        public void SlightTurnOffBumpsLandsOnTheLine()
        {
            var r = new Rider(new MogulPlane(25, 0.7, MogulShape.Default), null);
            r.Reset(0, 0, Math.PI, 1);
            const double dt = 1.0 / 120;
            int hops = 0;
            double worst = 0, leftAt = 0;
            for (double t = 0; t < 10 && r.Crashed <= 0 && !r.IsOnFoot; t += dt)
            {
                bool was = r.OnGround;
                r.Update(dt, new Input { Steer = Math.Floor(t / 1.5) % 2 == 0 ? 0.4 : -0.4 });
                if (was && !r.OnGround) leftAt = r.Heading;
                if (!was && r.OnGround) { hops++; worst = Math.Max(worst, Math.Abs(RiderMath.Wrap(r.Heading - leftAt))); }
            }
            TestContext.WriteLine($"{hops} hops, worst yaw change over a hop {deg(worst)}, crashed {r.Crashed > 0}");
            check("the ride leaves the snow off the bumps", hops > 3, $"{hops} hops");
            check("a slight turn off a bump lands within 3 deg of the line it left on", worst < 3 * D, deg(worst));
            check("no crash from turning along the bumps", r.Crashed <= 0, "crashed");
        }

        [Test]
        public void ATuckHeldOverBumpsDoesNotPitchTheRider()
        {
            var r = new Rider(new MogulPlane(25, 0.7, MogulShape.Default), null);
            r.Reset(0, 0, Math.PI, 1);
            int air = 0;
            double most = 0;
            for (int i = 0; i < 1200 && r.Crashed <= 0; i++)
            {
                r.Update(1.0 / 120, inp(tuck: true));
                if (r.OnGround || r.Y > -16) continue; // the field is full from 15 m down the run
                air++; most = Math.Max(most, Math.Abs(r.Flip));
            }
            check("the ride leaves the snow off the bumps", air > 10, $"{air} steps in the air");
            check("W held for the tuck is no flip off a bump", most == 0, deg(most));
        }

        [Test]
        public void PopDownASlope()
        {
            var slow = slopePop(JumpMode.Real, 20, 5);
            var fast = slopePop(JumpMode.Real, 20, 20);
            var arc = slopePop(JumpMode.Arcade, 20, 20);
            check("real: a pop down a 20 deg slope at 20 m/s clears about what it does slowly", fast.clear < 0.65 && fast.clear < slow.clear + 0.1, $"{m(fast.clear)} at 20 m/s, {m(slow.clear)} at 5 m/s, {f(fast.air)} s of air");
            check("arcade: keeps the big air down a slope at speed", arc.clear > 5, m(arc.clear));
        }

        [Test]
        public void TuckMidFlip()
        {
            (double before, double after, double top) go(Input mid)
            {
                var r = new Rider(new PlaneGround(0), null) { JumpMode = JumpMode.Arcade };
                r.Reset(0, 0, 0); r.Vy = 8; r.OnGround = false; r.Vz = 12; r.Z = 0.1; r.AirTime = 0;
                for (int i = 0; i < 60; i++) r.Update(FRAME, inp(tuck: true));
                double before = r.FlipRate, top = 0;
                r.Update(FRAME, mid);
                double after = r.FlipRate;
                for (int i = 0; i < 30 && !r.OnGround; i++) { r.Update(FRAME, inp(tuck: true)); top = Math.Max(top, r.FlipRate); }
                return (before, after, top);
            }
            var rev = go(inp(brake: true));
            var again = go(inp());
            check("W to S mid-flip eases the rotation round, no dead stop", rev.after > 0.7 * rev.before, $"{deg(rev.before)}/s to {deg(rev.after)}/s in a frame");
            check("W let go and pressed again mid-flip stays at the flip rate", again.top < 1.1 * 2.2 * Math.PI, $"top {deg(again.top)}/s");
        }
    }
}
