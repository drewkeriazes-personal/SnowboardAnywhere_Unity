using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The room the third-person views keep for the gauge round the speed (<see cref="ChaseCamera.GaugeRoom"/>), measured on
    /// screen: the board's ends, the head and the horizon through the camera's pose, in pixels of a 1080p picture.
    /// </summary>
    public sealed class GaugeRoomTests
    {
        const float Dt = 1 / 60f;
        /// <summary>the picture, the gauge's top over its bottom edge, and the room the HUD asks for (px)</summary>
        const double High = 1080, ArcTop = 116, Asked = 142;
        const float Room = (float)(Asked / High);
        const double Tail = 0.78, Head = 1.7;

        sealed class Hill : ICameraSubject
        {
            public readonly PlaneGround Ground;
            public readonly double Degrees;

            /// <summary>waves this high along the hill (m), 14 m apart</summary>
            public double Rollers;

            public Hill(double degrees, ICollider trees = null)
            {
                Degrees = degrees;
                Ground = new PlaneGround(degrees);
                Rider = new Rider(Ground, trees);
                Rider.Reset(0, 0, 0);
            }

            public Rider Rider { get; }
            public bool Tuck { get; set; }
            public bool OnLift { get; set; }
            public bool LiftAirborne => OnLift;
            public bool Eye(out Float3 eye) { eye = default; return false; }
            public double GroundHeight(double x, double y) =>
                Ground.groundHeight(x, y) + Rollers * Math.Sin(y * 2 * Math.PI / 14);
            public double BumpAt(double x, double y) => 0;
            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                z = vz = weight = 0;
                return false;
            }
            public Float3 TurnAboutUp(float degrees, Float3 v) => EngineFree.Tests.TurnAboutUp.Of(degrees, v);
        }

        /// <summary>where things are in the picture: px over its bottom edge</summary>
        readonly struct Shot
        {
            public readonly double Board, Top, Horizon, RunEnd, Size, Down;

            public Shot(Hill hill, in CameraPose p)
            {
                var r = hill.Rider;
                var to = p.Target - p.Position;
                double yaw = Math.Atan2(to.X, to.Z), down = Math.Atan2(-to.Y, Math.Sqrt(to.X * to.X + to.Z * to.Z));
                double k = High / 2 / Math.Tan(p.Fov * Math.PI / 360), s = Math.Sin(down), c = Math.Cos(down);
                // the shake is the camera's own: it moves the lens up, so the picture down
                var lens = p.Position;
                double shake = p.ShakeY;
                double At(double x, double y, double z)
                {
                    var d = WorldFrame.Point(x, y, z) - lens;
                    double fwd = d.X * Math.Sin(yaw) + d.Z * Math.Cos(yaw);
                    return High / 2 + k * (fwd * s + d.Y * c - shake) / (fwd * c - d.Y * s);
                }
                double ux = Math.Sin(r.BoardYaw), uy = Math.Cos(r.BoardYaw), slope = Math.Tan(hill.Degrees * Math.PI / 180);
                double flat = 1 / Math.Sqrt(1 + slope * uy * slope * uy);
                double End(int e) => At(r.X + ux * e * Tail * flat, r.Y + uy * e * Tail * flat, r.Z - slope * uy * e * Tail * flat);
                Board = Math.Min(End(-1), End(1));
                Top = At(r.X, r.Y, r.Z + Head);
                Size = Top - At(r.X, r.Y, r.Z);
                Horizon = High / 2 + k * Math.Tan(down);
                RunEnd = High / 2 + k * Math.Tan(down - hill.Degrees * Math.PI / 180);
                Down = down * 180 / Math.PI;
            }
        }

        /// <summary>the view after 5 s straight down the hill at a steady speed</summary>
        static Shot Steady(CameraMode mode, double degrees, float fov, double speed, float room, bool speedFov = false, bool tuck = false)
        {
            var hill = new Hill(degrees) { Tuck = tuck };
            var cam = new ChaseCamera(hill, () => 0.5f) { Mode = mode, BaseFov = fov, SpeedFov = speedFov, GaugeRoom = room };
            var pose = cam.Snap(fov);
            var r = hill.Rider;
            double a = degrees * Math.PI / 180;
            for (int i = 1; i <= 300; i++)
            {
                r.Y = speed * Math.Cos(a) * i * Dt; r.Z = hill.GroundHeight(0, r.Y);
                r.Vy = speed * Math.Cos(a); r.Vz = -speed * Math.Sin(a);
                r.Speed = speed; r.OnGround = true;
                pose = cam.Update(Dt, default, pose.Fov);
            }
            return new Shot(hill, pose);
        }

        static readonly float[] Fovs = { 68, 78, 90 };
        static readonly double[] Slopes = { 0, 8, 15, 25, 35, 45 };

        [Test]
        public void TheBoardIsOverTheGaugeAtEveryFieldOfViewSpeedAndSlope(
            [Values(CameraMode.close, CameraMode.chase, CameraMode.far, CameraMode.cine)] CameraMode mode,
            [ValueSource(nameof(Fovs))] float fov, [Values] bool speedFov, [Values] bool tuck)
        {
            foreach (double slope in Slopes)
            foreach (double speed in new[] { 3.0, 8, 16, 25 })
            {
                var was = Steady(mode, slope, fov, speed, 0, speedFov, tuck);
                var now = Steady(mode, slope, fov, speed, Room, speedFov, tuck);
                string at = $"{mode} fov {fov}{(speedFov ? "+" : "")}{(tuck ? " tuck" : "")}, {slope} deg, {speed} m/s: board {was.Board:F0} -> {now.Board:F0}, "
                    + $"head {was.Top:F0} -> {now.Top:F0}, size {was.Size:F0} -> {now.Size:F0}, horizon {was.Horizon:F0} -> {now.Horizon:F0}, "
                    + $"run's end {was.RunEnd:F0} -> {now.RunEnd:F0}, down {was.Down:F1} -> {now.Down:F1}";
                TestContext.WriteLine(at);
                Assert.Greater(now.Board, ArcTop + 5, at);
                Assert.GreaterOrEqual(now.Board, was.Board - 1, at);
                if (was.Board > Asked + 1) Assert.AreEqual(was.Board, now.Board, 2, "had the room, so nothing moved: " + at);
                Assert.Greater(now.Size, was.Size * 0.8, "about as big: " + at);
                Assert.Less(now.RunEnd, High * 0.86, "all of the run ahead in the picture: " + at);
                if (was.Horizon < High) Assert.Less(now.Horizon, High, "the horizon stays in the picture: " + at);
            }
        }

        [TestCase("behind")]
        [TestCase("free look")]
        [TestCase("lift")]
        [TestCase("first person")]
        [TestCase("helmet")]
        [TestCase("pipe")]
        public void TheOtherViewsAreAsTheyWere(string view)
        {
            CameraPose Shoot(float room)
            {
                var hill = new Hill(35) { OnLift = view == "lift" };
                var r = hill.Rider;
                if (view == "pipe") r.Pipes = new[] { PipeShape.Build(PipeSpec.Superpipe, 0, 0, hill.GroundHeight(0, 0), 0, 18) };
                var mode = view == "first person" ? CameraMode.fp : view == "helmet" ? CameraMode.helmet : CameraMode.close;
                var cam = new ChaseCamera(hill, () => 0.5f) { Mode = mode, GaugeRoom = room };
                var pose = cam.Snap(68);
                r.Y = 20; r.Z = hill.GroundHeight(0, 20);
                r.Vy = 1; r.OnGround = true;
                var input = new CameraInput { glance = view == "behind", looking = view == "free look" };
                for (int i = 0; i < 600; i++)
                {
                    input.lookDx = i == 0 && view == "free look" ? 200 : 0;
                    pose = cam.Update(Dt, input, pose.Fov);
                }
                return pose;
            }
            var was = Shoot(0);
            var now = Shoot(Room);
            Assert.Less((now.Position - was.Position).Magnitude, 0.01f);
            Assert.Less((now.Target - was.Target).Magnitude, 0.01f);
            Assert.AreEqual(was.Euler, now.Euler);
        }

        /// <summary>the most the view nods (degrees a second) over a ride down rollers, or past trunks that pull the lens in</summary>
        static (double nod, double least) Nod(CameraMode mode, float fov, float room, bool trunks)
        {
            var c = new Collider();
            for (int i = 0; trunks && i < 16; i++) c.add(i % 2 == 0 ? 1.2 : -1.2, 40 + i * 5, 0.3, -1e4, 1e4);
            var hill = new Hill(25, trunks ? c : null) { Rollers = trunks ? 0 : 0.35 };
            var r = hill.Rider;
            var cam = new ChaseCamera(hill, () => 0.5f) { Mode = mode, BaseFov = fov, GaugeRoom = room };
            var pose = cam.Snap(fov);
            double nod = 0, last = double.NaN, z = r.Z, least = double.MaxValue;
            for (int i = 1; i <= 600; i++)
            {
                r.Y = 12 * i * Dt; r.Z = hill.GroundHeight(0, r.Y);
                r.Vy = 12; r.Vz = (r.Z - z) / Dt; r.Speed = 13; r.OnGround = true;
                z = r.Z;
                pose = cam.Update(Dt, default, pose.Fov);
                if (i < 180) continue;
                var shot = new Shot(hill, pose);
                if (!double.IsNaN(last)) nod = Math.Max(nod, Math.Abs(shot.Down - last) / Dt);
                last = shot.Down;
                least = Math.Min(least, shot.Board);
            }
            return (nod, least);
        }

        [Test]
        public void TheRoomDoesNotMakeTheViewNod([Values(CameraMode.close, CameraMode.chase)] CameraMode mode,
            [ValueSource(nameof(Fovs))] float fov, [Values] bool trunks)
        {
            var was = Nod(mode, fov, 0, trunks);
            var now = Nod(mode, fov, Room, trunks);
            string at = $"{mode} fov {fov} {(trunks ? "trunks" : "rollers")}: nods {was.nod:F1} -> {now.nod:F1} deg/s, least {was.least:F0} -> {now.least:F0}";
            TestContext.WriteLine(at);
            Assert.Less(now.nod, was.nod + 5, at);
        }

        /// <summary>
        /// the least the board is over the bottom edge in 20 s of the sim's own riding, and the frames it is under the gauge's top
        /// </summary>
        static (double least, int under, int frames, double most) Ride(CameraMode mode, double degrees, float fov, float room, string how)
        {
            var hill = new Hill(degrees);
            var r = hill.Rider;
            r.Surface.Groomed = 1;
            r.JumpMode = JumpMode.Real;
            r.Vy = 8; r.Vz = -8 * Math.Tan(degrees * Math.PI / 180);
            var cam = new ChaseCamera(hill, () => 0.5f) { Mode = mode, BaseFov = fov, CamShake = true, GaugeRoom = room };
            var pose = cam.Snap(fov);
            double least = double.MaxValue, most = 0;
            int under = 0, frames = 0;
            for (int i = 0; i < 1200; i++)
            {
                double t = i * Dt;
                var input = new Sim.Input();
                if (how == "carve") input.Steer = 0.6 * Math.Sin(t * 2 * Math.PI / 3);
                if (how == "squat") input.Squat = t % 3 < 1.5;
                if (how == "tuck") hill.Tuck = input.Tuck = t % 4 < 2;
                if (how == "jump") { input.JumpHeld = t % 4 > 3 && t % 4 < 3.9; input.JumpReleased = Math.Abs(t % 4 - 3.9) < Dt / 2 + 1e-9; }
                r.Update(Dt, input);
                pose = cam.Update(Dt, default, pose.Fov);
                if (t < 3) continue; // the view settling from the snap
                var shot = new Shot(hill, pose);
                frames++;
                least = Math.Min(least, shot.Board);
                most = Math.Max(most, r.Speed);
                if (shot.Board < ArcTop) under++;
            }
            return (least, under, frames, most);
        }

        [Test]
        public void TheBoardStaysOverTheGaugeThroughTurnsSquatsTucksAndPops(
            [Values(CameraMode.close, CameraMode.chase)] CameraMode mode, [ValueSource(nameof(Fovs))] float fov,
            [Values("carve", "squat", "tuck", "jump")] string how)
        {
            foreach (double slope in new[] { 8.0, 15, 25, 35 })
            {
                var was = Ride(mode, slope, fov, 0, how);
                var now = Ride(mode, slope, fov, Room, how);
                string at = $"{mode} fov {fov} {how} {slope} deg to {now.most:F0} m/s: least {was.least:F0} -> {now.least:F0}, under it {was.under} -> {now.under} of {now.frames}";
                TestContext.WriteLine(at);
                // the lens is slow to come down after a pop, so at the narrow end he lands lower in the picture for a moment
                if (how != "jump" || fov > 80) Assert.Greater(now.least, ArcTop, at);
                else Assert.GreaterOrEqual(now.least, was.least, at);
            }
        }
    }
}
