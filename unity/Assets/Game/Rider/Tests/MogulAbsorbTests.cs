using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The legs and the chase camera soaking up mogul bumps: mogulcheck's three camera lines (TS game/tools/mogulcheck.mjs,
    /// the leg lines are the sim tests' BumpAbsorbTests), the rider view posing the absorb, and the driver handing it to the
    /// cameras.
    /// </summary>
    public sealed class MogulAbsorbTests
    {
        const float Dt = 1 / 60f;
        static float OriginZ => (float)Game.World.WorldFrame.Origin.z;
        readonly List<Object> made = new List<Object>();

        /// <summary>mogulcheck's camera numbers are TS's, on TS's field</summary>
        [SetUp]
        public void TsField() => Moguls.Shape = MogulShape.Ported;

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
            Moguls.Shape = MogulShape.Default;
        }

        /// <summary>a sim rider on a bump plane as the cameras' target, with the absorb or without</summary>
        sealed class BumpTarget : ICameraTarget
        {
            readonly BumpPlane plane;
            public BumpAbsorb Absorber;
            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift => false;
            public bool LiftAirborne => false;

            public BumpTarget(BumpPlane p)
            {
                plane = p;
                Rider = new Rider(p, null);
                Rider.Reset(0, 0, Math.PI, 1);
            }

            public bool Eye(out Vector3 eye)
            {
                eye = default;
                return false;
            }

            public double GroundHeight(double x, double y) => plane.TerrainHeight(x, y);
            public double BumpAt(double x, double y) => plane.BumpAt(x, y);

            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                bool on = Absorber != null && Absorber.Current(x, y);
                z = on ? Absorber.Z : 0; vz = on ? Absorber.Vz : 0; weight = on ? Absorber.Weight : 0;
                return on;
            }
        }

        /// <summary>
        /// mogulcheck's rideView: 12 s at 60 Hz, straight or weaving, the absorb updated at the render pose as the ride scene
        /// draws the rider, the chase camera following it (or not); the camera's peak yaw rate after 3 s (deg/s)
        /// </summary>
        float CameraYawPeak(double deg, double amp, double steer, bool absorb)
        {
            var p = new BumpPlane(deg, amp);
            var target = new BumpTarget(p);
            var ab = new BumpAbsorb();
            target.Absorber = absorb ? ab : null;
            var go = new GameObject("camera", typeof(Camera));
            made.Add(go);
            var rig = new CameraRig(go.GetComponent<Camera>(), target);
            var r = target.Rider;
            var input = new Sim.Input();
            float peak = 0, last = float.NaN;
            for (double t = 0; t < 12; t += 1 / 60.0)
            {
                input.Steer = steer * Math.Sign(Math.Sin(t * 1.5));
                r.Update(1 / 60.0, input);
                if (r.Crashed > 0) break;
                r.ApplyRenderPose();
                ab.Update(p, r, 1 / 60.0);
                r.RestoreSimPose();
                rig.Frame(Dt, default);
                if (t < 3) continue;
                var f = rig.camera.transform.forward;
                float yaw = Mathf.Atan2(f.x, f.z);
                if (!float.IsNaN(last)) peak = Mathf.Max(peak, Mathf.Abs(Mathf.DeltaAngle(last * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg)) / Dt);
                last = yaw;
            }
            return peak;
        }

        // TS at 46b55af (node tools/mogulcheck.mjs): peak yaw rate with and without the absorb, and on a smooth plane, deg/s
        [TestCase(16, 0.61, 0, 10, 42, TestName = "16 deg bump run: the chase camera turns at most half as hard as without the absorb")]
        [TestCase(25, 0.7, 0, 31, 112, TestName = "25 deg bump run: the chase camera turns at most half as hard as without the absorb")]
        public void ChaseCameraSoaksUpTheBumps(double deg, double amp, double steer, double tsOn, double tsOff)
        {
            float on = CameraYawPeak(deg, amp, steer, true), off = CameraYawPeak(deg, amp, steer, false);
            Debug.Log($"peak {on:F0} vs {off:F0} deg/s without the absorb (TS {tsOn} vs {tsOff})");
            Assert.LessOrEqual(on, 0.5f * off + 1, $"peak {on:F0} vs {off:F0} deg/s without the absorb");
        }

        [Test]
        public void WeavingTheChaseCameraTurnsAboutAsHardAsOnASmoothPlane()
        {
            float on = CameraYawPeak(16, 0.61, 0.25, true), off = CameraYawPeak(16, 0.61, 0.25, false);
            float smooth = CameraYawPeak(16, 0, 0.25, true);
            Debug.Log($"peak {on:F0} vs {off:F0} deg/s without the absorb, {smooth:F0} on a smooth plane (TS 32 vs 44, 32)");
            Assert.LessOrEqual(on, 1.25f * smooth + 1, $"peak {on:F0}, {smooth:F0} on a smooth plane");
        }

        RiderView View(Transform parent)
        {
            var view = new RiderView(parent);
            made.Add(view.Group.gameObject);
            return view;
        }

        static float Jolt(List<float> a)
        {
            float s = 0;
            for (int i = 2; i < a.Count; i++) s += Mathf.Abs(a[i] - 2 * a[i - 1] + a[i - 2]) / (Dt * Dt);
            return s / Mathf.Max(1, a.Count - 2);
        }

        [Test]
        public void TheViewPosesTheAbsorb()
        {
            // groomed: nothing set down in loose snow (that is PowderSetDownTests'), so the board's height is the absorb's
            var p = new BumpPlane(16, 0.61) { Groomed = 1 };
            var r = new Rider(p, null);
            r.Reset(0, 0, Math.PI, 1);
            var root = new GameObject("views");
            made.Add(root);
            RiderView soaked = View(root.transform), rigid = View(root.transform);
            soaked.Bumps = p;
            var input = new Sim.Input();
            List<float> soakedHips = new List<float>(), rigidHips = new List<float>();
            for (int i = 0; i < 12 * 60; i++)
            {
                r.Update(Dt, input);
                soaked.Update(r, Dt, false, false);
                rigid.Update(r, Dt, false, false);
                Assert.AreEqual(r.Z + soaked.Absorb.BoardOff, soaked.Group.position.y + OriginZ, 1e-3,
                    "the board drawn on the drawn bumps");
                Assert.AreEqual((float)r.Z, rigid.Group.position.y + OriginZ, 1e-3, "no bumps: at the sim's height");
                if (i < 3 * 60) continue;
                soakedHips.Add(soaked.Rig[RiderRig.B.Hips].position.y);
                rigidHips.Add(rigid.Rig[RiderRig.B.Hips].position.y);
            }
            float on = Jolt(soakedHips), off = Jolt(rigidHips);
            Debug.Log($"hips jolts {on:F1} vs {off:F1} m/s2 without the absorb");
            Assert.Less(on, 0.5f * off, "the posed hips soak up the bumps");
        }

        [Test]
        public void AStanceChangeRestartsTheAbsorb()
        {
            var p = new BumpPlane(16, 0.61);
            var r = new Rider(p, null);
            r.Reset(0, 0, Math.PI, 1);
            var root = new GameObject("view");
            made.Add(root);
            var view = View(root.transform);
            view.Bumps = p;
            var input = new Sim.Input();
            for (int i = 0; i < 6 * 60; i++) { r.Update(Dt, input); view.Update(r, Dt, false, false); }
            Assert.Greater(view.Absorb.Weight, 0.9, "on the field");
            r.Update(Dt, input);
            r.Goofy = !r.Goofy;
            view.Update(r, Dt, false, false);
            var fresh = new BumpAbsorb();
            fresh.Update(p, r, Dt);
            Assert.AreEqual(fresh.Weight, view.Absorb.Weight, 1e-12, "the rebuilt rig's absorb starts over");
        }

        [Test]
        public void OnFootTheAbsorbWaits()
        {
            // groomed: nothing set down in loose snow (that is PowderSetDownTests'), so the board's height is the absorb's
            var p = new BumpPlane(16, 0.61) { Groomed = 1 };
            var r = new Rider(p, null);
            r.Reset(0, 0, Math.PI, 1);
            var root = new GameObject("view");
            made.Add(root);
            var view = View(root.transform);
            view.Bumps = p;
            var input = new Sim.Input();
            for (int i = 0; i < 6 * 60; i++) { r.Update(Dt, input); view.Update(r, Dt, false, false); }
            double weight = view.Absorb.Weight;
            r.IsOnFoot = true;
            r.X += 0.5;
            view.Update(r, Dt, false, false);
            Assert.False(view.Absorb.Current(r.X, r.Y), "not updated on foot: the camera reads the rider");
            Assert.AreEqual(weight, view.Absorb.Weight, "left as it was");
            Assert.AreEqual((float)r.Z, view.Group.position.y + OriginZ, 1e-3, "the board at the sim's height");
            r.IsOnFoot = false;
            view.Update(r, Dt, false, false);
            Assert.True(view.Absorb.Current(r.X, r.Y), "back on the board it runs again");
        }

        [Test]
        public void TheDriverHandsTheCamerasTheCurrentAbsorb()
        {
            var go = new GameObject("driver");
            go.SetActive(false);
            made.Add(go);
            var driver = go.AddComponent<RideDriver>();
            Assert.False(driver.Absorb(0, 0, out _, out _, out _), "no rider body");
            var p = new BumpPlane(16, 0.61);
            var r = new Rider(p, null);
            r.Reset(0, 0, Math.PI, 1);
            var ab = new BumpAbsorb();
            for (int i = 0; i < 6 * 60; i++) { r.Update(Dt, new Sim.Input()); ab.Update(p, r, Dt); }
            driver.BumpAbsorb = ab;
            Assert.True(driver.Absorb(r.X, r.Y, out double z, out double vz, out double w));
            Assert.AreEqual(ab.Z, z); Assert.AreEqual(ab.Vz, vz); Assert.AreEqual(ab.Weight, w);
            Assert.False(driver.Absorb(r.X + 1, r.Y, out _, out _, out _), "last frame's absorb");
        }
    }
}
