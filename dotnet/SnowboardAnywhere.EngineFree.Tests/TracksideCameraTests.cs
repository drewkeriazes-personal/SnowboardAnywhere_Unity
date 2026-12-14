using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the replay's trackside camera: where it stands, when it moves on, and its field of view</summary>
    public sealed class TracksideCameraTests
    {
        static readonly PlaneGround Ground = new PlaneGround(15);

        static Rider At(double x, double y, double vx, double vy)
        {
            var r = new Rider(Ground, null);
            r.Reset(x, y, 0);
            (r.Vx, r.Vy) = (vx, vy);
            return r;
        }

        [Test]
        public void StandsAheadAndToTheSideOverTheGround()
        {
            WorldFrame.SetOrigin(0, 0, 0);
            var cam = new TracksideCamera();
            var r = At(0, 0, 0, 10);
            var p = cam.Step(r, Ground, 68, 0);
            Assert.AreEqual(CameraAim.LookAt, p.Aim);
            Assert.AreEqual(WorldFrame.Point(-10, 25, Ground.groundHeight(-10, 25) + 1.6), p.Position, "25 m ahead, 10 m to the side");
            Assert.AreEqual(WorldFrame.Point(r.X, r.Y, r.Z + 1), p.Target, "looks at the rider");
            Assert.AreEqual(43f, p.Fov, "25 under the setting");
        }

        [Test]
        public void StaysPutUntilTheRiderIsFarPastThenMovesOn()
        {
            WorldFrame.SetOrigin(0, 0, 0);
            var cam = new TracksideCamera();
            var first = cam.Step(At(0, 0, 0, 10), Ground, 68, 0).Position;
            Assert.AreEqual(first, cam.Step(At(0, 60, 0, 10), Ground, 68, 0).Position, "45 m or less from the spot: stays");
            var moved = cam.Step(At(0, 80, 0, 10), Ground, 68, 0).Position;
            Assert.AreNotEqual(first, moved, "more than 45 m: moves on ahead");
            Assert.AreEqual(WorldFrame.Point(-10, 105, Ground.groundHeight(-10, 105) + 1.6), moved);
        }

        [Test]
        public void TheMoveOnDistanceIsFromTheSpotAsUnityHoldsIt()
        {
            // far from the origin a float spot rounds: the 45 m check reads the rounded spot, not the double it came from
            WorldFrame.SetOrigin(-1e5, 0, 0);
            var cam = new TracksideCamera();
            var r = At(0.3, 0, 0, 10);
            var spot = cam.Step(r, Ground, 68, 0).Position;
            var (sx, sy, _) = WorldFrame.ToPack(spot);
            Assert.AreNotEqual(0.3 - 10, sx, "the spot rounded in float");
            double edge = sy + 45; // the rider exactly 45 m on, measured from the rounded spot
            var still = cam.Step(At(sx, edge, 0, 10), Ground, 68, 0).Position;
            Assert.AreEqual(spot, still, "45 m from the rounded spot: not past it");
            WorldFrame.SetOrigin(0, 0, 0);
        }

        [Test]
        public void AStandingRiderAndAResetAndTheFovFloor()
        {
            WorldFrame.SetOrigin(0, 0, 0);
            var cam = new TracksideCamera();
            var still = At(0, 0, 0, 0);
            var p = cam.Step(still, Ground, 30, -10);
            Assert.AreEqual(WorldFrame.Point(0, 0, Ground.groundHeight(0, 0) + 1.6), p.Position, "no speed: the zero direction, on the rider's spot");
            Assert.AreEqual(15f, p.Fov, "never under 15");
            var moving = At(0, 0, 10, 0);
            Assert.AreEqual(p.Position, cam.Step(moving, Ground, 68, 0).Position, "kept");
            cam.Reset();
            Assert.AreEqual(WorldFrame.Point(25, 10, Ground.groundHeight(25, 10) + 1.6), cam.Step(moving, Ground, 68, 0).Position,
                "a reset picks a new spot");
        }
    }
}
