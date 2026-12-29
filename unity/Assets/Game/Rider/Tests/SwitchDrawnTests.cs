using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// Riding switch as drawn (TS tools/switchcheck.mjs, FEAT-139), regular and goofy: a 180 lands the rider switch with the
    /// board and body turned round and no pop (the drawn yaw never steps more than the spin itself), the toe side across
    /// the heading flipped, the head looking along the travel; steering right turns right on the edge the stance puts
    /// under the heels (regular) or toes (goofy); a second 180 rides back. The sim rides TS's 15 degree groomed plane and
    /// the view poses every frame at the render pose. The trick names and SWITCH on the HUD are FakieCheckTests and
    /// HudTests; a ghost riding switch is TrialWorldGhostTests.
    /// </summary>
    public sealed class SwitchDrawnTests
    {
        const double Dt = 1 / 60.0;
        const double Deg = 15;
        /// <summary>the most the drawn yaw may step in a frame through a 180 (TS: the spin itself steps about 8 degrees)</summary>
        const double NoPop = 12 * Math.PI / 180;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>one frame as switchcheck records it</summary>
        struct Drawn
        {
            /// <summary>the drawn board's yaw (rad, from north clockwise) and its toe side against the heading's right (+ right)</summary>
            public double Yaw, Toe;
            /// <summary>where the head looks (flat) against the travel: + ahead, - back up the hill</summary>
            public double Look;
            public bool Switch, OnGround;
            public double Crashed, Travel, PhysRoll, Spin;
        }

        RiderView View()
        {
            var root = new GameObject("switch check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        static Rider OnThePlane(double v, bool goofy)
        {
            var ground = new PlaneGround(Deg);
            var r = new Rider(ground, null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Goofy = goofy;
            r.Vy = v;
            r.Z = ground.groundHeight(r.X, r.Y);
            r.Vz = -Math.Tan(Deg * Math.PI / 180) * v;
            return r;
        }

        static List<Drawn> Ride(Rider r, RiderView view, int n, double steer = 0, bool soaks = false)
        {
            var input = new Sim.Input { Steer = steer, Squat = soaks };
            var drawn = new List<Drawn>();
            for (int i = 0; i < n; i++)
            {
                r.Update(Dt, input);
                r.ApplyRenderPose();
                view.Update(r, (float)Dt, false, false);
                r.RestoreSimPose();
                var f = view.Group.forward;
                var toe = view.Group.right;
                double hx = Math.Sin(r.Heading), hy = Math.Cos(r.Heading);
                var g = view.Rig[B.Head].rotation * Vector3.forward;
                double gl = Math.Sqrt(g.x * g.x + g.z * g.z), sp = Math.Sqrt(r.Vx * r.Vx + r.Vy * r.Vy);
                drawn.Add(new Drawn
                {
                    Yaw = Math.Atan2(f.x, f.z),
                    Toe = toe.x * hy - toe.z * hx,
                    Look = (g.x * r.Vx + g.z * r.Vy) / ((gl > 0 ? gl : 1) * (sp > 0 ? sp : 1)),
                    Switch = r.Switch, OnGround = r.OnGround, Crashed = r.Crashed,
                    Travel = Math.Atan2(r.Vx, r.Vy), PhysRoll = view.PhysRoll, Spin = r.Spin,
                });
            }
            return drawn;
        }

        /// <summary>the largest step of the drawn yaw between frames (rad)</summary>
        static double MaxStep(List<Drawn> s)
        {
            double m = 0;
            for (int i = 1; i < s.Count; i++) m = Math.Max(m, Math.Abs(RiderMath.Wrap(s[i].Yaw - s[i - 1].Yaw)));
            return m;
        }

        /// <summary>
        /// switchcheck's 180, wound up as FakieCheckTests does: popped into the air, the steer held until the board has turned half round, then on until
        /// landed and half a second more
        /// </summary>
        static List<Drawn> Spin180(Rider r, RiderView view, double steer)
        {
            r.OnGround = false; r.Vz = 9; r.Z += 0.1; r.AirTime = 0; r.Spin = 0; r.Flip = 0; r.FlipRate = 0;
            r.SpinCharge = steer; // wound up on the snow before the take-off: the air spin turns only as far as the coil
            var a = Ride(r, view, 1, steer);
            for (int k = 0; k < 240 && Math.Abs(a[a.Count - 1].Spin) < Math.PI - 0.03; k++) a.AddRange(Ride(r, view, 1, steer));
            for (int k = 0; k < 600 && !a[a.Count - 1].OnGround; k++) a.AddRange(Ride(r, view, 1, soaks: true)); // a 4 m drop
            a.AddRange(Ride(r, view, 30));
            return a;
        }

        [TestCase(false, TestName = "regular: a 180 rides away switch, drawn turned round with no pop, and back")]
        [TestCase(true, TestName = "goofy: a 180 rides away switch, drawn turned round with no pop, and back")]
        public void RidesSwitchAsDrawn(bool goofy)
        {
            var r = OnThePlane(12, goofy);
            var view = View();
            var s = Ride(r, view, 20);
            var last = s[s.Count - 1];
            Assert.That(last.Look, Is.GreaterThan(0.3), "looks ahead riding the normal stance");
            Assert.That(last.Switch, Is.False);
            Assert.That(Math.Sign(last.Toe), Is.EqualTo(goofy ? -1 : 1), $"the toe side as the stance has it ({last.Toe:F2})");

            double before = last.Yaw;
            s = Spin180(r, view, 1);
            last = s[s.Count - 1];
            string at = $"crashed {last.Crashed:F2}, switch {last.Switch}, on the snow {last.OnGround}";
            Assert.That(last.OnGround && last.Crashed <= 0, $"the 180 lands clean: {at}");
            Assert.That(last.Switch, $"rides away switch: {at}");
            double turned = Math.Abs(RiderMath.Wrap(last.Yaw - before));
            Assert.That(Math.Abs(turned - Math.PI), Is.LessThan(0.6), "drawn turned round, tail leading");
            Assert.That(MaxStep(s), Is.LessThan(NoPop), "no turn-round pop (the drawn yaw's largest step, rad)");
            Assert.That(Math.Sign(last.Toe), Is.EqualTo(goofy ? 1 : -1), $"the toe side flipped across the heading ({last.Toe:F2})");

            s = Ride(r, view, 120);
            Assert.That(s[s.Count - 1].Look, Is.GreaterThan(0.3), "looks ahead riding switch, not back up the hill");
            Assert.That(s.All(x => x.Switch), "stays switch on its own (2 s)");
            Assert.That(MaxStep(s), Is.LessThan(0.05), "drawn steady riding switch (rad)");

            var t = Ride(r, view, 40, 1);
            double right = RiderMath.Wrap(t[t.Count - 1].Travel - t[0].Travel);
            Assert.That(right, Is.GreaterThan(0.15), "steer right turns right riding switch (rad)");
            Assert.That(Math.Sign(t[30].PhysRoll), Is.EqualTo(goofy ? 1 : -1), $"on the {(goofy ? "toe" : "heel")} edge as drawn");
            s = Ride(r, view, 60);
            Assert.That(s[s.Count - 1].Switch && s[s.Count - 1].Crashed <= 0, "still switch before the second jump");

            s = Spin180(r, view, -1);
            last = s[s.Count - 1];
            Assert.That(!last.Switch && last.Crashed <= 0,
                $"a second 180 back to the normal stance: crashed {last.Crashed:F2}, switch {last.Switch}");
            Assert.That(last.Look, Is.GreaterThan(0.3), "looks ahead again back in the normal stance");
            Assert.That(MaxStep(s), Is.LessThan(NoPop), "no pop on the way back (rad)");
            Assert.That(Math.Sign(last.Toe), Is.EqualTo(goofy ? -1 : 1), "the toe side back as the stance has it");
            view.Destroy();
        }
    }
}
