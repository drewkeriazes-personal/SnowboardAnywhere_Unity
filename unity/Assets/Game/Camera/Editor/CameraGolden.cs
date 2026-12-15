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
    /// SnowboardAnywhere.Game.Cameras.EditorTools.CameraGolden.Record -logFile -</c>. <see cref="RecordTurns"/> (the same
    /// command with <c>CameraGolden.RecordTurns</c>) records the turn tape dotnet replays it with.
    /// </summary>
    public static class CameraGolden
    {
        public static void Record()
        {
            var frames = Ride();
            UnityEngine.Random.InitState(CameraGoldenRide.RandomSeed);
            var tape = new float[CameraGoldenRide.TapeLength];
            for (int i = 0; i < tape.Length; i++) tape[i] = UnityEngine.Random.value;
            string path = Repo(CameraGoldenRide.Fixture);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, CameraGoldenRide.Write(frames, tape, "CameraGolden.Record, Unity " + Application.unityVersion));
            Debug.Log($"CameraGolden: {frames.Count} frames into {Path.GetFullPath(path)}");
        }

        /// <summary>
        /// The orbit turns <see cref="ChaseCamera"/> asks Unity for over the golden's replay, as AngleAxis answers them,
        /// into <see cref="CameraGoldenReplay.TurnFixture"/>. Refuses while the core is off the golden: a tape from a
        /// replay that has left the recording would hold turns the rig never made.
        /// </summary>
        public static void RecordTurns()
        {
            var turns = Replay((f, pose, cam) =>
            {
                string off = CameraGoldenReplay.Difference(f, pose, cam);
                if (off != null) throw new System.InvalidOperationException("the core is off the camera golden: " + off);
            });
            string path = Repo(CameraGoldenReplay.TurnFixture);
            File.WriteAllText(path, CameraGoldenReplay.WriteTurns(turns, "CameraGolden.RecordTurns, Unity " + Application.unityVersion));
            Debug.Log($"CameraGolden: {turns.Count} turns into {Path.GetFullPath(path)}");
        }

        /// <summary>the golden replayed through the core with Unity's own turns; the turns it asked for</summary>
        public static List<GoldenTurn> Replay(System.Action<GoldenFrame, CameraPose, ChaseCamera> check)
        {
            var (frames, tape) = CameraGoldenRide.Read(File.ReadAllText(Repo(CameraGoldenRide.Fixture)));
            var turns = new List<GoldenTurn>();
            CameraGoldenReplay.Run(frames, tape, (deg, v) =>
            {
                var turned = Float3Unity.TurnAboutUp(deg, v);
                turns.Add(new GoldenTurn { Degrees = deg, V = v, Turned = turned });
                return turned;
            }, check);
            return turns;
        }

        /// <summary>a path from the repo root</summary>
        public static string Repo(string name) => Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", name);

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
