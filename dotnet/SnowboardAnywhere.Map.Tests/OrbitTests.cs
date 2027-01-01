using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The mountain view's orbit: home, steering, panning, stepping through zones and the camera pose.</summary>
    public sealed class OrbitTests
    {
        static readonly double HomeDist = 800 / Math.Tan(MountainOrbit.Fov * Math.PI / 360) * 0.8;

        [Test]
        public void HomeLooksUpTheLifts()
        {
            var host = new FakeMountain();
            var carpet = FakeMountain.Lift("Carpet", new[] { 4000.0, 4000, 900 }, new[] { 4100.0, 4000, 905 }, LiftKind.carpet);
            var lift = FakeMountain.Lift("A", new[] { 0.0, 0, 1000 }, new[] { 1000.0, 1000, 1500 });
            var o = new MountainOrbit(host, FakeMountain.Bounds, 0, 0, new[] { lift, carpet }, Array.Empty<DropZone>());
            Assert.AreEqual(new[] { lift }, o.Lifts, "no carpets");
            Assert.AreEqual((500.0, 500.0), (o.TargetX, o.TargetY), "over the lifts' middle");
            Assert.AreEqual(Math.PI / 4, o.Yaw, 1e-12, "looking up the lift, north-east");
            Assert.AreEqual(HomeDist, o.Distance, 1e-9, "at least 800 m of half span in view");
            Assert.AreEqual(HomeDist * 2.5, o.MaxDistance, 1e-9);
            Assert.AreEqual(MountainOrbit.HomePitch, o.Pitch);
        }

        [Test]
        public void HomeFramesABentLiftsBends()
        {
            var bent = FakeMountain.Lift("Bent", new[] { 0.0, 0, 1000 }, new[] { 0.0, 1000, 1500 }, LiftKind.gondola,
                new[] { 3000.0, 500, 1200 });
            var o = new MountainOrbit(new FakeMountain(), FakeMountain.Bounds, 0, 0, new[] { bent }, Array.Empty<DropZone>());
            Assert.AreEqual((1500.0, 500.0), (o.TargetX, o.TargetY), "over the middle of the whole line");
            Assert.Greater(o.Distance, HomeDist, "far enough back to see it");
            Assert.AreEqual(0, o.Yaw, 1e-12, "still looking from its bottom to its top");
        }

        [Test]
        public void HomeWithoutLiftsIsTheStart()
        {
            var o = new MountainOrbit(new FakeMountain(), FakeMountain.Bounds, 120, -340, Array.Empty<MapLift>(), Array.Empty<DropZone>());
            Assert.AreEqual((120.0, -340.0, 0.0), (o.TargetX, o.TargetY, o.Yaw));
            Assert.AreEqual(HomeDist, o.Distance, 1e-9);
        }

        [Test]
        public void ResetIsTheHome()
        {
            var o = new FakeMountain().Orbit(FakeMountain.Zone("Z", 10, 10));
            double x = o.TargetX, d = o.Distance, yaw = o.Yaw;
            o.Steer(1, 1, 1, 1, 1, 0.5); o.Cycle(1);
            o.Reset();
            Assert.AreEqual((x, d, yaw, MountainOrbit.HomePitch, -1), (o.TargetX, o.Distance, o.Yaw, o.Pitch, o.Focus));
        }

        [Test]
        public void ThePortraitIsTheWholeMountainWhereverTheViewIs()
        {
            var o = new FakeMountain().Orbit(FakeMountain.Zone("Z", 10, 10));
            var home = o.Pose();
            var before = o.Portrait();
            o.Steer(1, 1, 1, 1, 1, 0.5);
            var view = o.Pose();
            Assert.AreEqual(before, o.Portrait(), "the picture is not of where the map was left");
            Assert.AreEqual(view, o.Pose(), "and taking it does not move the map");
            Assert.AreEqual(home.Yaw, before.Yaw, "from the side its lifts are seen from");
            Assert.Greater(before.Pitch, home.Pitch, "lower, for some sky");
        }

        [Test]
        public void SteerTurnsAndClampsPitchAndZoom()
        {
            var o = new FakeMountain().Orbit();
            double yaw = o.Yaw;
            o.Steer(1, 0, 0, 0, 0, 0.5);
            Assert.AreEqual(yaw + 0.6, o.Yaw, 1e-12, "1.2 rad a second");
            o.Steer(0, 100, 0, 0, 0, 1);
            Assert.AreEqual(MountainOrbit.PitchMax, o.Pitch);
            o.Steer(0, -100, 0, 0, 0, 1);
            Assert.AreEqual(MountainOrbit.PitchMin, o.Pitch);
            o.Steer(0, 0, 100, 0, 0, 1);
            Assert.AreEqual(MountainOrbit.DistMin, o.Distance, "zoomed all the way in");
            o.Steer(0, 0, -100, 0, 0, 1);
            Assert.AreEqual(o.MaxDistance, o.Distance, "and out");
            o.ZoomBy(1e-9);
            Assert.AreEqual(MountainOrbit.DistMin, o.Distance, "the wheel clamps the same");
        }

        [Test]
        public void PanMovesAlongTheViewAndStaysInsideTheBounds()
        {
            var o = new FakeMountain().Orbit();
            o.Yaw = 0; o.TargetX = 0; o.TargetY = 0;
            o.Pan(0, 100);
            Assert.AreEqual(0, o.TargetX, 1e-9); Assert.AreEqual(100, o.TargetY, 1e-9);
            o.Yaw = Math.PI / 2;
            o.Pan(0, 100);
            Assert.AreEqual(100, o.TargetX, 1e-9, "facing east, forward is east");
            o.Pan(1e9, 1e9);
            Assert.AreEqual((5000.0, -5000.0), (o.TargetX, o.TargetY), "kept inside the pack");
        }

        [Test]
        public void PanDropsTheFocus()
        {
            var o = new FakeMountain().Orbit(FakeMountain.Zone("Z", 10, 10));
            o.Cycle(1);
            Assert.AreEqual(0, o.Focus);
            o.Pan(1, 0);
            Assert.AreEqual(-1, o.Focus);
        }

        [Test]
        public void DragTurnsOrSlides()
        {
            var o = new FakeMountain().Orbit();
            o.Yaw = 0; o.Pitch = -0.7;
            o.Drag(100, 50, 600, false);
            Assert.AreEqual(-0.5, o.Yaw, 1e-12, "left drag turns");
            Assert.AreEqual(-0.5, o.Pitch, 1e-12, "and tilts");
            double x = o.TargetX, y = o.TargetY, d = o.Distance;
            o.Yaw = 0;
            o.Drag(60, 30, 600, true);
            Assert.AreEqual(x - 60f / 600 * d, o.TargetX, 1e-9, "right drag slides the map under the cursor");
            Assert.AreEqual(y + 30f / 600 * d, o.TargetY, 1e-9);
        }

        [Test]
        public void CycleWrapsBothWays()
        {
            var o = new FakeMountain().Orbit(
                FakeMountain.Zone("A", 10, 20), FakeMountain.Zone("B", 30, 40), FakeMountain.Zone("C", 50, 60));
            o.Distance = 4000;
            o.Cycle(-1);
            Assert.AreEqual(2, o.Focus, "the first Shift Tab is the last zone");
            Assert.AreEqual((50.0, 60.0), (o.TargetX, o.TargetY));
            Assert.AreEqual(2500, o.Distance, "pulled in to 2.5 km");
            o.Distance = 1000;
            o.Cycle(1);
            Assert.AreEqual(1000, o.Distance, "a closer view stays as close");
            Assert.AreEqual(0, o.Focus, "wraps forward");
            o.Focus = -1;
            o.Cycle(1);
            Assert.AreEqual(0, o.Focus, "the first Tab is the first zone");
        }

        [Test]
        public void CycleWithNoZonesDoesNothing()
        {
            var o = new FakeMountain().Orbit();
            double x = o.TargetX;
            o.Cycle(1);
            Assert.AreEqual((-1, x), (o.Focus, o.TargetX));
        }

        [Test]
        public void NanOrInfiniteGroundIsZero()
        {
            var host = new FakeMountain { GroundAt = (x, y) => x < 0 ? double.NaN : double.PositiveInfinity };
            var o = host.Orbit();
            Assert.AreEqual(0, o.Ground(-1, 0));
            Assert.AreEqual(0, o.Ground(1, 0));
        }

        [Test]
        public void PoseOrbitsThePointAndClearsTheGround()
        {
            var host = new FakeMountain { GroundAt = (x, y) => 0 };
            var o = host.Orbit();
            var p = o.PoseAt(0, 0, 100, 1000, 0, -Math.PI / 6);
            Assert.AreEqual(0, p.X, 1e-9);
            Assert.AreEqual(-1000 * Math.Cos(Math.PI / 6), p.Y, 1e-9, "behind the point, looking north");
            Assert.AreEqual(100 + 500, p.Z, 1e-9);
            host.GroundAt = (x, y) => 2000;
            Assert.AreEqual(2040, o.PoseAt(0, 0, 100, 1000, 0, -Math.PI / 6).Z, 1e-9, "40 m over a ridge behind");
        }
    }
}
