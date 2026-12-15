using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The mountain view's keys, pad and mouse over an orbit with three zones, on a panel 600 px tall.</summary>
    public sealed class MountainControlsTests
    {
        const float Dt = 0.5f, H = 600;

        MountainOrbit _o;
        MountainControls _c;

        [SetUp]
        public void Fresh()
        {
            _o = new FakeMountain().Orbit(
                FakeMountain.Zone("A", 100, 100), FakeMountain.Zone("B", 200, 200), FakeMountain.Zone("C", 300, 300));
            _c = new MountainControls(_o);
        }

        bool Frame(MapInput i) => _c.Frame(i, Dt);

        (double, double, double, double, double, int) Pose() => (_o.TargetX, _o.TargetY, _o.Distance, _o.Yaw, _o.Pitch, _o.Focus);

        void Fly() => _o.Pick(_o.Zones[0]);

        // ---------------------------------------------------------------- keys
        [Test]
        public void TheArrowsTurnAndTilt()
        {
            double yaw = _o.Yaw;
            Frame(Inputs.Held(DeviceKey.Right));
            Assert.AreEqual(yaw + 0.6, _o.Yaw, 1e-12, "right turns 1.2 rad a second");
            Frame(Inputs.Held(DeviceKey.Up));
            Assert.AreEqual(MountainOrbit.HomePitch + 0.4, _o.Pitch, 1e-12, "up tilts 0.8 rad a second");
            var before = Pose();
            Frame(Inputs.Held(DeviceKey.Left, DeviceKey.Right, DeviceKey.Up, DeviceKey.Down));
            Assert.AreEqual(before, Pose(), "opposite keys cancel");
        }

        [Test]
        public void ZoomKeysTakeTheMaxOfASide()
        {
            double d = _o.Distance;
            Frame(Inputs.Held(DeviceKey.E, DeviceKey.Equals, DeviceKey.NumpadPlus));
            Assert.AreEqual(d * Math.Exp(-Dt * 1.5), _o.Distance, 1e-9, "E, = and numpad + together are one zoom in");
            d = _o.Distance;
            Frame(Inputs.Held(DeviceKey.Q, DeviceKey.Minus));
            Assert.AreEqual(d * Math.Exp(Dt * 1.5), _o.Distance, 1e-9, "Q and - together are one zoom out");
            d = _o.Distance;
            Frame(Inputs.Held(DeviceKey.NumpadMinus, DeviceKey.E));
            Assert.AreEqual(d, _o.Distance, 1e-9, "in and out cancel");
        }

        [Test]
        public void WasdMoves()
        {
            double y = _o.TargetY, x = _o.TargetX;
            Frame(Inputs.Held(DeviceKey.W));
            Assert.AreEqual(y + Dt * 0.8 * _o.Distance, _o.TargetY, 1e-9, "W forward, at 0.8 of the distance a second");
            Frame(Inputs.Held(DeviceKey.D));
            Assert.AreEqual(x + Dt * 0.8 * _o.Distance, _o.TargetX, 1e-9, "D right (the view looks north)");
            var before = Pose();
            Frame(Inputs.Held(DeviceKey.A, DeviceKey.D, DeviceKey.W, DeviceKey.S));
            Assert.AreEqual(before, Pose());
        }

        [TestCase(DeviceKey.Home)]
        [TestCase(DeviceKey.Digit0)]
        [TestCase(DeviceKey.Numpad0)]
        public void HomeAndZeroReset(DeviceKey key)
        {
            var home = Pose();
            Frame(Inputs.Held(DeviceKey.Right, DeviceKey.W));
            Frame(Inputs.Keys(DeviceKey.Tab));
            Frame(Inputs.Keys(key));
            Assert.AreEqual(home, Pose());
        }

        [Test]
        public void TabStepsAndShiftTabStepsBack()
        {
            Frame(Inputs.Keys(DeviceKey.Tab));
            Assert.AreEqual(0, _o.Focus);
            Frame(Inputs.Keys(DeviceKey.Tab));
            Assert.AreEqual(1, _o.Focus);
            var back = Inputs.Keys(DeviceKey.Tab);
            back.Devices.SetKey(DeviceKey.Shift, true, false);
            Frame(back);
            Assert.AreEqual(0, _o.Focus);
            Frame(Inputs.Held(DeviceKey.Tab));
            Assert.AreEqual(0, _o.Focus, "a held Tab steps once");
        }

        [Test]
        public void TheShouldersStep()
        {
            Frame(Inputs.Pad(PAD.RB));
            Assert.AreEqual(0, _o.Focus, "R1 forward");
            Frame(Inputs.Pad(PAD.LB));
            Assert.AreEqual(2, _o.Focus, "L1 back, round to the last");
        }

        [Test]
        public void TabWinsOverTheShouldersInOneFrame()
        {
            var both = Inputs.Keys(DeviceKey.Tab);
            both.Devices.HasPad = true;
            both.Devices.SetPad(PAD.LB, true, true);
            Frame(both);
            Assert.AreEqual(0, _o.Focus, "one step, forward");
        }

        [Test]
        public void EnterNumpadEnterAndCrossPick()
        {
            Assert.True(Frame(Inputs.Keys(DeviceKey.Enter)));
            Assert.True(Frame(Inputs.Keys(DeviceKey.NumpadEnter)));
            Assert.True(Frame(Inputs.Pad(PAD.A)));
            Assert.False(Frame(Inputs.Held(DeviceKey.Enter)), "held from before");
            Assert.False(Frame(Inputs.Pad(PAD.B)));
        }

        [Test]
        public void NoDevicesDoNothing()
        {
            var before = Pose();
            Assert.False(Frame(default));
            Assert.AreEqual(before, Pose());
            Assert.False(_c.UsingPad);
        }

        // ---------------------------------------------------------------- the pad
        [Test]
        public void TheSticksAndTriggersSteerPastTheDeadZone()
        {
            var before = Pose();
            Frame(Inputs.Sticks(0.18f, -0.18f, 0.18f, -0.18f, 0, 0.1f));
            Assert.AreEqual(before, Pose(), "inside the dead zones");
            double yaw = _o.Yaw, pitch = _o.Pitch, d = _o.Distance, y = _o.TargetY;
            Frame(Inputs.Sticks(ly: 0.5f, rx: 0.5f, ry: -0.25f, r2: 1));
            Assert.AreEqual(yaw + 0.5 * Dt * 1.2, _o.Yaw, 1e-12, "the right stick turns");
            Assert.AreEqual(pitch - 0.25 * Dt * 0.8, _o.Pitch, 1e-12, "and tilts");
            double zoomed = d * Math.Exp(-Dt * 1.5);
            Assert.AreEqual(zoomed, _o.Distance, 1e-9, "R2 zooms in");
            Assert.AreNotEqual(y, _o.TargetY, "the left stick moves");
        }

        [Test]
        public void APushOrAPressMarksThePadInUse()
        {
            Frame(Inputs.Sticks(lx: 0.19f));
            Assert.True(_c.UsingPad, "the left stick");
            Fresh();
            Frame(Inputs.Sticks(rx: 0.13f, ry: 0.13f));
            Assert.True(_c.UsingPad, "the right stick by its length (0.184)");
            Fresh();
            Frame(Inputs.Sticks(r2: 0.2f));
            Assert.True(_c.UsingPad, "a trigger");
            Fresh();
            Frame(Inputs.Pad(PAD.X));
            Assert.True(_c.UsingPad, "a button");
        }

        [Test]
        public void AnIdlePadIsNotInUse()
        {
            Frame(Inputs.Sticks(lx: 0.18f, r2: 0.1f));
            Assert.False(_c.UsingPad, "inside the dead zones");
            var quiet = Inputs.Sticks(lx: 1);
            quiet.PadUpdated = false;
            Frame(quiet);
            Assert.False(_c.UsingPad, "a pad that sent nothing this frame");
        }

        [Test]
        public void AKeyOrTheMouseHandsBack()
        {
            Frame(Inputs.Pad(PAD.X));
            Frame(Inputs.Keys(DeviceKey.Q));
            Assert.False(_c.UsingPad, "a key");
            Frame(Inputs.Pad(PAD.X));
            Frame(new MapInput { MouseMoved = true });
            Assert.False(_c.UsingPad, "the mouse");
            var both = Inputs.Pad(PAD.X);
            both.MouseMoved = true;
            Frame(both);
            Assert.False(_c.UsingPad, "the mouse wins in one frame");
        }

        // ---------------------------------------------------------------- the flight
        [Test]
        public void NothingSteersOrPicksInFlight()
        {
            Fly();
            var before = Pose();
            var keys = Inputs.Keys(DeviceKey.Tab, DeviceKey.Home, DeviceKey.Enter);
            keys.Devices.SetKey(DeviceKey.Right, true, false);
            Assert.False(Frame(keys), "no pick");
            Frame(Inputs.Sticks(lx: 1, rx: 1, r2: 1));
            Assert.AreEqual(before, Pose());
        }

        [Test]
        public void TheInputInUseIsTrackedInFlight()
        {
            Fly();
            Frame(Inputs.Pad(PAD.X));
            Assert.True(_c.UsingPad);
        }

        [Test]
        public void ThePointerAndTheWheelIdleInFlight()
        {
            Fly();
            var before = Pose();
            _c.PointerDown(100, 100, false);
            Assert.False(_c.PointerMove(300, 100, H), "no hover");
            _c.Wheel(1);
            Assert.AreEqual(before, Pose());
            Assert.False(_c.PointerUp(), "a press in flight picks nothing");
            _o.CancelFlight();
            Assert.False(_c.PointerUp(), "and the up cleared it");
        }

        // ---------------------------------------------------------------- the mouse
        [Test]
        public void ALeftDragTurnsFromFourPxThenOnEveryMove()
        {
            double yaw = _o.Yaw, pitch = _o.Pitch;
            _c.PointerDown(100, 100, false);
            Assert.False(_c.PointerMove(103.9f, 100, H), "a held button never hovers");
            Assert.AreEqual(yaw, _o.Yaw, "under 4 px");
            _c.PointerMove(104, 100, H);
            Assert.AreEqual(yaw - 4 * 0.005, _o.Yaw, 1e-12, "4 px turns");
            _c.PointerMove(105, 102, H);
            Assert.AreEqual(yaw - 5 * 0.005, _o.Yaw, 1e-12, "then each move from the last");
            Assert.AreEqual(pitch + 2 * 0.004, _o.Pitch, 1e-12, "and tilts");
            Assert.False(_c.PointerUp(), "a drag is no click");
        }

        [Test]
        public void ARightOrShiftDragMoves()
        {
            double x = _o.TargetX, yaw = _o.Yaw;
            _c.PointerDown(100, 100, true);
            _c.PointerMove(160, 100, H);
            Assert.AreEqual(x - 60 / H * _o.Distance, _o.TargetX, 1e-9, "the map slides under the cursor");
            Assert.AreEqual(yaw, _o.Yaw);
        }

        [Test]
        public void APressUnderFourPxIsAClickButAPanPressIsNot()
        {
            _c.PointerDown(100, 100, false);
            _c.PointerMove(102, 102, H);
            Assert.True(_c.PointerUp());
            _c.PointerDown(100, 100, true);
            Assert.False(_c.PointerUp(), "a pan press");
            Assert.False(_c.PointerUp(), "an up with no press");
        }

        [Test]
        public void AFreeMoveMayHover() => Assert.True(_c.PointerMove(10, 10, H));

        [Test]
        public void LeavingDropsThePress()
        {
            _c.PointerDown(100, 100, false);
            _c.Release();
            Assert.True(_c.PointerMove(300, 100, H), "no drag");
            Assert.False(_c.PointerUp());
        }

        [Test]
        public void TheWheelZoomsANotchAtATime()
        {
            double d = _o.Distance;
            _c.Wheel(3);
            Assert.AreEqual(d * Math.Exp(0.12), _o.Distance, 1e-9, "down zooms out, whatever the size");
            _c.Wheel(-0.5f);
            Assert.AreEqual(d, _o.Distance, 1e-9, "up zooms in");
            _c.Wheel(0);
            Assert.AreEqual(d, _o.Distance, 1e-9);
        }
    }
}
