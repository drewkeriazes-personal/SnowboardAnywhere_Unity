using NUnit.Framework;

namespace SnowboardAnywhere.Game.DualSense.Tests
{
    /// <summary>Gyro look and the touchpad swipe from the DualSense reports, against TS sim/Controls.ts readPad.</summary>
    public class PadExtrasTests
    {
        const double Dt = 1 / 60.0;

        static DsInput Report(double pitch = 0, double yaw = 0, bool touch = false, int x = 0)
        {
            var i = new DsInput();
            i.gyro[0] = pitch; i.gyro[1] = yaw;
            i.touchActive = touch; i.touchX = x;
            return i;
        }

        [Test]
        public void YawTurnsTheLookAtTsRateAndHoldsFreeLook()
        {
            var p = new PadExtras { Gyro = true };
            p.Frame(Dt, Report(yaw: 31.5));
            // (31.5 - 1.5) deg/s over 1/60 s, at 1/0.003 px per radian, turning the view left for a positive yaw
            Assert.That(p.Dx, Is.EqualTo(-30 * Dt * System.Math.PI / 180 / 0.003).Within(1e-9));
            Assert.That(p.Dy, Is.EqualTo(0));
            Assert.That(p.Looking, Is.True);
            for (int f = 0; f < 23; f++) p.Frame(Dt, Report());
            Assert.That(p.Looking, Is.True, "held 0.4 s");
            p.Frame(Dt, Report());
            p.Frame(Dt, Report());
            Assert.That(p.Looking, Is.False, "then let go");
        }

        [Test]
        public void GyroSpeedScalesAndInvertYFlipsPitch()
        {
            var a = new PadExtras { Gyro = true };
            var b = new PadExtras { Gyro = true, GyroSpeed = 2, InvertY = true };
            a.Frame(Dt, Report(pitch: 21.5));
            b.Frame(Dt, Report(pitch: 21.5));
            Assert.That(a.Dy, Is.LessThan(0));
            Assert.That(b.Dy, Is.EqualTo(-2 * a.Dy).Within(1e-12));
        }

        [Test]
        public void DeadBandAndDriftGiveNoLook()
        {
            var p = new PadExtras { Gyro = true };
            p.Frame(Dt, Report(yaw: 1.4));
            Assert.That(p.Dx, Is.EqualTo(0), "under the 1.5 deg/s dead band");
            // a constant 3 deg/s drift is learnt away: after a while it no longer turns the view
            for (int f = 0; f < 600; f++) p.Frame(Dt, Report(yaw: 3));
            Assert.That(p.Dx, Is.EqualTo(0));
            Assert.That(p.Looking, Is.False);
        }

        [Test]
        public void GyroOffGivesNoLook()
        {
            var p = new PadExtras();
            p.Frame(Dt, Report(yaw: 90));
            Assert.That(p.Dx, Is.EqualTo(0));
            Assert.That(p.Looking, Is.False);
        }

        [Test]
        public void NaNRateGivesNoLook()
        {
            var p = new PadExtras { Gyro = true };
            p.Frame(Dt, Report(yaw: double.NaN));
            Assert.That(p.Dx, Is.EqualTo(0));
            p.Frame(Dt, Report(yaw: 31.5));
            Assert.That(p.Dx, Is.Not.EqualTo(0), "the bias is not poisoned");
        }

        [Test]
        public void UnpluggedMidTurnLetsGoOfFreeLook()
        {
            var p = new PadExtras { Gyro = true };
            p.Frame(Dt, Report(yaw: 60));
            Assert.That(p.Looking, Is.True);
            for (int f = 0; f < 30; f++) p.Frame(Dt, null);
            Assert.That(p.Looking, Is.False);
            Assert.That(p.Dx, Is.EqualTo(0));
        }

        [Test]
        public void AQuickSwipeChangesCameraOnceWithGyroLookOff()
        {
            var p = new PadExtras();
            p.Frame(Dt, Report(touch: true, x: 200));
            Assert.That(p.Cycle, Is.False);
            int cycles = 0;
            for (int f = 1; f <= 20; f++) { p.Frame(Dt, Report(touch: true, x: 200 + f * 60)); if (p.Cycle) cycles++; }
            Assert.That(cycles, Is.EqualTo(1), "one per swipe");
            p.Frame(Dt, Report());
            p.Frame(Dt, Report(touch: true, x: 1700));
            for (int f = 1; f <= 20; f++) { p.Frame(Dt, Report(touch: true, x: 1700 - f * 60)); if (p.Cycle) cycles++; }
            Assert.That(cycles, Is.EqualTo(2), "a new touch swipes again, either way");
        }

        [Test]
        public void ASlowDragDoesNotChangeCamera()
        {
            var p = new PadExtras();
            p.Frame(Dt, Report(touch: true, x: 100));
            // 600 across over a second: past 550 only after the 0.6 s window
            for (int f = 1; f <= 60; f++) { p.Frame(Dt, Report(touch: true, x: 100 + f * 10)); Assert.That(p.Cycle, Is.False); }
        }

        [Test]
        public void ALostDeviceEndsTheSwipe()
        {
            var p = new PadExtras();
            p.Frame(Dt, Report(touch: true, x: 100));
            p.Frame(Dt, null);
            // the next touch starts a new swipe from where it lands, so this jump is not a swipe
            p.Frame(Dt, Report(touch: true, x: 1500));
            Assert.That(p.Cycle, Is.False);
        }
    }
}
