using System;
using System.Collections.Generic;
using System.Text;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    /// <summary>one orbit turn the camera asked its host for, and the host's answer</summary>
    public struct GoldenTurn
    {
        public float Degrees;
        public Float3 V, Turned;
    }

    /// <summary>
    /// The camera golden replayed through <see cref="ChaseCamera"/>: the recorded rider, the script's world, the random
    /// tape, and the host's orbit turns. Unity answers the turns with AngleAxis, which is native and takes its sine and
    /// cosine from the platform's C runtime; dotnet (on Linux in CI) cannot give those bits, so it answers from the turn
    /// tape Unity recorded over this same replay (<see cref="TurnFixture"/>, CameraGolden.RecordTurns).
    /// </summary>
    public static class CameraGoldenReplay
    {
        public const string TurnFixture = "fixtures/camera/rig-turns.txt";

        static readonly string[] PoseNames =
        {
            "position.x", "position.y", "position.z", "target.x", "target.y", "target.z",
            "euler.x", "euler.y", "euler.z", "shake.x", "shake.y", "shake.roll", "fov",
        };

        /// <summary>
        /// Every frame of <paramref name="frames"/> through a fresh camera; <paramref name="check"/> sees each frame's
        /// pose after the frame's keys.
        /// </summary>
        public static void Run(List<GoldenFrame> frames, float[] tape, Func<float, Float3, Float3> turn,
            Action<GoldenFrame, CameraPose, ChaseCamera> check)
        {
            WorldFrame.SetOrigin(0, 0, 0);
            var subject = new Subject(new CameraGoldenRide(), turn);
            int drawn = 0;
            var cam = new ChaseCamera(subject, () => drawn < tape.Length
                ? tape[drawn++]
                : throw new InvalidOperationException("the camera drew more random values than the tape holds"));
            float fov = 70; // CameraRig's starting field of view
            foreach (var f in frames)
            {
                int i = f.Frame;
                subject.Ride.Frame = i;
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
                fov = pose.Fov;
                var t = f.Transform;
                cam.Keys(s.Input, new Float3(t[0], t[1], t[2]), new Float3(t[7], t[8], t[9]));
                check(f, pose, cam);
            }
        }

        /// <summary>where the replayed frame leaves the recorded one, bit for bit, or null where it does not</summary>
        public static string Difference(GoldenFrame f, CameraPose pose, ChaseCamera cam)
        {
            if (pose.Aim != f.Pose.Aim) return $"frame {f.Frame} aim: want {f.Pose.Aim}, got {pose.Aim}";
            var want = CameraGoldenRide.PoseFloats(f.Pose);
            var got = CameraGoldenRide.PoseFloats(pose);
            for (int k = 0; k < want.Length; k++)
            {
                string w = GoldenHex.Of(want[k]), g = GoldenHex.Of(got[k]);
                if (w != g) return $"frame {f.Frame} {PoseNames[k]}: want {want[k]:R} ({w}), got {got[k]:R} ({g})";
            }
            if (cam.Mode != f.Mode) return $"frame {f.Frame} mode: want {f.Mode}, got {cam.Mode}";
            if (cam.Home != f.Home) return $"frame {f.Frame} home: want {f.Home}, got {cam.Home}";
            return null;
        }

        /// <summary>one line per turn: <c>T degrees v.x v.y v.z turned.x turned.y turned.z</c>, as bit patterns</summary>
        public static string WriteTurns(IEnumerable<GoldenTurn> turns, string source)
        {
            var sb = new StringBuilder();
            sb.Append("# camera turns: ").Append(source).Append('\n');
            foreach (var t in turns)
            {
                sb.Append('T');
                foreach (var v in new[] { t.Degrees, t.V.X, t.V.Y, t.V.Z, t.Turned.X, t.Turned.Y, t.Turned.Z })
                    sb.Append(' ').Append(GoldenHex.Of(v));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static List<GoldenTurn> ReadTurns(string text)
        {
            var turns = new List<GoldenTurn>();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim(); // a Windows checkout ends each line with \r
                if (!line.StartsWith("T ")) continue;
                var v = Array.ConvertAll(line.Substring(2).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), GoldenHex.Float);
                turns.Add(new GoldenTurn { Degrees = v[0], V = new Float3(v[1], v[2], v[3]), Turned = new Float3(v[4], v[5], v[6]) });
            }
            return turns;
        }

        /// <summary>the golden's ride as the core reads it: the script's world, the recorded rider, the eye at its head</summary>
        sealed class Subject : ICameraSubject
        {
            readonly Func<float, Float3, Float3> _turn;
            public readonly CameraGoldenRide Ride;
            public GoldenStep Step;

            public Subject(CameraGoldenRide ride, Func<float, Float3, Float3> turn)
            {
                Ride = ride;
                _turn = turn;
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

            public double GroundHeight(double x, double y) => Ride.GroundHeight(x, y);
            public double BumpAt(double x, double y) => Ride.BumpAt(x, y);
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) =>
                Ride.Absorb(x, y, out z, out vz, out weight);
            public Float3 TurnAboutUp(float degrees, Float3 v) => _turn(degrees, v);
        }
    }
}
