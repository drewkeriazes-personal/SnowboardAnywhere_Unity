using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SnowboardAnywhere.Game.Cameras.Tests
{
    /// <summary>
    /// FEAT-448 (U-59): every camera key and button of the README controls table, pressed on virtual devices (the Input
    /// System's test fixture), read by CameraControls and, for the mode keys, run through the rig.
    /// </summary>
    public sealed class CameraKeyTests : InputTestFixture
    {
        const float DT = 1 / 60f;
        Keyboard kb;
        Mouse mouse;
        Gamepad pad;
        CameraControls controls;

        public override void Setup()
        {
            base.Setup();
            kb = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            pad = InputSystem.AddDevice<Gamepad>();
            controls = new CameraControls();
        }

        public override void TearDown()
        {
            controls.Dispose();
            base.TearDown();
        }

        CameraInput Read(bool locked = false) => controls.Read(DT, locked);

        CameraInput Tap(ButtonControl b)
        {
            Press(b);
            var i = Read();
            Release(b);
            return i;
        }

        [Test]
        public void CAndDpadUpChangeCamera()
        {
            Assert.IsFalse(Read().cycle);
            Assert.IsTrue(Tap(kb.cKey).cycle, "C");
            Assert.IsFalse(Read().cycle, "once per press");
            Assert.IsTrue(Tap(pad.dpad.up).cycle, "D-pad up");
        }

        [Test]
        public void BackquoteTogglesFreeFly()
        {
            Assert.IsTrue(Tap(kb.backquoteKey).fly);
            Assert.IsFalse(Tap(kb.fKey).fly, "F is Outrun's boost, not fly");
        }

        [Test]
        public void GAndR3HeldLookBehind()
        {
            Press(kb.gKey);
            Assert.IsTrue(Read().glance, "G held");
            Assert.IsTrue(Read().glance, "still held");
            Release(kb.gKey);
            Assert.IsFalse(Read().glance);
            Press(pad.rightStickButton);
            Assert.IsTrue(Read().glance, "R3");
        }

        [TestCase("leftAlt")]
        [TestCase("rightAlt")]
        public void AltHeldLooksAroundWithTheMouse(string key)
        {
            var k = (ButtonControl)kb[key];
            Set(mouse.delta, new Vector2(12, 5));
            Assert.IsFalse(Read().looking);
            Assert.AreEqual(0, Read().lookDx, "the mouse does not look unless held or locked");
            Press(k);
            Set(mouse.delta, new Vector2(12, 5));
            var i = Read();
            Assert.IsTrue(i.looking);
            Assert.AreEqual(12, i.lookDx, 1e-4);
            Assert.AreEqual(-5, i.lookDy, 1e-4, "TS mouse y is down");
        }

        [Test]
        public void RightMouseButtonHeldLooksAround()
        {
            Press(mouse.rightButton);
            Assert.IsTrue(Read().looking);
        }

        [Test]
        public void LockedCursorLooksWithoutAHeldKey()
        {
            Set(mouse.delta, new Vector2(7, 0));
            Assert.AreEqual(7, Read(locked: true).lookDx, 1e-4);
        }

        [Test]
        public void RightStickLooksAroundPastTheDeadZone()
        {
            Set(pad.rightStick, new Vector2(0.1f, 0));
            Assert.IsFalse(Read().looking, "inside the 0.18 dead zone");
            Set(pad.rightStick, new Vector2(1, -1));
            var i = Read();
            Assert.IsTrue(i.looking);
            Assert.AreEqual(840 * DT, i.lookDx, 1e-3, "TS 840 px a second across");
            Assert.AreEqual(600 * DT, i.lookDy, 1e-3, "stick down looks down");
        }

        [Test]
        public void LookSpeedAndInvertYShapeTheRightStickOnly()
        {
            controls.LookSpeed = 2;
            controls.InvertY = true;
            Set(pad.rightStick, new Vector2(1, -1));
            var i = Read();
            Assert.AreEqual(2 * 840 * DT, i.lookDx, 1e-3, "twice the rate");
            Assert.AreEqual(-2 * 600 * DT, i.lookDy, 1e-3, "stick down looks up when inverted");
            Set(pad.rightStick, Vector2.zero);
            Press(kb.leftAltKey);
            Set(mouse.delta, new Vector2(12, 5));
            i = Read();
            Assert.AreEqual(12, i.lookDx, 1e-4, "the mouse keeps its own rate");
            Assert.AreEqual(-5, i.lookDy, 1e-4, "and its own direction");
        }

        [Test]
        public void TheDualSenseTiltLooksAndItsSwipeChangesCamera()
        {
            var i = controls.Read(DT, false, new PadLook(3, -2, true, false));
            Assert.IsTrue(i.looking, "a tilt holds free look");
            Assert.AreEqual((3f, -2f), (i.lookDx, i.lookDy));
            Assert.IsFalse(i.cycle);
            Assert.IsTrue(controls.Read(DT, false, new PadLook(0, 0, false, true)).cycle, "a swipe is the camera key");
            Assert.IsFalse(Read().cycle);
        }

        /// <summary>Settings > Controls rebinds the camera, look behind, free look and free fly keys; either Alt still looks</summary>
        [Test]
        public void TheCameraKeysRebind()
        {
            controls.Dispose();
            controls = new CameraControls(new CameraBindings(
                new[] { "<Keyboard>/v", "<Gamepad>/buttonNorth" }, new[] { "<Keyboard>/h" }, new[] { "<Keyboard>/j" },
                new[] { "<Keyboard>/f1" }));
            Assert.IsTrue(Tap(kb.vKey).cycle, "V changes camera");
            Assert.IsTrue(Tap(pad.buttonNorth).cycle, "and its button");
            Assert.IsFalse(Tap(kb.cKey).cycle, "C no longer does");
            Assert.IsFalse(Tap(pad.dpad.up).cycle, "nor D-pad up");
            Press(kb.hKey);
            Assert.IsTrue(Read().glance, "H looks behind");
            Release(kb.hKey);
            Press(kb.gKey);
            Assert.IsFalse(Read().glance, "G no longer does");
            Release(kb.gKey);
            Press(kb.jKey);
            Assert.IsTrue(Read().looking, "J looks around");
            Release(kb.jKey);
            Press(mouse.rightButton);
            Assert.IsFalse(Read().looking, "the right button is no longer bound");
            Release(mouse.rightButton);
            Press(kb.rightAltKey);
            Assert.IsTrue(Read().looking, "either Alt always looks (TS Controls.looking)");
            Release(kb.rightAltKey);
            Assert.IsTrue(Tap(kb.f1Key).fly, "F1 toggles free fly");
            Assert.IsFalse(Tap(kb.backquoteKey).fly, "` no longer does");
        }

        [Test]
        public void FreeFlyKeys()
        {
            Press(kb.wKey);
            Press(kb.dKey);
            Press(kb.eKey);
            Press(kb.leftShiftKey);
            var i = Read();
            Assert.AreEqual((1f, 1f, 1f, true), (i.flyForward, i.flySide, i.flyRise, i.flyFast));
            Release(kb.wKey); Release(kb.dKey); Release(kb.eKey); Release(kb.leftShiftKey);
            Press(kb.downArrowKey);
            Press(kb.leftArrowKey);
            Press(kb.qKey);
            i = Read();
            Assert.AreEqual((-1f, -1f, -1f, false), (i.flyForward, i.flySide, i.flyRise, i.flyFast));
            Press(kb.upArrowKey);
            Press(kb.rightArrowKey);
            Press(kb.eKey);
            i = Read();
            Assert.AreEqual((0f, 0f, 0f), (i.flyForward, i.flySide, i.flyRise), "opposite keys cancel");
        }

        [Test]
        public void FreeFlyOnAPad()
        {
            Set(pad.leftStick, new Vector2(-1, 1));
            Set(pad.rightTrigger, 1);
            Press(pad.leftStickButton);
            var i = Read();
            Assert.AreEqual((true, true, 1f, true), (i.flyForward > 0.4f, i.flySide < -0.4f, i.flyRise, i.flyFast));
            Set(pad.leftStick, Vector2.zero);
            Set(pad.rightTrigger, 0);
            Set(pad.leftTrigger, 1);
            Release(pad.leftStickButton);
            i = Read();
            Assert.AreEqual((0f, 0f, -1f, false), (i.flyForward, i.flySide, i.flyRise, i.flyFast));
        }

        /// <summary>the keys end to end: pressed on the keyboard, read, and run through a rig on a riding rider</summary>
        [Test]
        public void KeysDriveTheRig()
        {
            var go = new GameObject("camera", typeof(Camera));
            try
            {
                var target = new PlaneTarget();
                var rig = new CameraRig(go.GetComponent<Camera>(), target);
                rig.Snap();
                void Frame()
                {
                    target.Tick(DT);
                    rig.Frame(DT, Read());
                }
                for (int i = 0; i < 240; i++) Frame();
                Press(kb.cKey); Frame(); Release(kb.cKey); Frame();
                Assert.AreEqual(CameraMode.close, rig.mode, "C");
                Press(kb.backquoteKey); Frame(); Release(kb.backquoteKey); Frame();
                Assert.AreEqual(CameraMode.free, rig.mode, "`");
                Press(kb.backquoteKey); Frame(); Release(kb.backquoteKey); Frame();
                Assert.AreEqual(CameraMode.close, rig.mode, "` again: back to close");
                Press(kb.gKey);
                for (int i = 0; i < 72; i++) Frame();
                var f = rig.camera.transform.forward;
                var travel = new Vector3((float)target.Rider.Vx, 0, (float)target.Rider.Vy).normalized;
                Assert.Less(Vector3.Dot(new Vector3(f.x, 0, f.z).normalized, travel), -0.7f, "G held looks behind");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
