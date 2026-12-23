using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="ChaseCamera"/> over whole hits in a halfpipe: he stays in frame and the view never whips round</summary>
    public sealed class PipeCameraTests
    {
        const float Dt = 1 / 60f;
        const double Deg = Math.PI / 180, Pitch = 18;

        /// <summary>a superpipe on a plane falling north, its rider put on it, and the ground the camera keeps above</summary>
        sealed class PipeRider : ICameraSubject
        {
            readonly PlaneGround _hill = new PlaneGround(Pitch);
            readonly PipeSnow _snow;
            public readonly PipeShape Pipe;

            public PipeRider(double u, double yaw, double speed)
            {
                Pipe = PipeShape.Build(PipeSpec.Superpipe, 0, 0, _hill.groundHeight(0, 0), 0, Pitch);
                _snow = new PipeSnow(Pipe, (x, y) => _hill.groundHeight(x, y));
                Rider = new Rider(_hill, null) { Pipes = new[] { Pipe } };
                var c = Pipe.At(u);
                var f = Pipe.FrameAt(c);
                Pipe.Point(5, c.Across, c.Height, out double x, out double y, out double z);
                Rider.Reset(x, y, f.ToMap(yaw));
                Rider.Z = z;
                f.Velocity(Math.Sin(yaw) * speed, Math.Cos(yaw) * speed, out Rider.Vx, out Rider.Vy, out Rider.Vz);
                Rider.Speed = speed;
            }

            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift => false;
            public bool LiftAirborne => false;
            public bool Eye(out Float3 eye) { eye = default; return false; }
            public double GroundHeight(double x, double y) => _hill.groundHeight(x, y) + _snow.Offset(x, y, out _, out _);
            public double BumpAt(double x, double y) => 0;
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) { z = vz = weight = 0; return false; }
            public Float3 TurnAboutUp(float degrees, Float3 v) => EngineFree.Tests.TurnAboutUp.Of(degrees, v);
        }

        /// <summary>the worst of a ride, after its first second: him off the middle of the view, and the view's turn (degrees, degrees a second)</summary>
        sealed class Film
        {
            public double Up, Across, Turn, Nod, Near = double.PositiveInfinity, High;
            /// <summary>the view off straight down the pipe</summary>
            public double Off;
            public int Frames;
        }

        static double Angle(double a) => Math.Abs(RiderMath.Wrap(a)) / Deg;

        static Film Shoot(PipeRider p, CameraMode mode, double seconds, Func<double> steer)
        {
            var cam = new ChaseCamera(p, () => 0.5f) { Mode = mode };
            cam.Snap(70);
            var film = new Film();
            var r = p.Rider;
            float fov = 70;
            double yaw = 0, pitch = 0;
            for (double t = 0; t < seconds; t += Dt)
            {
                r.Update(Dt, new Sim.Input { Steer = steer() });
                var at = PipeRide.Around(r, out _, out double over);
                if (at == null) break;
                var pose = cam.Update(Dt, default, fov);
                fov = pose.Fov;
                double nowYaw, nowPitch;
                if (pose.Aim == CameraAim.Euler) { nowYaw = pose.Euler.Y * Deg; nowPitch = -pose.Euler.X * Deg; }
                else (nowYaw, nowPitch) = Way(pose.Target - pose.Position);
                Assert.That(double.IsFinite(nowYaw + nowPitch + pose.Position.Y), "a real view");
                if (t > 1)
                {
                    film.Turn = Math.Max(film.Turn, Angle(nowYaw - yaw) / Dt);
                    film.Off = Math.Max(film.Off, Angle(nowYaw - p.Pipe.Heading));
                    film.Nod = Math.Max(film.Nod, Angle(nowPitch - pitch) / Dt);
                    var him = WorldFrame.Point(r.X, r.Y, r.Z + 0.8) - pose.Position;
                    var (hy, hp) = Way(him);
                    film.Across = Math.Max(film.Across, Angle(hy - nowYaw));
                    film.Up = Math.Max(film.Up, Angle(hp - nowPitch));
                    film.Near = Math.Min(film.Near, him.Magnitude);
                    film.High = Math.Max(film.High, r.OnGround ? 0 : over);
                    film.Frames++;
                }
                (yaw, pitch) = (nowYaw, nowPitch);
            }
            return film;
        }

        static (double yaw, double pitch) Way(Float3 v) => (Math.Atan2(v.X, v.Z), Math.Atan2(v.Y, Math.Sqrt((double)v.X * v.X + (double)v.Z * v.Z)));

        static Film Run(CameraMode mode, double line, double speed)
        {
            var p = new PipeRider(0, line * Deg, speed);
            var pilot = new PipePilot(line);
            var film = Shoot(p, mode, 14, () => pilot.Steer(p.Rider));
            TestContext.WriteLine($"{mode}, {line} deg at {speed} m/s: him at most {film.Across:F0} deg across and {film.Up:F0} up or down off the middle, "
                + $"{film.Near:F1} m at the nearest, up to {film.High:F1} m over the snow; the view turns at most {film.Turn:F0} deg/s and nods {film.Nod:F0}; {film.Frames} frames");
            return film;
        }

        [Test]
        public void TheChaseViewKeepsHimInFrameAndNeverWhipsRound(
            [Values(CameraMode.chase, CameraMode.close, CameraMode.far)] CameraMode mode, [Values(70, 80)] double line, [Values(15, 17)] double speed)
        {
            var film = Run(mode, line, speed);
            Assert.That(film.Frames, Is.GreaterThan(400), "several hits");
            Assert.That(film.High, Is.GreaterThan(2), "in the air too");
            Assert.That(film.Up, Is.LessThan(25), "in the frame: half of 68 deg is 34");
            Assert.That(film.Across, Is.LessThan(30), "half of the width is 50");
            Assert.That(film.Turn, Is.LessThan(100), "he crosses the pipe in a second and a half, the view turns with him");
            Assert.That(film.Nod, Is.LessThan(30));
        }

        [Test]
        public void FirstPersonTurnsAndNodsGently([Values(70, 80)] double line)
        {
            var film = Run(CameraMode.fp, line, 15);
            Assert.That(film.Turn, Is.LessThan(130));
            Assert.That(film.Nod, Is.LessThan(80));
        }

        [TestCase(CameraMode.chase)]
        [TestCase(CameraMode.fp)]
        public void StraightUpAndDownKeepsTheView(CameraMode mode)
        {
            var p = new PipeRider(0, 90 * Deg, 15);
            var film = Shoot(p, mode, 6, () => 0);
            Assert.That(film.Frames, Is.GreaterThan(200));
            Assert.That(film.Turn, Is.LessThan(130));
        }

        [Test]
        public void ACrashInThePipeKeepsItsView()
        {
            var p = new PipeRider(0, 80 * Deg, 14);
            double t = 0;
            var film = Shoot(p, CameraMode.chase, 5, () =>
            {
                t += Dt;
                if (t > 1 && t < 1 + 1.5 * Dt) p.Rider.Crash(1.3);
                return 0;
            });
            TestContext.WriteLine($"the view turns at most {film.Turn:F0} deg/s, {film.Off:F0} deg off straight down the pipe");
            Assert.That(film.Turn, Is.LessThan(90), "the body slides wall to wall, the view does not");
            Assert.That(film.Off, Is.LessThan(30), "still down the pipe, a part of the way to a wall at most");
        }
    }
}
