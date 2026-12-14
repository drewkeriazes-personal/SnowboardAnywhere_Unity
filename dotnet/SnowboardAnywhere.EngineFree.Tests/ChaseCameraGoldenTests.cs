using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Cameras.EditorTools;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// <see cref="ChaseCamera"/> over the camera golden's ride gives, bit for bit, the pose the Unity rig recorded
    /// (fixtures/camera/rig-golden.txt, from CameraGolden.Record). The rider's fields come from the recording and the
    /// script's ground is arithmetic only, so only the camera's own math is under test.
    /// </summary>
    public sealed class ChaseCameraGoldenTests
    {
        [Test]
        public void TheCoreReproducesTheRecordedPoses()
        {
            string path = Path.Combine(Repo.Root, CameraGoldenRide.Fixture);
            if (!File.Exists(path))
                Assert.Fail($"no {CameraGoldenRide.Fixture}: record it in Unity with CameraGolden.Record (its summary has the command)");
            var (frames, tape) = CameraGoldenRide.Read(File.ReadAllText(path));
            Assert.AreEqual(CameraGoldenRide.Frames, frames.Count, "frames");
            WorldFrame.SetOrigin(0, 0, 0);
            var ride = new CameraGoldenRide();
            var subject = new GoldenSubject(ride);
            int drawn = 0;
            var cam = new ChaseCamera(subject, () => drawn < tape.Length
                ? tape[drawn++]
                : throw new InvalidOperationException("the camera drew more random values than the tape holds"));
            float fov = 70; // CameraRig's starting field of view
            foreach (var f in frames)
            {
                int i = f.Frame;
                ride.Frame = i;
                var s = CameraGoldenRide.At(i);
                subject.Step = s;
                if (s.Snap)
                {
                    CameraGoldenRide.SetSnap(subject.Rider, f.Snap);
                    cam.Snap(fov);
                }
                if (s.SetMode is CameraMode m) cam.Mode = m;
                (cam.BaseFov, cam.SpeedFov, cam.CamShake, cam.FpShake) = (s.BaseFov, s.SpeedFov, s.CamShake, s.FpShake);
                if (s.Kick > 0) cam.Kick = s.Kick;
                CameraGoldenRide.SetRider(subject.Rider, f.Rider);
                var pose = cam.Update(CameraGoldenRide.Dt, s.Input, fov);
                Assert.AreEqual(f.Pose.Aim, pose.Aim, $"frame {i} aim");
                var want = CameraGoldenRide.PoseFloats(f.Pose);
                var got = CameraGoldenRide.PoseFloats(pose);
                for (int k = 0; k < want.Length; k++)
                {
                    Assert.AreEqual(GoldenHex.Of(want[k]), GoldenHex.Of(got[k]),
                        $"frame {i} {PoseNames[k]}: want {want[k]:R}, got {got[k]:R}");
                }
                fov = pose.Fov;
                var t = f.Transform;
                cam.Keys(s.Input, new Float3(t[0], t[1], t[2]), new Float3(t[7], t[8], t[9]));
                Assert.AreEqual(f.Mode, cam.Mode, $"frame {i} mode");
                Assert.AreEqual(f.Home, cam.Home, $"frame {i} home");
            }
        }

        static readonly string[] PoseNames =
        {
            "position.x", "position.y", "position.z", "target.x", "target.y", "target.z",
            "euler.x", "euler.y", "euler.z", "shake.x", "shake.y", "shake.roll", "fov",
        };

        /// <summary>the golden's ride as the core reads it: the script's world, the recorded rider, the eye at its head</summary>
        sealed class GoldenSubject : ICameraSubject
        {
            readonly CameraGoldenRide _ride;
            public GoldenStep Step;

            public GoldenSubject(CameraGoldenRide ride)
            {
                _ride = ride;
                Rider = CameraGoldenRide.NewRider();
            }

            public Rider Rider { get; }
            public bool Tuck => Step.Tuck;
            public bool OnLift => Step.OnLift;
            public bool LiftAirborne => Step.LiftAirborne;

            public bool Eye(out Float3 eye)
            {
                var (x, y, z) = CameraGoldenRide.EyeAt(Rider);
                eye = Step.HasEye ? WorldFrame.Point(x, y, z) : default;
                return Step.HasEye;
            }

            public double GroundHeight(double x, double y) => _ride.GroundHeight(x, y);
            public double BumpAt(double x, double y) => _ride.BumpAt(x, y);
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) =>
                _ride.Absorb(x, y, out z, out vz, out weight);
        }
    }
}
