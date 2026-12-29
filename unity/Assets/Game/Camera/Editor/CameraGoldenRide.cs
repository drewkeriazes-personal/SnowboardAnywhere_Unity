using System;
using System.Collections.Generic;
using System.Text;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    /// <summary>what the script does to the camera on one frame, before its <c>Frame</c></summary>
    public struct GoldenStep
    {
        public CameraInput Input;
        public bool Snap, Tuck, OnLift, LiftAirborne, HasEye, SpeedFov, CamShake;
        /// <summary>the mode set from outside (as RideCamera and the replay do), or null</summary>
        public CameraMode? SetMode;
        public float BaseFov, FpShake;
        /// <summary>a footfall kick set this frame (0: none)</summary>
        public float Kick;
    }

    /// <summary>one recorded frame: the rider as the camera read it, the rig's state after it, and the camera</summary>
    public sealed class GoldenFrame
    {
        public int Frame;
        public CameraMode Mode, Home;
        /// <summary><see cref="CameraGoldenRide.RiderFields"/> at the render pose</summary>
        public double[] Rider;
        /// <summary>X, Y, Z, Heading at the sim pose when the frame snapped (null when it did not)</summary>
        public double[] Snap;
        public CameraPose Pose;
        /// <summary>what Unity left on the camera: position, rotation (x, y, z, w), forward, fov</summary>
        public float[] Transform;
    }

    /// <summary>
    /// The scripted ride the camera golden is recorded on (Unity, <c>CameraGolden.Record</c>) and replayed on (dotnet,
    /// <c>ChaseCameraGoldenTests</c>). It visits every camera and branch the rig has. Its ground, bumps, absorb and eye
    /// use only +, - and *, so no platform's libm is in what the camera reads; the rider's sim fields come from the
    /// recording, not from stepping the sim again.
    /// </summary>
    public sealed class CameraGoldenRide
    {
        public const int Frames = 1100;
        public const float Dt = 1 / 60f;
        public const int RandomSeed = 726;
        /// <summary>random values the tape holds: three per frame covers a kick on every frame</summary>
        public const int TapeLength = 3 * Frames;
        public const string Fixture = "fixtures/camera/rig-golden.txt";
        /// <summary>tan 15 degrees as a literal, the slope of the rider's test plane</summary>
        const double Slope = 0.2679491924311227;
        const int NoGroundFrom = 660, NoGroundTo = 690, MogulsFrom = 600, MogulsTo = 660;

        /// <summary>the frame the world answers for (the camera's ground goes missing, the moguls come and go)</summary>
        public int Frame { get; set; }

        /// <summary>trees beside the fall line, so the chase cameras pull in past them</summary>
        public static Collider Trees()
        {
            var c = new Collider();
            for (int i = 1; i <= 12; i++) c.add(i % 2 == 0 ? 2.5 : -2.0, 20 + i * 30, 0.35, -1e4, 1e4);
            return c;
        }

        /// <summary>the rider on TS's 15 degree test plane among <see cref="Trees"/></summary>
        public static Rider NewRider()
        {
            // the camera is under test, on a ride recorded before landings were charged for their angle
            var r = new Rider(new PlaneGround(15), Trees()) { LandKnobs = LandTune.Off };
            r.Reset(3, 5, 0);
            return r;
        }

        /// <summary>the rider's inputs on frame i (Unity steps the sim with them while recording)</summary>
        public static void RiderInput(int i, Sim.Input input)
        {
            input.Steer = i >= 120 && i < 540 ? ((i / 80) % 2 == 0 ? 0.6 : -0.6) : 0;
            input.Tuck = i >= 560 && i < 600 || i >= 900 && i < 940;
            input.JumpHeld = i >= 500 && i < 530 || i >= 820 && i < 850;
            input.JumpReleased = i == 530 || i == 850;
            input.Brake = i >= 1060 && i < 1100;
        }

        public static GoldenStep At(int i)
        {
            var s = new GoldenStep
            {
                Snap = i == 0 || i == 1030,
                BaseFov = 68,
                CamShake = i >= 120,
                SpeedFov = i >= 540,
                FpShake = i >= 900 ? 0.5f : 0.2f,
                Tuck = i >= 560 && i < 600 || i >= 900 && i < 940,
                OnLift = i >= 690 && i < 750 || i >= 880 && i < 900,
                LiftAirborne = i >= 690 && i < 750,
                HasEye = i >= 800 && i < 960,
                Kick = i == 540 || i == 570 ? 1 : 0,
            };
            if (i == 240) s.SetMode = CameraMode.close;
            if (i == 300) s.SetMode = CameraMode.far;
            if (i == 360) s.SetMode = CameraMode.cine;
            if (i == 420 || i == 1030) s.SetMode = CameraMode.chase;
            if (i == 750) s.SetMode = CameraMode.fp;
            if (i == 900) s.SetMode = CameraMode.helmet;
            s.Input = Keys(i);
            return s;
        }

        static CameraInput Keys(int i)
        {
            var k = new CameraInput
            {
                glance = i >= 420 && i < 480 || i >= 840 && i < 870,
                looking = i >= 480 && i < 520 || i >= 720 && i < 736 || i >= 880 && i < 900,
                cycle = i >= 960 && i < 967 || i == 1029,
                fly = i == 967 || i == 1028 || i == 1029,
                flyFast = i >= 1000 && i < 1010,
                flyForward = i >= 968 && i < 1000 ? 1 : 0,
                flySide = i >= 980 && i < 990 ? -1 : 0,
                flyRise = i >= 968 && i < 980 ? 1 : i >= 1000 && i < 1028 ? -1 : 0,
            };
            if (k.looking || i >= 968 && i < 1028)
            {
                k.lookDx = i % 3 == 0 ? 10 : 4;
                k.lookDy = i % 4 == 0 ? -6 : 3;
            }
            return k;
        }

        /// <summary>the drawn snow the camera keeps above; none for a while, as off the edge of a pack</summary>
        public double GroundHeight(double x, double y) =>
            Frame >= NoGroundFrom && Frame < NoGroundTo ? double.NaN : -Slope * y;

        public double BumpAt(double x, double y)
        {
            if (Frame < MogulsFrom || Frame >= MogulsTo) return 0;
            double u = x * 0.25 - Math.Floor(x * 0.25), v = y * 0.25 - Math.Floor(y * 0.25);
            return 0.6 * (u - 0.5) * (v - 0.5);
        }

        public bool Absorb(double x, double y, out double z, out double vz, out double weight)
        {
            bool on = Frame >= MogulsFrom && Frame < MogulsTo;
            weight = on ? Math.Min(1, (Frame - MogulsFrom) / 30.0) : 0;
            z = on ? -Slope * y - 0.05 : 0;
            vz = on ? -1.25 : 0;
            return on;
        }

        /// <summary>the posed head in pack metres (the rig takes it in Unity space through WorldFrame)</summary>
        public static (double x, double y, double z) EyeAt(Rider r) => (r.X + 0.05, r.Y - 0.1, r.Z + 1.55);

        // ---------------------------------------------------------------- the rider as the camera reads it

        /// <summary>every rider field the camera reads, at whatever pose the rider is in</summary>
        public static double[] RiderFields(Rider r) => new[]
        {
            r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.Heading, r.Speed, r.Edge, r.LandingShock, r.JumpCharge, r.Chop,
            r.Normal[0], r.Normal[1], r.Normal[2], r.Surface.Groomed, r.Surface.Rock, r.Surface.Scree,
            r.Snow.jolt, r.Snow.powder, r.Snow.ice, r.OnGround ? 1 : 0, r.IsOnFoot ? 1 : 0,
        };

        /// <summary>put <see cref="RiderFields"/> back on a rider</summary>
        public static void SetRider(Rider r, double[] f)
        {
            (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.Heading, r.Speed) = (f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7]);
            (r.Edge, r.LandingShock, r.JumpCharge, r.Chop) = (f[8], f[9], f[10], f[11]);
            (r.Normal[0], r.Normal[1], r.Normal[2]) = (f[12], f[13], f[14]);
            (r.Surface.Groomed, r.Surface.Rock, r.Surface.Scree) = (f[15], f[16], f[17]);
            (r.Snow.jolt, r.Snow.powder, r.Snow.ice) = (f[18], f[19], f[20]);
            (r.OnGround, r.IsOnFoot) = (f[21] != 0, f[22] != 0);
        }

        /// <summary>the sim pose a snap reads</summary>
        public static double[] SnapFields(Rider r) => new[] { r.X, r.Y, r.Z, r.Heading };

        public static void SetSnap(Rider r, double[] f) => (r.X, r.Y, r.Z, r.Heading) = (f[0], f[1], f[2], f[3]);

        // ---------------------------------------------------------------- the fixture text

        /// <summary>
        /// One line per frame: <c>F frame mode home | rider doubles | snap doubles or - | aim pose floats | transform
        /// floats</c>, then <c>R</c> and the random tape. Every number is its bit pattern (<see cref="GoldenHex"/>).
        /// </summary>
        public static string Write(IEnumerable<GoldenFrame> frames, IEnumerable<float> tape, string source)
        {
            var sb = new StringBuilder();
            sb.Append("# camera golden: ").Append(source).Append('\n');
            foreach (var f in frames)
            {
                sb.Append("F ").Append(f.Frame).Append(' ').Append((int)f.Mode).Append(' ').Append((int)f.Home).Append(" |");
                foreach (var d in f.Rider) sb.Append(' ').Append(GoldenHex.Of(d));
                sb.Append(" |");
                if (f.Snap == null) sb.Append(" -");
                else foreach (var d in f.Snap) sb.Append(' ').Append(GoldenHex.Of(d));
                sb.Append(" | ").Append((int)f.Pose.Aim);
                foreach (var v in PoseFloats(f.Pose)) sb.Append(' ').Append(GoldenHex.Of(v));
                sb.Append(" |");
                foreach (var v in f.Transform) sb.Append(' ').Append(GoldenHex.Of(v));
                sb.Append('\n');
            }
            sb.Append('R');
            foreach (var v in tape) sb.Append(' ').Append(GoldenHex.Of(v));
            return sb.Append('\n').ToString();
        }

        public static (List<GoldenFrame> frames, float[] tape) Read(string text)
        {
            var frames = new List<GoldenFrame>();
            float[] tape = Array.Empty<float>();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("R")) tape = Array.ConvertAll(Tokens(line.Substring(1)), GoldenHex.Float);
                if (!line.StartsWith("F ")) continue;
                var part = line.Substring(2).Split('|');
                var head = Tokens(part[0]);
                var snap = Tokens(part[2]);
                var aim = Tokens(part[3]);
                frames.Add(new GoldenFrame
                {
                    Frame = int.Parse(head[0]), Mode = (CameraMode)int.Parse(head[1]), Home = (CameraMode)int.Parse(head[2]),
                    Rider = Array.ConvertAll(Tokens(part[1]), GoldenHex.Double),
                    Snap = snap[0] == "-" ? null : Array.ConvertAll(snap, GoldenHex.Double),
                    Pose = Pose((CameraAim)int.Parse(aim[0]), Array.ConvertAll(aim, GoldenHex.Float)),
                    Transform = Array.ConvertAll(Tokens(part[4]), GoldenHex.Float),
                });
            }
            return (frames, tape);
        }

        static string[] Tokens(string s) => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        public static float[] PoseFloats(CameraPose p) => new[]
        {
            p.Position.X, p.Position.Y, p.Position.Z, p.Target.X, p.Target.Y, p.Target.Z,
            p.Euler.X, p.Euler.Y, p.Euler.Z, p.ShakeX, p.ShakeY, p.ShakeRoll, p.Fov,
        };

        /// <summary>the pose from its line's tokens; <paramref name="v"/>[0] is the aim's own token</summary>
        static CameraPose Pose(CameraAim aim, float[] v) => new CameraPose
        {
            Aim = aim, Position = new Float3(v[1], v[2], v[3]), Target = new Float3(v[4], v[5], v[6]),
            Euler = new Float3(v[7], v[8], v[9]), ShakeX = v[10], ShakeY = v[11], ShakeRoll = v[12], Fov = v[13],
        };
    }
}
