using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The knees taking a landing, through the shipped RiderView on a held rider (the sim not stepped, its LandingShock
    /// set as Tricks.Land sets it): the dip scales with the shock as TS's land pose weight does, comes back up past rest
    /// and settles, is the same at 60 and 144 Hz, and is no kick in the air, on a falling shock, on a view's first frame or
    /// across a gear change; the hips stay over the deck.
    /// </summary>
    public sealed class LandingAbsorbTests
    {
        const float Dt = 1 / 60f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View()
        {
            var root = new GameObject("landing check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        static Rider Held()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 8; r.Speed = 8;
            return r;
        }

        /// <summary>a landing of `shock` after 0.5 s; the deepest dip and the highest rebound (m), and the dip at `T` s after it</summary>
        (float dip, float rebound, float end) Land(double shock, float T = 1.2f, float dt = Dt, double soak = 0, int ago = 0)
        {
            var r = Held();
            var view = View();
            int before = Mathf.RoundToInt(0.5f / dt), after = Mathf.RoundToInt(T / dt);
            for (int i = 0; i < before; i++) view.Update(r, dt, false, false);
            r.LandingShock = shock; r.LandingSoak = soak; r.LandStep = r.Steps - ago;
            float dip = 0, up = 0;
            for (int i = 0; i < after; i++)
            {
                view.Update(r, dt, false, false);
                dip = Mathf.Min(dip, view.KneeDip);
                up = Mathf.Max(up, view.KneeDip);
            }
            return (dip, up, view.KneeDip);
        }

        [Test]
        public void DipScalesWithImpact()
        {
            var a = Land(0.2);
            var b = Land(0.4);
            TestContext.WriteLine($"dip at 0.2: {a.dip:F3} m, at 0.4: {b.dip:F3} m");
            Assert.Less(a.dip, -0.02f, "a landing dips the hips");
            Assert.AreEqual(2, b.dip / a.dip, 0.05, "twice the shock, twice the dip (under TS's weight's saturation)");
            // TS's land pose is all in from a shock of 2/3: a sketchy 0.6 floor dips near the full dip
            var sketchy = Land(0.6);
            var full = Land(1);
            Assert.AreEqual(0.9, sketchy.dip / full.dip, 0.03);
            Assert.That(full.dip, Is.InRange(-0.28f, -0.2f), "a full landing dips about TS's land pose's 0.25 m");
        }

        [Test]
        public void ASoakedHardLandingSinksDeeperThanItsSofterJolt()
        {
            var stiff = Land(0.7);
            var soaked = Land(0.35, soak: 1);
            TestContext.WriteLine($"dip straight-legged {stiff.dip:F3} m, soaked {soaked.dip:F3} m");
            Assert.Less(soaked.dip, stiff.dip - 0.02f, "half the jolt, a deeper sink");
            Assert.Less(Mathf.Abs(soaked.end), 0.02f, "and back up");
            Assert.AreEqual(Land(0.25).dip, Land(0.25, soak: 1, ago: 60).dip, 1e-4f, "a graze half a second later is not the landing he soaked");
        }

        [Test]
        public void Recovers()
        {
            var o = Land(0.5);
            Assert.Greater(o.rebound, 0.02f * -o.dip, "the hips come back up past rest (slightly underdamped)");
            Assert.Less(o.rebound, 0.3f * -o.dip, "only a little past rest");
            Assert.Less(Mathf.Abs(o.end), 0.01f, "settled by 1.2 s");
        }

        [Test]
        public void SameAt60And144Hz()
        {
            var a = Land(0.5, 0.75f, 1 / 60f);
            var b = Land(0.5, 0.75f, 1 / 144f);
            Assert.AreEqual(a.end, b.end, 2e-3f);
        }

        [Test]
        public void NoKickInTheAir()
        {
            var r = Held();
            var view = View();
            for (int i = 0; i < 30; i++) view.Update(r, Dt, false, false);
            r.OnGround = false; r.Z += 1;
            r.LandingShock = 0.3; // a ramp launch sets it in the air (Collision.cs)
            for (int i = 0; i < 20; i++) view.Update(r, Dt, false, false);
            Assert.AreEqual(0, view.KneeDip, 1e-6f);
        }

        [Test]
        public void FallAndFirstFrameAreNoKick()
        {
            var r = Held();
            r.LandingShock = 0.5;
            var view = View();
            for (int i = 0; i < 10; i++) view.Update(r, Dt, false, false);
            Assert.AreEqual(0, view.KneeDip, 1e-6f, "a view's first frame is no landing");
            r.LandingShock = 0; // a reset or Rewind
            for (int i = 0; i < 10; i++) view.Update(r, Dt, false, false);
            Assert.AreEqual(0, view.KneeDip, 1e-6f, "a falling shock is no landing");
        }

        [Test]
        public void GearChangeResets()
        {
            var r = Held();
            var view = View();
            for (int i = 0; i < 30; i++) view.Update(r, Dt, false, false);
            r.LandingShock = 0.6;
            for (int i = 0; i < 5; i++) view.Update(r, Dt, false, false);
            Assert.Less(view.KneeDip, -0.05f);
            r.Discipline = Discipline.Ski;
            view.Update(r, Dt, false, false);
            Assert.AreEqual(0, view.KneeDip, 1e-6f);
        }

        [Test]
        public void DipNeverBelowTheDeckFloor()
        {
            var r = Held();
            var view = View();
            for (int i = 0; i < 30; i++) view.Update(r, Dt, false, false);
            r.LandingShock = 1;
            for (int i = 0; i < 30; i++)
            {
                view.Update(r, Dt, false, false);
                // the hip joint stays HIP_CLEAR (0.2 m) over the deck top (0.022 m) under it
                float hips = view.Rig.board.InverseTransformPoint(view.Rig[B.Hips].position).y;
                Assert.GreaterOrEqual(hips, 0.2f + 0.022f - 0.005f, $"frame {i}");
            }
        }
    }
}
