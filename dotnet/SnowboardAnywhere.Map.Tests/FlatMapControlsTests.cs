using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>
    /// The keys that close or switch the map, and the 2D map's keys, pad and mouse over a 1024 x 512 m resort on an
    /// 800 x 600 panel.
    /// </summary>
    public sealed class FlatMapControlsTests
    {
        const float W = 800, H = 600, Dt = 0.5f;
        static readonly Box Bounds = new Box { MinX = 0, MinY = 0, MaxX = 1024, MaxY = 512 };

        MapViewport _view;
        FlatMapControls _c;

        [SetUp]
        public void Fresh()
        {
            _view = new MapViewport(MapGrid.Over(Bounds));
            _c = new FlatMapControls(_view, Bounds);
            _c.Reset();
        }

        FlatMapFrame Frame(MapInput i) => _c.Frame(i, Dt, W, H);

        // ---------------------------------------------------------------- close and switch
        [Test]
        public void EscTheMapKeyAndCircleClose()
        {
            Assert.AreEqual(MapScreenAction.Close, MapControls.Screen(Inputs.Keys(DeviceKey.Escape), false));
            Assert.AreEqual(MapScreenAction.Close, MapControls.Screen(new MapInput { MapKeyPressed = true }, false));
            Assert.AreEqual(MapScreenAction.Close, MapControls.Screen(Inputs.Pad(PAD.B), false));
        }

        [Test]
        public void CloseWorksMidFlight()
        {
            Assert.AreEqual(MapScreenAction.Close, MapControls.Screen(Inputs.Keys(DeviceKey.Escape), true));
            Assert.AreEqual(MapScreenAction.Close, MapControls.Screen(Inputs.Pad(PAD.B), true));
        }

        [Test]
        public void VAndTriangleSwitchButNotMidFlight()
        {
            Assert.AreEqual(MapScreenAction.Switch, MapControls.Screen(Inputs.Keys(DeviceKey.V), false));
            Assert.AreEqual(MapScreenAction.Switch, MapControls.Screen(Inputs.Pad(PAD.Y), false));
            Assert.AreEqual(MapScreenAction.None, MapControls.Screen(Inputs.Keys(DeviceKey.V), true));
            Assert.AreEqual(MapScreenAction.None, MapControls.Screen(Inputs.Pad(PAD.Y), true));
        }

        [Test]
        public void CloseWinsOverSwitch() =>
            Assert.AreEqual(MapScreenAction.Close, MapControls.Screen(Inputs.Keys(DeviceKey.V, DeviceKey.Escape), false));

        [Test]
        public void HeldKeysAndOtherButtonsDoNothing()
        {
            Assert.AreEqual(MapScreenAction.None, MapControls.Screen(Inputs.Held(DeviceKey.Escape, DeviceKey.V), false));
            Assert.AreEqual(MapScreenAction.None, MapControls.Screen(Inputs.Pad(PAD.A, PAD.X), false));
            Assert.AreEqual(MapScreenAction.None, MapControls.Screen(default, false), "no devices");
        }

        // ---------------------------------------------------------------- keys
        [Test]
        public void PlusAndMinusZoomAboutTheMiddle()
        {
            Assert.True(Frame(Inputs.Keys(DeviceKey.Equals)).Redraw);
            Assert.AreEqual(1.5, _view.Zoom, 1e-12, "+");
            Frame(Inputs.Keys(DeviceKey.Minus));
            Assert.AreEqual(1, _view.Zoom, 1e-12, "-");
            Frame(Inputs.Keys(DeviceKey.NumpadPlus));
            Assert.AreEqual(1.5, _view.Zoom, 1e-12, "numpad +");
            Frame(Inputs.Keys(DeviceKey.NumpadMinus));
            Assert.AreEqual(1, _view.Zoom, 1e-12, "numpad -");
            Assert.AreEqual((512.0, 256.0), (_view.CenterX, _view.CenterY), "the middle stays put");
        }

        [Test]
        public void PlusWinsOverMinusInOneFrame()
        {
            Frame(Inputs.Keys(DeviceKey.Minus, DeviceKey.Equals));
            Assert.AreEqual(1.5, _view.Zoom, 1e-12);
        }

        [TestCase(DeviceKey.Home)]
        [TestCase(DeviceKey.Digit0)]
        [TestCase(DeviceKey.Numpad0)]
        public void HomeAndZeroReset(DeviceKey key)
        {
            Frame(Inputs.Keys(DeviceKey.Equals));
            _view.CenterX = 100;
            Assert.True(Frame(Inputs.Keys(key)).Redraw);
            Assert.AreEqual((1.0, 512.0, 256.0), (_view.Zoom, _view.CenterX, _view.CenterY));
        }

        [Test]
        public void HeldKeysDoNothing()
        {
            var f = Frame(Inputs.Held(DeviceKey.Equals, DeviceKey.Home));
            Assert.False(f.Redraw);
            Assert.AreEqual(1, _view.Zoom);
        }

        [Test]
        public void NoDevicesDoNothing()
        {
            var f = Frame(default);
            Assert.False(f.Redraw || f.Crosshair || f.Pick != null || _c.PadActive);
            Assert.AreEqual((1.0, 512.0, 256.0), (_view.Zoom, _view.CenterX, _view.CenterY));
        }

        // ---------------------------------------------------------------- the pad
        [Test]
        public void AStickInsideTheDeadZoneDoesNotWakeThePad()
        {
            var f = Frame(Inputs.Sticks(lx: 0.18f, ly: -0.18f));
            Assert.False(_c.PadActive || f.Crosshair || f.Redraw);
            Assert.AreEqual(512, _view.CenterX);
        }

        [Test]
        public void TheLeftStickMovesTheCrosshairNorthWhenPushedUp()
        {
            var f = Frame(Inputs.Sticks(lx: 0.5f, ly: 0.25f));
            Assert.True(_c.PadActive && f.Crosshair && f.Redraw, "the crosshair takes over");
            double s = _view.View(W, H).s;
            Assert.AreEqual(512 + 0.5 * 700 * Dt / s, _view.CenterX, 1e-9, "700 px a second");
            Assert.AreEqual(256 + 0.25 * 700 * Dt / s, _view.CenterY, 1e-9, "stick up is north");
        }

        [Test]
        public void TheTriggersZoomAtTheirRate()
        {
            Frame(Inputs.Sticks(r2: 1));
            Assert.AreEqual(Math.Exp(Dt * 1.6), _view.Zoom, 1e-12, "R2 in");
            Frame(Inputs.Sticks(l2: 1));
            Assert.AreEqual(1, _view.Zoom, 1e-12, "L2 out");
            Frame(Inputs.Sticks(l2: 0.5f, r2: 0.55f)); // 0.6f - 0.5f is 0.100000024 in float, just over the dead zone
            Assert.AreEqual(1, _view.Zoom, 1e-12, "R2 minus L2 inside the 0.1 dead zone");
        }

        [Test]
        public void ThePadStaysInChargeUntilTheMouseMoves()
        {
            Frame(Inputs.Sticks(lx: 1));
            var idle = Frame(Inputs.Pad());
            Assert.True(idle.Crosshair && _c.PadActive, "still the crosshair");
            Assert.False(idle.Redraw, "nothing moved, no redraw");
            Frame(Inputs.Keys(DeviceKey.Equals));
            Assert.True(_c.PadActive, "a key does not hand back");
            _c.PointerMove(10, 10, W, H);
            Assert.False(_c.PadActive, "the mouse does");
        }

        [Test]
        public void CrossPicksUnderTheCrosshairAndWakesThePad()
        {
            _view.CenterX = 300;
            var f = Frame(Inputs.Pad(PAD.A));
            Assert.True(_c.PadActive && f.Redraw);
            Assert.AreEqual(_view.ToPack(W / 2, H / 2, W, H), f.Pick);
            Assert.AreEqual(300, f.Pick[0], 1e-9);
        }

        [Test]
        public void CrossOffTheMapPicksNothing()
        {
            _view.CenterX = -5000;
            var f = Frame(Inputs.Pad(PAD.A));
            Assert.True(f.Crosshair);
            Assert.IsNull(f.Pick);
        }

        [Test]
        public void CloseDropsTheCrosshairAndThePress()
        {
            Frame(Inputs.Sticks(lx: 1));
            _c.PointerDown(400, 300, 0);
            _c.Close();
            Assert.False(_c.PadActive || _c.Pressed);
            Assert.IsNull(_c.PointerUp(400, 300, 0.1, W, H), "no click after a close");
        }

        // ---------------------------------------------------------------- the mouse
        [Test]
        public void AQuickClickPicksThePointUnderIt()
        {
            _c.PointerDown(400, 300, 10);
            Assert.True(_c.Pressed);
            var p = _c.PointerUp(410, 290, 10.39, W, H);
            Assert.AreEqual(_view.ToPack(410, 290, W, H), p);
            Assert.False(_c.Pressed);
        }

        [Test]
        public void ASlowClickPicksNothing()
        {
            _c.PointerDown(400, 300, 0);
            Assert.IsNull(_c.PointerUp(400, 300, 0.4, W, H), "0.4 s is too slow");
        }

        [Test]
        public void FourPxIsStillAClick()
        {
            _c.PointerDown(400, 300, 0);
            _c.PointerMove(404, 300, W, H);
            Assert.AreEqual((512.0, 256.0), (_view.CenterX, _view.CenterY), "no drag");
            Assert.NotNull(_c.PointerUp(404, 300, 0.1, W, H));
        }

        [Test]
        public void ADragPastFourPxPansFromWhereItBeganAndPicksNothing()
        {
            double s = _view.View(W, H).s;
            _c.PointerDown(400, 300, 0);
            _c.PointerMove(410, 300, W, H);
            Assert.AreEqual(512 - 10 / s, _view.CenterX, 1e-9, "the map follows the pointer");
            _c.PointerMove(401, 300, W, H);
            Assert.AreEqual(512 - 1 / s, _view.CenterX, 1e-9, "once dragging, back inside 4 px still drags");
            Assert.IsNull(_c.PointerUp(401, 300, 0.1, W, H), "a drag is no click");
        }

        [Test]
        public void AMoveWithNoButtonOnlyHandsBackFromThePad()
        {
            _c.PointerMove(500, 300, W, H);
            Assert.AreEqual(512, _view.CenterX);
        }

        [Test]
        public void AnUpWithNoDownDoesNothing()
        {
            Assert.IsNull(_c.PointerUp(400, 300, 0, W, H));
            Assert.False(_c.Pressed);
        }
    }
}
