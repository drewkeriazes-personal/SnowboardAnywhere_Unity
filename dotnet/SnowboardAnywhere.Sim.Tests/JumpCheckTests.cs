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
            new Input { steer = steer, tuck = tuck, brake = brake, jumpHeld = jumpHeld, jumpReleased = jumpReleased, squat = squat, lean = lean };

        static Rider flatRider(JumpMode mode)
        {
            var r = new Rider(new PlaneGround(0), null) { jumpMode = mode };
            r.reset(0, 0, 0);
            r.vy = 8;
            return r;
        }

        struct Pop { public double peak, vz; public bool popped; }

        /// <summary>ride at 8 m/s on the flat, hold jump for `hold` s (with `lean` / `squat` held), release: the peak and takeoff vz</summary>
        static Pop pop(JumpMode mode, double hold, double lean = 0, bool squat = false)
        {
            var r = flatRider(mode);
            for (int i = 0; i < 60; i++) r.update(FRAME, inp(squat: squat, lean: lean));
            int frames = (int)DetMath.round(hold / FRAME);
            for (int i = 0; i < frames; i++) r.update(FRAME, inp(jumpHeld: true, squat: squat, lean: lean));
            double peak = 0;
            int k = 0;
            r.update(FRAME, inp(jumpReleased: true, squat: squat, lean: lean));
            double vz = r.vz;
            while (!r.onGround && k++ < 600) { r.update(FRAME, inp()); peak = Math.Max(peak, r.z); }
            return new Pop { peak = peak, vz = vz, popped = k > 0 };
        }

        struct Nollie { public double f, fAt, last; public bool crashed; }

        /// <summary>squat nollie, then W in the air: "again" let go a frame and held again, "held" kept down, "off" let go</summary>
        static Nollie nollie(JumpMode mode, string how, double at = 0.15)
        {
            var r = flatRider(mode);
            for (int i = 0; i < 60; i++) r.update(FRAME, inp(squat: true));
            for (int i = 0; i < 60; i++) r.update(FRAME, inp(lean: 1, squat: true, jumpHeld: true));
            r.update(FRAME, inp(lean: 1, squat: true, tuck: true, jumpReleased: true));
            if (how == "again") r.update(FRAME, inp());
            double f = 0, last = 0, fAt = double.NaN;
            for (int k = 0; k < 600 && !r.onGround; k++)
            {
                f = Math.Max(f, r.flip); last = r.flip;
                if (double.IsNaN(fAt) && r.airTime >= at) fAt = r.flip;
                r.update(FRAME, inp(tuck: how != "off"));
            }
            return new Nollie { f = f, fAt = fAt, last = last, crashed = r.crashed > 0 };
        }

        /// <summary>a full charge (squat ollie if `big`) with full steer through the air: the spin on the landing</summary>
        static double spin(JumpMode mode, bool big)
        {
            var r = flatRider(mode);
            double lean = big ? -1 : 0;
            for (int i = 0; i < 60; i++) r.update(FRAME, inp(squat: big));
            for (int i = 0; i < 60; i++) r.update(FRAME, inp(lean: lean, squat: big, jumpHeld: true));
            r.update(FRAME, inp(lean: lean, squat: big, jumpReleased: true));
            double s = 0;
            for (int k = 0; k < 600 && !r.onGround; k++) { s = r.spin; r.update(FRAME, inp(steer: 1)); }
            return Math.Abs(s);
        }

        /// <summary>a full charge straight down a `deg` slope at `v`: the most clearance square to it and the air time</summary>
        static (double clear, double air) slopePop(JumpMode mode, double deg, double v)
        {
            double a = deg * D, t = Math.Tan(a), c = Math.Cos(a);
            var r = new Rider(new PlaneGround(deg), null) { jumpMode = mode };
            r.reset(0, 0, 0); r.vy = v * c; r.vz = -v * Math.Sin(a);
            for (int i = 0; i < 60; i++) r.update(FRAME, inp(jumpHeld: true));
            r.update(FRAME, inp(jumpReleased: true));
            double clear = 0;
            int k = 0;
            for (; k < 900 && !r.onGround; k++) { clear = Math.Max(clear, (r.z + t * r.y) * c); r.update(FRAME, inp()); }
            return (clear, k * FRAME);
        }

        static string m(double x) => $"{f(x)} m";
        static string deg(double a) => $"{f(a / D, 0)} deg";

        [Test]
        public void PopHeights()
        {
            const double TAP = 0.1, FULL = 1.0;
            Pop at = pop(JumpMode.arcade, TAP), af = pop(JumpMode.arcade, FULL);
            Pop rt = pop(JumpMode.real, TAP), rf = pop(JumpMode.real, FULL), ro = pop(JumpMode.real, FULL, lean: -1), rs = pop(JumpMode.real, FULL, lean: -1, squat: true);
            foreach (var (name, p) in new[] { ("arcade tap", at), ("arcade full", af), ("arcade full ollie", pop(JumpMode.arcade, FULL, lean: -1)), ("arcade full squat ollie", pop(JumpMode.arcade, FULL, lean: -1, squat: true)), ("real   tap", rt), ("real   full", rf), ("real   full ollie", ro), ("real   full squat ollie", rs) })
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
            double fr = nollie(JumpMode.real, "again").f, fa = nollie(JumpMode.arcade, "again").f;
            check("real: no front flip off flat snow (short of 300 deg, the crash window)", fr < 300 * D, deg(fr));
            check("arcade: a front flip off flat snow still goes round", fa > 2 * Math.PI, deg(fa));
            var held = nollie(JumpMode.real, "held");
            check("real: W kept down from a nollie barely turns before the tuck is in (under 12 deg at 0.15 s)", held.fAt < 12 * D, deg(held.fAt));
            check("real: and then flips on, too late to land off flat snow (you land on your face)", held.crashed && held.last > 60 * D, $"{deg(held.last)} at the landing");
            foreach (var mode in new[] { JumpMode.real, JumpMode.arcade })
            {
                var h = nollie(mode, "off");
                check($"{mode}: a nollie with W let go at the pop lands near level", !h.crashed && Math.Abs(h.last) < 35 * D, $"{deg(h.last)} at the landing{(h.crashed ? ", crashed" : "")}");
            }
            double s1 = spin(JumpMode.real, false), s2 = spin(JumpMode.real, true);
            check("real: a full charge spins a 180", s1 > Math.PI, deg(s1));
            check("real: no 360 off flat snow, even from a squat ollie", s2 < 300 * D, deg(s2));
        }

        [Test]
        public void PopDownASlope()
        {
            var slow = slopePop(JumpMode.real, 20, 5);
            var fast = slopePop(JumpMode.real, 20, 20);
            var arc = slopePop(JumpMode.arcade, 20, 20);
            check("real: a pop down a 20 deg slope at 20 m/s clears about what it does slowly", fast.clear < 0.65 && fast.clear < slow.clear + 0.1, $"{m(fast.clear)} at 20 m/s, {m(slow.clear)} at 5 m/s, {f(fast.air)} s of air");
            check("arcade: keeps the big air down a slope at speed", arc.clear > 5, m(arc.clear));
        }

        [Test]
        public void TuckMidFlip()
        {
            (double before, double after, double top) go(Input mid)
            {
                var r = new Rider(new PlaneGround(0), null) { jumpMode = JumpMode.arcade };
                r.reset(0, 0, 0); r.vy = 8; r.onGround = false; r.vz = 12; r.z = 0.1; r.airTime = 0;
                for (int i = 0; i < 60; i++) r.update(FRAME, inp(tuck: true));
                double before = r.flipRate, top = 0;
                r.update(FRAME, mid);
                double after = r.flipRate;
                for (int i = 0; i < 30 && !r.onGround; i++) { r.update(FRAME, inp(tuck: true)); top = Math.Max(top, r.flipRate); }
                return (before, after, top);
            }
            var rev = go(inp(brake: true));
            var again = go(inp());
            check("W to S mid-flip eases the rotation round, no dead stop", rev.after > 0.7 * rev.before, $"{deg(rev.before)}/s to {deg(rev.after)}/s in a frame");
            check("W let go and pressed again mid-flip stays at the flip rate", again.top < 1.1 * 2.2 * Math.PI, $"top {deg(again.top)}/s");
        }
    }
}
