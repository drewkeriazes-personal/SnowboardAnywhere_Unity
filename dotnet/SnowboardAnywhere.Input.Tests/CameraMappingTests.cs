using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The camera's input rules: the right stick's dead zone and rate, free look, when the mouse counts.</summary>
    public sealed class CameraMappingTests
    {
        const float Dt = 0.5f;

        [Test]
        public void TheRightStickLooksPastItsDeadZoneAtTsRates()
        {
            var m = new CameraMapping();
            var still = m.Map(new CameraSnapshot { StickX = 0.1f, StickY = -0.1f }, Dt, false);
            Assert.AreEqual(0, still.lookDx);
            Assert.AreEqual(0, still.lookDy);
            Assert.IsFalse(still.looking, "inside the dead zone the stick holds no free look");
            var full = m.Map(new CameraSnapshot { StickX = 1, StickY = -1 }, Dt, false);
            Assert.AreEqual(840 * Dt, full.lookDx, 1e-3);
            Assert.AreEqual(600 * Dt, full.lookDy, 1e-3, "stick down (y up negative) looks down, TS y down");
            Assert.IsTrue(full.looking, "an off-centre stick holds free look");
        }

        [Test]
        public void LookSpeedAndInvertYShapeOnlyTheStick()
        {
            var m = new CameraMapping { LookSpeed = 2, InvertY = true };
            var i = m.Map(new CameraSnapshot { StickX = 1, StickY = -1 }, Dt, false);
            Assert.AreEqual(2 * 840 * Dt, i.lookDx, 1e-3);
            Assert.AreEqual(-2 * 600 * Dt, i.lookDy, 1e-3);
            var mouse = m.Map(new CameraSnapshot { Look = true, MouseDx = 12, MouseDy = 5 }, Dt, false);
            Assert.AreEqual(12, mouse.lookDx, "the mouse keeps its rate");
            Assert.AreEqual(-5, mouse.lookDy, "and its direction");
        }

        [Test]
        public void TheMouseCountsOnlyWhileLockedOrLooking()
        {
            var m = new CameraMapping();
            var s = new CameraSnapshot { MouseDx = 7, MouseDy = 3 };
            Assert.AreEqual(0, m.Map(s, Dt, false).lookDx, "free cursor, no free look");
            Assert.AreEqual(7, m.Map(s, Dt, true).lookDx, "locked cursor");
            Assert.AreEqual(-3, m.Map(s, Dt, true).lookDy, "TS movementY is down");
            s.Look = true;
            Assert.AreEqual(7, m.Map(s, Dt, false).lookDx, "free look held");
        }

        [Test]
        public void ThePadsTiltAddsToTheLookAndItsSwipeChangesCamera()
        {
            var m = new CameraMapping();
            var i = m.Map(new CameraSnapshot { MouseDx = 4 }, Dt, false, new PadLook(3, -2, true, true));
            Assert.AreEqual(4 + 3, i.lookDx, "pad looking lets the mouse in, plus the tilt");
            Assert.AreEqual(-2, i.lookDy);
            Assert.IsTrue(i.looking);
            Assert.IsTrue(i.cycle);
        }

        [Test]
        public void TheKeysMapToPressesHoldsAndFlyAxes()
        {
            var m = new CameraMapping();
            var i = m.Map(new CameraSnapshot
            {
                CameraPressed = true, FlyPressed = true, Glance = true, FlyForward = true, FlyLeft = true, FlyUp = true,
                FlyDown = true, FlyFast = true,
            }, Dt, false);
            Assert.IsTrue(i.cycle && i.fly && i.glance && i.flyFast);
            Assert.AreEqual(1, i.flyForward);
            Assert.AreEqual(-1, i.flySide);
            Assert.AreEqual(0, i.flyRise, "up and down cancel");
            Assert.IsFalse(i.looking);
        }
    }
}
