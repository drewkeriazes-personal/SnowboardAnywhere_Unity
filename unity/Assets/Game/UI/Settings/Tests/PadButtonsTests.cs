using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The pause and map buttons the ride and the map read (TS PAUSE_BUTTONS, DEFAULT_PAD.map), pressed on virtual pads:
    /// Options and the PS button pause, D-pad right and a touchpad click open or close the map, and a plain gamepad has no
    /// PS or touchpad button to read.
    /// </summary>
    public sealed class PadButtonsTests : InputTestFixture
    {
        [Test]
        public void TheDualSensesPsButtonAndOptionsPause()
        {
            var ds = InputSystem.AddDevice<DualSenseGamepadHID>();
            Assert.That(Bindings.HomeButton(ds), Is.Not.Null, "the DualSense layout has the PS button");
            Assert.IsFalse(Bindings.PausePressed(ds));
            Press(ds.playStationButton);
            Assert.IsTrue(Bindings.PausePressed(ds), "PS");
            Release(ds.playStationButton);
            Assert.IsFalse(Bindings.PausePressed(ds), "once per press");
            Press(ds.startButton);
            Assert.IsTrue(Bindings.PausePressed(ds), "Options");
        }

        [Test]
        public void ADualShock4sPsButtonPausesToo()
        {
            var d4 = InputSystem.AddDevice<DualShock4GamepadHID>();
            Press(d4.playStationButton);
            Assert.IsTrue(Bindings.PausePressed(d4));
        }

        [Test]
        public void TheTouchpadAndDpadRightAreTheMap()
        {
            var ds = InputSystem.AddDevice<DualSenseGamepadHID>();
            Assert.IsFalse(Bindings.MapPadPressed(ds));
            Press(ds.touchpadButton);
            Assert.IsTrue(Bindings.MapPadPressed(ds), "a touchpad click");
            Release(ds.touchpadButton);
            Assert.IsFalse(Bindings.MapPadPressed(ds));
            Press(ds.dpad.right);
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
            foreach (var k in new[] { "camera", "speedLines", "fpVignette", "goggleStrength", "lookSens", "invertLookY", "padGyro", "gyroSens", "reduceMotion", "music" })
                Assert.That(SettingsScreen.Waiting.ContainsKey(k), Is.False, k);
            foreach (var k in new[] { "cachePacks", "keepBuiltData", "built-clear" })
            {
                Assert.That(SettingsScreen.NotNeeded.ContainsKey(k), Is.True, k);
                Assert.That(SettingsRows.ById(k), Is.Not.Null, $"{k} is still a row, saved for TS");
            }
            Assert.That(SettingsScreen.Waiting.Keys, Is.EquivalentTo(new[] { "sfx", "outfit.preset", "outfit.jacket", "outfit.pants", "outfit.helmet", "outfit.gloves", "outfit.board" }));
        }
    }
}
