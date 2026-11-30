using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS riding switch check (game/tools/fakiecheck.mjs, FEAT-139): 180s and 360s on an exact 17 degree
    /// plane, regular and goofy, the slide back into switch, unstrapping from switch, and the trick names (BUG-060).
    /// </summary>
    public class FakieCheckTests
    {
        const double FRAME = 1.0 / 60;

        /// <summary>what RiderView draws (board, not seated)</summary>
        static double drawn(Rider r) => r.boardYaw + (r.toeSign < 0 ? Math.PI : 0);
        static string deg(double a) => f(a / D, 0);
        static Input steer(double s) => new Input { steer = s };

        /// <summary>run n frames of 1/60 s; the largest frame-to-frame jump of the drawn yaw</summary>
        static double run(Rider r, int n, Input i)
        {
            double worst = 0, prev = drawn(r);
            for (int k = 0; k < n; k++) { r.update(FRAME, i); double d = drawn(r); worst = Math.Max(worst, Math.Abs(wrap(d - prev))); prev = d; }
            return worst;
        }

        /// <summary>launch and spin with steer `s` until the board has turned `a` rad, then hold straight until landing</summary>
        static (double jump, bool landed) spinJump(Rider r, double s, double a)
        {
            r.onGround = false; r.vz = 9; r.z += 0.1; r.airTime = 0; r.spin = 0; r.flip = 0; r.flipRate = 0;
            double jump = 0;
            for (int k = 0; k < 600 && Math.Abs(r.spin) < a - 0.03; k++) jump = Math.Max(jump, run(r, 1, steer(s)));
            int kk = 0;
            while (!r.onGround && kk++ < 600) jump = Math.Max(jump, run(r, 1, input()));
            return (jump, r.onGround);
        }

        /// <summary>the 17 degree plane rising toward +y</summary>
        static Rider rider(bool goofy) => new Rider(new PlaneGround(-17), null) { goofy = goofy };

        [TestCase(false)]
        [TestCase(true)]
        public void Switch(bool goofy)
        {
            var r = rider(goofy);
            var tricks = new List<string>();
            r.onTrick = n => tricks.Add(n);
            r.reset(0, 0, Math.PI); // facing downhill (-y)
            run(r, 240, input());
            check("rides away in the normal stance", !r.@switch && r.speed > 8, $"speed {f(r.speed, 1)}");
            double pre = drawn(r);
            var j = spinJump(r, 1, Math.PI);
            double vAlong = r.vx * Math.Sin(r.heading) + r.vy * Math.Cos(r.heading);
            check("180 lands", j.landed && r.crashed <= 0, $"crashed {f(r.crashed)}");
            check("no drawn yaw jump beyond the spin", j.jump < 0.12, $"largest step {deg(j.jump)} deg");
            check("180 rides away switch", r.@switch, $"switch {r.@switch}");
            check("heading along travel after the 180", vAlong > 0, $"vAlong {f(vAlong, 1)}");
            check("drawn board turned about 180 (tail leading)", Math.Abs(Math.Abs(wrap(drawn(r) - pre)) - Math.PI) < 0.6, $"{deg(wrap(drawn(r) - pre))} deg");
            check("180 trick named", tricks.LastOrDefault() == (goofy ? "Frontside 180" : "Backside 180"), tricks.LastOrDefault());
            double after = run(r, 120, input());
            check("stays switch on its own (2 s)", r.@switch && after < 0.1, $"largest drawn yaw step {deg(after)} deg");
            double h0 = Math.Atan2(r.vx, r.vy);
            run(r, 40, steer(1));
            double dh = wrap(Math.Atan2(r.vx, r.vy) - h0);
            check("steer right turns right riding switch", dh > 0.2 && r.@switch, $"travel turned {deg(dh)} deg");
            run(r, 40, steer(-1));
            check("the toe edge is on the heading left riding regular switch, right riding goofy switch", r.toeSign == (goofy ? 1 : -1), $"toeSign {r.toeSign}");
            run(r, 120, input());
            j = spinJump(r, 1, 2 * Math.PI);
            check("switch 360 lands switch", j.landed && r.@switch && r.crashed <= 0, $"switch {r.@switch} crashed {f(r.crashed)}");
            check("switch 360 named", tricks.LastOrDefault() == (goofy ? "Switch backside 360" : "Switch frontside 360"), tricks.LastOrDefault());
            run(r, 120, input());
            j = spinJump(r, -1, Math.PI);
            check("180 back to the normal stance", j.landed && !r.@switch, $"switch {r.@switch}");
            check("switch 180 named", tricks.LastOrDefault() == (goofy ? "Switch frontside 180" : "Switch backside 180"), tricks.LastOrDefault());

            // carve up the hill until the board stalls and slides back
            var c = rider(goofy);
            c.reset(0, 0, 0); // facing straight uphill
            c.vx = 0; c.vy = 9;
            double before = drawn(c), jumpC = run(c, 300, input());
            check("slid back down the hill into switch", c.@switch && c.vy < -2, $"switch {c.@switch} vy {f(c.vy, 1)}");
            check("still facing the same way (drawn yaw unchanged)", Math.Abs(wrap(drawn(c) - before)) < 0.05 && jumpC < 0.05, $"turned {deg(wrap(drawn(c) - before))} deg, largest step {deg(jumpC)} deg");

            // unstrap and strap back in from switch: the on-foot body is drawn along the heading
            var u = rider(goofy);
            u.reset(0, 0, Math.PI / 2); // across the hill, standing on the edge
            run(u, 60, input());
            u.@switch = true;
            double sw = drawn(u);
            check("unstrap starts", u.toggleBoard() == "", "");
            check("on foot the heading is the way the rider faced", Math.Abs(wrap(u.heading - sw)) < 1e-6 && !u.@switch, $"{deg(wrap(u.heading - sw))} deg");
            run(u, 90, input());
            double walk = u.heading;
            check("strap in starts", u.toggleBoard() == "", "");
            run(u, 90, input());
            check("strapped in normal stance, drawn where the walker faced", !u.unstrapped && !u.@switch && Math.Abs(wrap(drawn(u) - walk)) < 1e-6, $"switch {u.@switch} {deg(wrap(drawn(u) - walk))} deg");
        }

        [Test]
        public void Names()
        {
            check("spinName", Tricks.spinName(-Math.PI, 1) == "Frontside 180" && Tricks.spinName(Math.PI * 2, 1) == "Backside 360" && Tricks.spinName(Math.PI * 2, -1) == "Frontside 360" && Tricks.spinName(1, 1) == "", "");
            string bf = Tricks.switchName(Tricks.trickName(-6.4, 0, 1), true);
            check("switchName", bf == "Switch backflip" && Tricks.switchName("Rodeo 540", true) == "Switch rodeo 540" && Tricks.switchName("Backside 180", false) == "Backside 180", bf);
            // BUG-060: a flip names its spin from a half turn up; a backflip with 360 or more is a rodeo
            double F = Math.PI * 2, H = Math.PI;
            foreach (var (flip, spin, rot, want) in new (double, double, int, string)[] {
                (F, 0, 1, "Front flip"), (-F, 0, 1, "Backflip"), (2 * F, 0, 2, "Double front flip"), (-2 * F, 0, 2, "Double backflip"),
                (F, H, 1, "Front flip 180"), (F, -H, 1, "Front flip 180"), (-F, H, 1, "Backflip 180"), (2 * F, H, 2, "Double front flip 180"), (-2 * F, -H, 2, "Double backflip 180"),
                (F, 2 * H, 1, "Front flip 360"), (-F, 2 * H, 1, "Rodeo 360"), (2 * F, 2 * H, 2, "Double front flip 360"), (-2 * F, 2 * H, 2, "Double rodeo 360"),
                (F, 3 * H, 1, "Front flip 540"), (-F, -3 * H, 1, "Rodeo 540"), (2 * F, 3 * H, 2, "Double front flip 540"), (-2 * F, 3 * H, 2, "Double rodeo 540"),
                (6.35, 3.09, 1, "Front flip 180"), (F, 1.4, 1, "Front flip"), // the issue's 364 + 177 deg; short of a quarter turn rounds to none
            })
            {
                string got = Tricks.trickName(flip, spin, rot);
                check($"trickName {deg(flip)} / {deg(spin)}", got == want, $"{got} (want {want})");
            }
            string sf = Tricks.switchName(Tricks.trickName(F, H, 1), true);
            check("switch flip 180", sf == "Switch front flip 180", sf);
        }
    }
}
