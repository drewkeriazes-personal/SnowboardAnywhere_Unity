using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="ChaseCamera"/>'s edges that the golden ride does not pin by name</summary>
    public sealed class ChaseCameraTests
    {
        const float Dt = 1 / 60f;

        /// <summary>a rider riding TS's 15 degree plane; the ground can go missing or throw</summary>
        sealed class Plane : ICameraSubject
        {
            public readonly PlaneGround Ground = new PlaneGround(15);
            public bool NoGround, Throws;

            public Plane()
            {
                Rider = new Rider(Ground, null);
                Rider.Reset(0, 0, 0);
            }

            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift => false;
            public bool LiftAirborne => false;

            public bool Eye(out Float3 eye)
            {
                eye = default;
                return false;
            }

            public double GroundHeight(double x, double y) =>
                Throws ? throw new InvalidOperationException("ground") : NoGround ? double.NaN : Ground.groundHeight(x, y);

            public double BumpAt(double x, double y) => 0;

            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                z = vz = weight = 0;
                return false;
            }

            public Func<float, Float3, Float3> Turned = EngineFree.Tests.TurnAboutUp.Of;
            public Float3 TurnAboutUp(float degrees, Float3 v) => Turned(degrees, v);
        }

        static ChaseCamera Riding(Plane p, int frames, out CameraPose pose, float fov = 70)
        {
            var cam = new ChaseCamera(p, () => 0.5f);
            cam.Snap(fov);
            pose = default;
            var input = new Sim.Input();
            for (int i = 0; i < frames; i++)
            {
                p.Rider.Update(Dt, input);
                pose = cam.Update(Dt, default, fov);
                fov = pose.Fov;
            }
            return cam;
        }

        [Test]
        public void TheFovEasesFromWhatTheCameraHasNow()
        {
            var p = new Plane();
            var cam = Riding(p, 120, out var settled);
            Assert.AreEqual(68, settled.Fov, 0.5, "settled on the base fov");
            // something else (the trackside camera, the monster) set the camera's fov to 15 between frames
            p.Rider.Update(Dt, new Sim.Input());
            var next = cam.Update(Dt, default, 15);
            Assert.AreEqual(15 + (68 - 15) * Math.Min(1, Dt * 4), next.Fov, 1e-4, "eases from 15, not from its last pose");
        }

        [Test]
        public void ARiderPosedForTheFrameIsPutBackEvenWhenTheFrameThrows()
        {
            var p = new Plane();
            Riding(p, 30, out _);
            var cam = new ChaseCamera(p, () => 0.5f);
            p.Rider.Update(Dt * 0.5, new Sim.Input()); // half a step: the render pose differs from the sim's
            double x = p.Rider.X, y = p.Rider.Y, z = p.Rider.Z, h = p.Rider.Heading;
            p.Throws = true;
            Assert.Throws<InvalidOperationException>(() => cam.Update(Dt, default, 70));
            Assert.AreEqual((x, y, z, h), (p.Rider.X, p.Rider.Y, p.Rider.Z, p.Rider.Heading), "back at the sim pose");
        }

        [TestCase(CameraMode.chase)]
        [TestCase(CameraMode.cine)]
        [TestCase(CameraMode.fp)]
        [TestCase(CameraMode.free)]
        public void NoGroundUnderThePackNeverPutsANaNInThePose(CameraMode mode)
        {
            var p = new Plane();
            var cam = Riding(p, 60, out _);
            cam.Mode = mode;
            p.NoGround = true;
            var input = new Sim.Input();
            CameraPose pose = default;
            for (int i = 0; i < 60; i++)
            {
                p.Rider.Update(Dt, input);
                pose = cam.Update(Dt, default, 70);
            }
            foreach (float v in new[] { pose.Position.X, pose.Position.Y, pose.Position.Z, pose.Target.X, pose.Target.Y, pose.Fov })
                Assert.False(float.IsNaN(v), $"{mode}: {pose.Position} {pose.Target}");
        }

        [Test]
        public void CyclingOntoFreeFlyStartsItAtTheCameraAndKeepsHome()
        {
            var cam = new ChaseCamera(new Plane(), () => 0.5f) { Mode = CameraMode.helmet, Home = CameraMode.helmet };
            var at = new Float3(1, 2, 3);
            cam.Keys(new CameraInput { cycle = true }, at, new Float3(0, 0, 1));
            Assert.AreEqual(CameraMode.free, cam.Mode);
            Assert.AreEqual(CameraMode.helmet, cam.Home, "free fly is never home");
            var pose = cam.Update(Dt, default, 70);
            Assert.AreEqual(at, pose.Position, "starts where the camera was");
            Assert.AreEqual(new Float3(1, 2, 4), pose.Target, "looking along the camera's forward");
            cam.Keys(new CameraInput { cycle = true, fly = true }, at, new Float3(0, 0, 1));
            Assert.AreEqual(CameraMode.chase, cam.Home, "C cycled off free fly onto chase, which becomes home");
            Assert.AreEqual(CameraMode.free, cam.Mode, "then ` on the same frame flew again");
        }

        [Test]
        public void TheKickDrawsThreeRandomValuesAFrameUntilItDiesAway()
        {
            int drawn = 0;
            var p = new Plane();
            var cam = new ChaseCamera(p, () => { drawn++; return 0.5f; }) { Kick = 1 };
            cam.Snap(70);
            cam.Update(Dt, default, 70);
            Assert.AreEqual(3, drawn, "x, y, z");
            for (int i = 0; i < 120; i++) cam.Update(Dt, default, 70);
            int settled = drawn;
            cam.Update(Dt, default, 70);
            Assert.AreEqual(settled, drawn, "none once the kick is under 0.001");
        }

        [Test]
        public void UnityMathKeepsMathfsNaNRules()
        {
            Assert.AreEqual(1f, UnityMath.Min(float.NaN, 1), "Mathf.Min(NaN, 1)");
            Assert.IsNaN(UnityMath.Min(1, float.NaN));
            Assert.AreEqual(1f, UnityMath.Max(float.NaN, 1));
            Assert.IsNaN(UnityMath.Clamp(float.NaN, 0, 1), "NaN passes Mathf.Clamp");
            Assert.AreEqual(0.0174532924f, UnityMath.Deg2Rad);
        }

        [Test]
        public void TheFreeLookOrbitTurnsThroughTheHost()
        {
            var p = new Plane();
            var cam = Riding(p, 120, out _);
            int asked = 0;
            p.Turned = (deg, v) => { asked++; return EngineFree.Tests.TurnAboutUp.Of(deg, v); };
            for (int i = 0; i < 30; i++)
            {
                p.Rider.Update(Dt, new Sim.Input());
                cam.Update(Dt, new CameraInput { looking = true, lookDx = 20 }, 68);
            }
            Assert.AreEqual(30, asked, "one turn a frame, from the host");
        }

        [Test]
        public void Float3NormalizedIsZeroUnderUnitysEpsilon()
        {
            Assert.AreEqual(new Float3(0, 0, 0), new Float3(0.000005f, 0, 0).Normalized);
            Assert.AreEqual(new Float3(1, 0, 0), new Float3(0.00002f, 0, 0).Normalized);
            Assert.AreEqual(new Float3(3, -1, 7), Float3.LerpUnclamped(new Float3(1, 1, 1), new Float3(2, 0, 4), 2));
        }
    }
}
