using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.DualShock.LowLevel;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The pause and map buttons the ride and the map read (TS PAUSE_BUTTONS, DEFAULT_PAD.map), pressed on virtual pads:
    /// Options and the PS button pause, D-pad right and a touchpad click open or close the map, and a plain gamepad has no
    /// PS or touchpad button to read.
    /// </summary>
    public sealed class PadButtonsTests : InputTestFixture
    {
        // The DualSense and DualShock 4 HID layouts drop delta state events (their IEventPreProcessor), so the
        // fixture's Press never reaches them: these send whole reports, as the pads do.
        const byte Ps = 1, Touchpad = 2, Options = 1 << 5, DpadNone = 8, DpadRight = 2;

        static void Report(DualSenseGamepadHID ds, byte buttons1 = 0, byte buttons2 = 0, byte dpad = DpadNone)
        {
            InputSystem.QueueStateEvent(ds, new DualSenseHIDInputReport
            {
                leftStickX = 128, leftStickY = 128, rightStickX = 128, rightStickY = 128,
                buttons0 = dpad, buttons1 = buttons1, buttons2 = buttons2,
            });
            InputSystem.Update();
        }

        /// <summary>a DualShock 4 USB report as the HID layer delivers it: report id 1, then the generic report</summary>
        [StructLayout(LayoutKind.Explicit, Size = 10)]
        struct Ds4UsbReport : IInputStateTypeInfo
        {
            [FieldOffset(0)] public byte reportId;
            [FieldOffset(1)] public byte leftStickX;
            [FieldOffset(2)] public byte leftStickY;
            [FieldOffset(3)] public byte rightStickX;
            [FieldOffset(4)] public byte rightStickY;
            [FieldOffset(5)] public byte buttons0;
            [FieldOffset(6)] public byte buttons1;
            [FieldOffset(7)] public byte buttons2;
            public FourCC format => new FourCC('H', 'I', 'D');
        }

        [Test]
        public void TheDualSensesPsButtonAndOptionsPause()
        {
            var ds = InputSystem.AddDevice<DualSenseGamepadHID>();
            Assert.That(Bindings.HomeButton(ds), Is.Not.Null, "the DualSense layout has the PS button");
            Report(ds);
            Assert.IsFalse(Bindings.PausePressed(ds));
            Report(ds, buttons2: Ps);
            Assert.IsTrue(Bindings.PausePressed(ds), "PS");
            Report(ds, buttons2: Ps);
            Assert.IsFalse(Bindings.PausePressed(ds), "once per press");
            Report(ds);
            Report(ds, buttons1: Options);
            Assert.IsTrue(Bindings.PausePressed(ds), "Options");
        }

        [Test]
        public void ADualShock4sPsButtonPausesToo()
        {
            var d4 = InputSystem.AddDevice<DualShock4GamepadHID>();
            var report = new Ds4UsbReport { reportId = 1, leftStickX = 128, leftStickY = 128, rightStickX = 128, rightStickY = 128 };
            report.buttons0 = DpadNone;
            InputSystem.QueueStateEvent(d4, report);
            InputSystem.Update();
            Assert.IsFalse(Bindings.PausePressed(d4));
            report.buttons2 = Ps;
            InputSystem.QueueStateEvent(d4, report);
            InputSystem.Update();
            Assert.IsTrue(Bindings.PausePressed(d4));
        }

        [Test]
        public void TheTouchpadAndDpadRightAreTheMap()
        {
            var ds = InputSystem.AddDevice<DualSenseGamepadHID>();
            Report(ds);
            Assert.IsFalse(Bindings.MapPadPressed(ds));
            Report(ds, buttons2: Touchpad);
            Assert.IsTrue(Bindings.MapPadPressed(ds), "a touchpad click");
            Report(ds);
            Assert.IsFalse(Bindings.MapPadPressed(ds));
            Report(ds, dpad: DpadRight);
            Assert.IsTrue(Bindings.MapPadPressed(ds), "D-pad right");
        }

        [Test]
        public void APlainGamepadHasNoPsButton()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            Assert.That(Bindings.HomeButton(pad), Is.Null);
            Press(pad.startButton);
            Assert.IsTrue(Bindings.PausePressed(pad), "Start still pauses");
            Assert.IsFalse(Bindings.PausePressed(null));
            Assert.IsFalse(Bindings.MapPadPressed(null));
        }

        [Test]
        public void WaitingListsOnlyRowsNothingReads()
        {
            // the rows the ride now applies leave Waiting; the browser-only ones say so instead
            string[] applied =
            {
                "camera", "speedLines", "fpVignette", "goggleStrength", "lookSens", "invertLookY", "padGyro", "gyroSens", "reduceMotion",
                "music",
            };
            foreach (var k in applied)
                Assert.That(SettingsScreen.Waiting.ContainsKey(k), Is.False, k);
            foreach (var k in new[] { "cachePacks", "keepBuiltData", "built-clear" })
            {
                Assert.That(SettingsScreen.NotNeeded.ContainsKey(k), Is.True, k);
                Assert.That(SettingsRows.ById(k), Is.Not.Null, $"{k} is still a row, saved for TS");
            }
            string[] waiting = { "sfx", "outfit.preset", "outfit.jacket", "outfit.pants", "outfit.helmet", "outfit.gloves", "outfit.board" };
            Assert.That(SettingsScreen.Waiting.Keys, Is.EquivalentTo(waiting));
        }
    }
}
