using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    /// <summary>
    /// Records the camera golden: <see cref="CameraRig"/> over <see cref="CameraGoldenRide"/>, the rider stepped by the
    /// sim, every frame's pose and transform into <see cref="CameraGoldenRide.Fixture"/>. From the repo root, Editor closed:
    /// <c>Unity.exe -batchmode -nographics -quit -projectPath unity -executeMethod
    /// SnowboardAnywhere.Game.Cameras.EditorTools.CameraGolden.Record -logFile -</c>.
    /// </summary>
    public static class CameraGolden
    {
        public static void Record()
        {
            var frames = Ride();
            UnityEngine.Random.InitState(CameraGoldenRide.RandomSeed);
            var tape = new float[CameraGoldenRide.TapeLength];
            for (int i = 0; i < tape.Length; i++) tape[i] = UnityEngine.Random.value;
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", CameraGoldenRide.Fixture);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, CameraGoldenRide.Write(frames, tape, "CameraGolden.Record, Unity " + Application.unityVersion));
            Debug.Log($"CameraGolden: {frames.Count} frames into {Path.GetFullPath(path)}");
        }

        /// <summary>the scripted ride on a fresh rig, Unity's random seeded as the tape is</summary>
        public static List<GoldenFrame> Ride()
        {
            WorldFrame.SetOrigin(0, 0, 0);
            var ride = new CameraGoldenRide();
            var target = new GoldenTarget(ride);
            var go = new GameObject("camera golden", typeof(Camera));
            var cam = go.GetComponent<Camera>();
            var rig = new CameraRig(cam, target);
            var input = new Sim.Input();
            var frames = new List<GoldenFrame>();
            UnityEngine.Random.InitState(CameraGoldenRide.RandomSeed);
            try
            {
                for (int i = 0; i < CameraGoldenRide.Frames; i++)
                {
                    ride.Frame = i;
                    var s = CameraGoldenRide.At(i);
                    CameraGoldenRide.RiderInput(i, input);
                    target.Rider.Update(CameraGoldenRide.Dt, input);
                    target.Step = s;
                    double[] snap = null;
                    if (s.Snap)
                    {
                        snap = CameraGoldenRide.SnapFields(target.Rider);
                        rig.Snap();
                    }
                    if (s.SetMode is CameraMode m) rig.mode = m;
                    (rig.baseFov, rig.speedFov, rig.camShake, rig.fpShake) = (s.BaseFov, s.SpeedFov, s.CamShake, s.FpShake);
                    if (s.Kick > 0) rig.kick = s.Kick;
                    var r = target.Rider;
                    r.ApplyRenderPose();
                    var fields = CameraGoldenRide.RiderFields(r);
                    r.RestoreSimPose();
                    rig.Frame(CameraGoldenRide.Dt, s.Input);
                    frames.Add(new GoldenFrame
                    {
                        Frame = i, Mode = rig.mode, Home = rig.home, Rider = fields, Snap = snap, Pose = rig.Pose,
                        Transform = TransformOf(cam),
                    });
                }
            }
            finally { Object.DestroyImmediate(go); }
            return frames;
        }

        /// <summary>position, rotation (x, y, z, w), forward and fov, as the golden's transform part holds them</summary>
        public static float[] TransformOf(Camera cam)
        {
            var t = cam.transform;
            Vector3 p = t.position, f = t.forward;
            var q = t.rotation;
            return new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, f.x, f.y, f.z, cam.fieldOfView };
        }

        /// <summary>the script as the rig's target</summary>
        sealed class GoldenTarget : ICameraTarget
        {
            readonly CameraGoldenRide ride;
            public GoldenStep Step;

            public GoldenTarget(CameraGoldenRide ride)
            {
                this.ride = ride;
                Rider = CameraGoldenRide.NewRider();
            }

            public Rider Rider { get; }
            public bool Tuck => Step.Tuck;
            public bool OnLift => Step.OnLift;
            public bool LiftAirborne => Step.LiftAirborne;

            public bool Eye(out Vector3 eye)
            {
                var (x, y, z) = CameraGoldenRide.EyeAt(Rider);
                eye = Step.HasEye ? WorldFrame.ToUnity(x, y, z) : default;
                return Step.HasEye;
            }

            public double GroundHeight(double x, double y) => ride.GroundHeight(x, y);
            public double BumpAt(double x, double y) => ride.BumpAt(x, y);
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) =>
                ride.Absorb(x, y, out z, out vz, out weight);
        }
    }
}
