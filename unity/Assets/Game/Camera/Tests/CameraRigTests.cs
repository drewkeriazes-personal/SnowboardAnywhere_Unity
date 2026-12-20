using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Tests
{
    /// <summary>FEAT-448 (U-59): each camera on a rider riding TS's 15 degree test plane, against what the TS checks ask of it</summary>
    public sealed class CameraRigTests
    {
        const float DT = 1 / 60f;
        GameObject go;
        PlaneTarget target;
        CameraRig rig;

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("camera", typeof(Camera));
            target = new PlaneTarget();
            rig = new CameraRig(go.GetComponent<Camera>(), target);
            rig.Snap();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        Vector3 Travel()
        {
            var r = target.Rider;
            return new Vector3((float)r.Vx, 0, (float)r.Vy).normalized;
        }

        Vector3 RiderPos => WorldFrame.ToUnity(target.Rider.X, target.Rider.Y, target.Rider.Z);

        float GroundUnder(Vector3 p)
        {
            var (x, y, _) = WorldFrame.ToPack(p);
            return (float)target.GroundHeight(x, y);
        }

        /// <summary>ride and run the camera for `frames`; the lowest the camera got over the snow under it</summary>
        float Ride(int frames, CameraInput input = default)
        {
            float low = float.MaxValue;
            for (int i = 0; i < frames; i++)
            {
                target.Tick(DT);
                rig.Frame(DT, input);
                var p = rig.camera.transform.position;
                low = Mathf.Min(low, p.y - GroundUnder(p));
            }
            return low;
        }

        /// <summary>the view against the travel direction, flat: 1 ahead, -1 behind (TS glancecheck `along`)</summary>
        float Along()
        {
            var f = rig.camera.transform.forward;
            return Vector3.Dot(new Vector3(f.x, 0, f.z).normalized, Travel());
        }

        [Test]
        public void CCyclesEveryCameraInTsOrder()
        {
            var seen = new System.Collections.Generic.List<CameraMode>();
            for (int i = 0; i < 7; i++)
            {
                rig.Frame(DT, new CameraInput { cycle = true });
                seen.Add(rig.mode);
            }
            CollectionAssert.AreEqual(new[] { CameraMode.close, CameraMode.far, CameraMode.cine, CameraMode.fp, CameraMode.helmet, CameraMode.free, CameraMode.chase }, seen);
        }

        [Test]
        public void FreeFlyTogglesBackToTheCameraLastPicked()
        {
            rig.Frame(DT, new CameraInput { cycle = true }); // close
            rig.Frame(DT, new CameraInput { fly = true });
            Assert.AreEqual(CameraMode.free, rig.mode);
            Assert.IsTrue(rig.Detached);
            rig.Frame(DT, new CameraInput { fly = true });
            Assert.AreEqual(CameraMode.close, rig.mode);
        }

        [TestCase(CameraMode.chase, 4.5f, 3.6f)]
        [TestCase(CameraMode.close, 3.2f, 1.6f)]
        [TestCase(CameraMode.far, 11f, 1.2f)]
        [TestCase(CameraMode.cine, 11f, 1.2f)]
        public void ThirdPersonFollowsBehindAndAboveTheSnow(CameraMode mode, float dist, float clear)
        {
            rig.mode = mode;
            float low = Ride(300);
            var cam = rig.camera.transform.position;
            Assert.Greater(target.Rider.Speed, 8, "the rider is up to speed");
            Assert.GreaterOrEqual(low, 0.8f - 1e-3f, "never under 0.8 m over the snow");
            var off = RiderPos - cam;
            Assert.Greater(Vector3.Dot(new Vector3(off.x, 0, off.z), Travel()), dist * 0.5f, "behind the rider");
            Assert.GreaterOrEqual(cam.y - GroundUnder(cam), clear - 0.05f, "at least its clearance over the snow");
            Assert.Greater(Along(), mode == CameraMode.cine ? 0.5f : 0.8f, "looks ahead");
            Assert.AreEqual(mode == CameraMode.cine ? 46 : 68, rig.camera.fieldOfView, 0.5f, "no speed FOV by default");
        }

        [Test]
        public void TheCloseKnobMovesTheCloseCamera()
        {
            rig.mode = CameraMode.close;
            Ride(300);
            float over = rig.camera.transform.position.y - RiderPos.y;
            rig.closeView = Framing.Parse("height=4", ChaseCamera.Close);
            Ride(120);
            Assert.Greater(rig.camera.transform.position.y - RiderPos.y, over + 1, "the knob's height on the camera");
        }

        [Test]
        public void TheNearPlaneFollowsTheMode()
        {
            Ride(10);
            Assert.AreEqual(EyeCamera.Near, rig.camera.nearClipPlane, "chase");
            // C through every camera; free fly and back from it go through the same frame
            for (int i = 0; i < 7; i++)
            {
                Ride(1, new CameraInput { cycle = true });
                Ride(1);
                Assert.AreEqual(rig.FirstPerson ? CameraRig.FirstPersonNear : EyeCamera.Near, rig.camera.nearClipPlane, $"{rig.mode}");
            }
            rig.mode = rig.home = CameraMode.fp;
            Ride(1);
            Ride(1, new CameraInput { fly = true });
            Ride(1);
            Assert.AreEqual(CameraMode.free, rig.mode);
            Assert.AreEqual(EyeCamera.Near, rig.camera.nearClipPlane, "free fly from first person");
            Ride(1, new CameraInput { fly = true });
            Ride(1);
            Assert.AreEqual(CameraRig.FirstPersonNear, rig.camera.nearClipPlane, "back in first person");
            rig.mode = CameraMode.chase;
            rig.Snap();
            Assert.AreEqual(EyeCamera.Near, rig.camera.nearClipPlane, "a restart's snap behind the rider");
        }

        [TestCase(CameraMode.fp, 98)]
        [TestCase(CameraMode.helmet, 108)]
        public void FirstPersonRidesOnTheHead(CameraMode mode, float fov)
        {
            rig.mode = mode;
            Ride(300);
            var cam = rig.camera.transform.position;
            float up = cam.y - RiderPos.y;
            Assert.That(up, Is.InRange(1.3f, 2.0f), "about head height over the board");
            Assert.Less(Vector3.Distance(new Vector3(cam.x, 0, cam.z), new Vector3(RiderPos.x, 0, RiderPos.z)), 0.6f, "over the rider");
            Assert.Greater(Along(), 0.95f, "looks along the travel");
            Assert.AreEqual(fov, rig.camera.fieldOfView, 0.5f);
        }

        [TestCase(CameraMode.chase)]
        [TestCase(CameraMode.close)]
        [TestCase(CameraMode.far)]
        [TestCase(CameraMode.cine)]
        [TestCase(CameraMode.fp)]
        [TestCase(CameraMode.helmet)]
        public void GLooksBehindAndLettingGoLooksAhead(CameraMode mode)
        {
            rig.mode = mode;
            Ride(240);
            Ride(72, new CameraInput { glance = true });
            Assert.Less(Along(), -0.7f, "turned round");
            if (rig.FirstPerson) Assert.Greater(-rig.camera.transform.eulerAngles.x + (rig.camera.transform.eulerAngles.x > 180 ? 360 : 0), 3, "looks up the hill behind");
            Ride(90);
            Assert.Greater(Along(), mode == CameraMode.cine ? 0.5f : 0.8f, "looks ahead again");
        }

        [Test]
        public void SpeedFovWidensTheChaseView()
        {
            rig.speedFov = true;
            target.Tuck = true;
            Ride(300);
            float want = 68 + Mathf.Min(22, (float)target.Rider.Speed * 0.6f) + 4;
            Assert.Greater(want, 78, "fast enough to tell");
            Assert.AreEqual(want, rig.camera.fieldOfView, 1.0f);
        }

        [Test]
        public void FreeLookOrbitsTheChaseCameraAndEasesBack()
        {
            Ride(240);
            // held with the mouse moved right: the camera swings round the rider and looks at them
            for (int i = 0; i < 60; i++) Ride(1, new CameraInput { looking = true, lookDx = 10 });
            Assert.Less(Along(), 0.5f, "swung off the travel line");
            Ride(120);
            Assert.Greater(Along(), 0.8f, "eased back behind");
        }

        [Test]
        public void FreeFlyMovesAlongTheViewAndStaysOverTheSnow()
        {
            Ride(60);
            rig.EnterFree();
            var p0 = rig.camera.transform.position;
            var f0 = rig.camera.transform.forward;
            Ride(60, new CameraInput { flyForward = 1, flyRise = 1 });
            var d = rig.camera.transform.position - p0;
            Assert.AreEqual(60, Vector3.Dot(d - Vector3.up * 60, f0), 1, "60 m/s along the view");
            Assert.AreEqual(60 + 60 * f0.y, d.y, 1, "and 60 m/s up");
            Ride(600, new CameraInput { flyRise = -1, flyFast = true });
            var p = rig.camera.transform.position;
            Assert.AreEqual(GroundUnder(p) + 1.5f, p.y, 0.01f, "stops 1.5 m over the snow");
        }
    }
}
