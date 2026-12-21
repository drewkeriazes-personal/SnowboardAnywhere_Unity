using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Look behind on synth (TS tools/glancecheck.mjs): the rider rides the fall line at speed and, in each camera with
    /// Widen view with speed off and on, holds look behind for 1.2 s and lets go. First person and the helmet cam look back
    /// up the hill above level with the run above in the top of the frame; the chase cameras sit on the downhill side with
    /// the rider low in the frame and the centre of the view on the run well above the rider; letting go looks ahead again,
    /// and the swing is an ease, never a cut. The production <see cref="ChaseCamera"/> runs frame by frame as CameraRig.Frame
    /// drives it; the native LookAt and Euler are applied here with the same maths.
    /// </summary>
    public sealed class GlanceCheckTests
    {
        const float Dt = 1 / 60f;
        static readonly Vector3 WorldUp = Vector3.UnitY;

        RideSession _session;
        double _x, _y, _z, _vx, _vy, _vz, _heading;

        /// <summary>the ride as the camera reads it, with a head where the posed rider's would be</summary>
        sealed class Riding : ICameraSubject
        {
            /// <summary>the eye over the board (m), about the posed head's height standing</summary>
            const double HeadHeight = 1.6;
            readonly RideSession _s;

            public Riding(RideSession s) => _s = s;

            public Rider Rider => _s.Rider;
            public bool Tuck => false;
            public bool OnLift => false;
            public bool LiftAirborne => false;

            public bool Eye(out Float3 eye)
            {
                eye = WorldFrame.Point(Rider.X, Rider.Y, Rider.Z + HeadHeight);
                return true;
            }

            public double GroundHeight(double x, double y) => _s.Ground.groundHeight(x, y);
            public double BumpAt(double x, double y) => 0;

            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                z = vz = weight = 0;
                return false;
            }

            public Float3 TurnAboutUp(float degrees, Float3 v) => EngineFree.Tests.TurnAboutUp.Of(degrees, v);
        }

        /// <summary>the last frame of a run, as glancecheck's ride() reports it</summary>
        struct Frame
        {
            /// <summary>the view's pitch (rad, + up) and its flat direction against the travel (+ ahead, - back)</summary>
            public double Pitch, Along;
            /// <summary>the largest turn of the view in one frame (rad)</summary>
            public double MaxTurn;
            /// <summary>where the rider's chest sits in the frame (NDC y, -1 the bottom)</summary>
            public double RiderY;
            /// <summary>flat metres from the rider to where the centre of the view meets the snow (Infinity: sky)</summary>
            public double Centre;
            /// <summary>a ray 80 % of the way to the top of the frame clears the snow for 150 m</summary>
            public bool TopClear;
            public double Speed, Crashed;

            public override string ToString() =>
                $"pitch {Pitch * 180 / Math.PI:F1} deg, view to travel {Along:F2}, speed {Speed:F1}, crashed {Crashed:F2}";
        }

        [OneTimeSetUp]
        public void RideToSpeed()
        {
            var reader = PackReader.Load(Repo.PackDir("synth"));
            reader.Fine.LoadAll(); // the 300 m rays never read a tile that is still decoding, so two runs match
            _session = new RideSession(new PackStream(reader, e => Assert.Fail(e)));
            var meta = reader.Meta;
            _session.Place(meta.StartX, meta.StartY, meta.StartHeading, true);
            var input = new Sim.Input();
            var r = _session.Rider;
            for (int i = 0; i < 60; i++) _session.Tick(Dt, input);
            for (int i = 0; i < 20 && r.Speed < 10; i++)
                for (int k = 0; k < 30; k++) _session.Tick(Dt, input);
            Assert.That(r.Speed, Is.GreaterThanOrEqualTo(10), "riding the fall line at speed before the cameras");
            Assert.That(r.Crashed, Is.LessThanOrEqualTo(0));
            (_x, _y, _z, _vx, _vy, _vz, _heading) = (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.Heading);
        }

        static IEnumerable<TestCaseData> Cameras()
        {
            foreach (bool speedFov in new[] { false, true })
                foreach (var mode in new[]
                    { CameraMode.fp, CameraMode.helmet, CameraMode.chase, CameraMode.close, CameraMode.far, CameraMode.cine })
                {
                    var c = new TestCaseData(mode, speedFov).SetName($"Look behind in {mode}{(speedFov ? " (widen with speed)" : "")}");
                    // the close framing's higher clear keeps the camera over the rider, so it aims at the snow 12 m back
                    yield return mode == CameraMode.close && !speedFov ? c.Ignore("BUG-282 (#750)") : c;
                }
        }

        [TestCaseSource(nameof(Cameras))]
        public void LooksBehindAndBack(CameraMode mode, bool speedFov)
        {
            // each camera starts from the same spot and speed, so the run does not flatten out by the last one
            var r = _session.Rider;
            r.X = _x; r.Y = _y; r.Z = _z; r.Vx = _vx; r.Vy = _vy; r.Vz = _vz; r.Heading = _heading;
            var cam = new ChaseCamera(new Riding(_session), () => 0.5f) { Mode = mode, SpeedFov = speedFov };
            float fov = cam.Snap(70).Fov;
            var fwd = Ride(cam, 90, false, ref fov);
            var g = Ride(cam, 72, true, ref fov);
            var back = Ride(cam, 90, false, ref fov);
            // the cinematic camera trails off to one side, so it looks ahead at an angle
            double ahead = mode == CameraMode.cine ? 0.5 : 0.8;
            Assert.Multiple(() =>
            {
                Assert.That(fwd.Along, Is.GreaterThan(ahead), $"riding, looks ahead: {fwd}");
                Assert.That(g.Along, Is.LessThan(-0.7), $"look behind turns round: {g}");
                if (cam.FirstPerson)
                {
                    Assert.That(g.Pitch, Is.GreaterThan(3 * Math.PI / 180), $"looks up the hill behind, not down into the snow: {g}");
                    Assert.That(g.TopClear, $"the run above in the top of the frame: {g}");
                }
                else
                {
                    Assert.That(g.RiderY, Is.InRange(-0.9, -0.05), $"the rider low in the frame: {g}");
                    Assert.That(g.Centre, Is.GreaterThan(15), $"the centre of the view on the run above the rider: {g}");
                }
                Assert.That(back.Along, Is.GreaterThan(ahead), $"letting go looks ahead again: {back}");
                // the swing round is a quick ease (about 28 deg in the first frame), never a cut
                Assert.That(Math.Max(g.MaxTurn, back.MaxTurn), Is.LessThan(0.6), "smooth both ways (largest turn in a frame, rad)");
            });
        }

        /// <summary><paramref name="n"/> frames straight down with look behind held or not, as CameraRig.Frame runs them</summary>
        Frame Ride(ChaseCamera cam, int n, bool glance, ref float fov)
        {
            var input = new Sim.Input();
            var keys = new CameraInput { glance = glance };
            var r = _session.Rider;
            CameraPose pose = default;
            Vector3 dir = default, up = default, prev = default;
            double maxTurn = 0;
            for (int i = 0; i < n; i++)
            {
                _session.Tick(Dt, input);
                pose = cam.Update(Dt, keys, fov);
                fov = pose.Fov;
                (dir, up) = Basis(pose);
                // the rig hands Keys the camera's pose after the frame; Keys sets look behind for the next frame
                cam.Keys(keys, pose.Position, new Float3(dir.X, dir.Y, dir.Z));
                if (i > 0) maxTurn = Math.Max(maxTurn, Math.Acos(Math.Min(1, Vector3.Dot(dir, prev))));
                prev = dir;
            }
            double sp = Geom2D.Length(r.Vx, r.Vy), ux = r.Vx / (sp > 0 ? sp : 1), uy = r.Vy / (sp > 0 ? sp : 1);
            double flat = Math.Sqrt((double)dir.X * dir.X + (double)dir.Z * dir.Z);
            double half = pose.Fov * Math.PI / 360;
            var rider = WorldFrame.Point(r.X, r.Y, r.Z + 1) - pose.Position;
            var toRider = new Vector3(rider.X, rider.Y, rider.Z);
            double depth = Vector3.Dot(toRider, dir);
            // a ray 80 % of the way to the top of the frame: the view pitched up about its flat right axis
            var lift = Vector3.Normalize(WorldUp - dir * Vector3.Dot(dir, WorldUp));
            double a = half * 0.8;
            var top = dir * (float)Math.Cos(a) + lift * (float)Math.Sin(a);
            return new Frame
            {
                Pitch = Math.Asin(dir.Y),
                Along = (dir.X * ux + dir.Z * uy) / (flat > 0 ? flat : 1),
                MaxTurn = maxTurn,
                RiderY = depth > 0 ? Vector3.Dot(toRider, up) / depth / Math.Tan(half) : double.NaN,
                Centre = Hit(pose.Position, dir),
                TopClear = Hit(pose.Position, top) > 150,
                Speed = r.Speed,
                Crashed = r.Crashed,
            };
        }

        /// <summary>flat metres from the rider to the first snow along a ray from the camera; Infinity when it clears 300 m</summary>
        double Hit(Float3 from, Vector3 d)
        {
            var r = _session.Rider;
            for (double t = 0.5; t < 300; t += 0.5)
            {
                var at = new Float3((float)(from.X + d.X * t), (float)(from.Y + d.Y * t), (float)(from.Z + d.Z * t));
                var (x, y, z) = WorldFrame.ToPack(at);
                // no ground (off the pack) is no hit, as TS's y < NaN
                if (z < _session.Ground.groundHeight(x, y)) return Geom2D.Length(x - r.X, y - r.Y);
            }
            return double.PositiveInfinity;
        }

        /// <summary>the camera's forward and up for a pose, as CameraRig applies it (LookAt with world up, or Quaternion.Euler)</summary>
        static (Vector3 forward, Vector3 up) Basis(in CameraPose p)
        {
            if (p.Aim == CameraAim.Euler)
            {
                // Quaternion.Euler(x, y, z) turns about z, then x, then y
                double x = p.Euler.X * Math.PI / 180, y = p.Euler.Y * Math.PI / 180, z = p.Euler.Z * Math.PI / 180;
                double sx = Math.Sin(x), cx = Math.Cos(x), sy = Math.Sin(y), cy = Math.Cos(y), sz = Math.Sin(z), cz = Math.Cos(z);
                return (new Vector3((float)(sy * cx), (float)-sx, (float)(cy * cx)),
                    new Vector3((float)(-sz * cy + cz * sx * sy), (float)(cz * cx), (float)(sz * sy + cz * sx * cy)));
            }
            // the chase cameras aim LookAtShaken: with Camera shake off its shake is nothing, so it is the plain LookAt
            Assert.That((p.ShakeX, p.ShakeY, p.ShakeRoll), Is.EqualTo((0f, 0f, 0f)), "no camera shake in this check");
            var f = Vector3.Normalize(new Vector3(p.Target.X - p.Position.X, p.Target.Y - p.Position.Y, p.Target.Z - p.Position.Z));
            var right = Vector3.Normalize(Vector3.Cross(WorldUp, f));
            return (f, Vector3.Cross(f, right));
        }
    }
}
