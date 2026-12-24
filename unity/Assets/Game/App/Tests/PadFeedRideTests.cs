using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.DualSense;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>a DualSense that is always live, keeping the last rumble, lightbar and triggers it was sent</summary>
    sealed class PadRecorder : IPadOutput
    {
        public double Strong, Weak;
        public byte[] Light, Left, Right;
        public bool Connected => true;
        public bool Live => true;
        public void SetRumble(double s, double w) { Strong = s; Weak = w; }
        public void SetLight(byte[] rgb) => Light = (byte[])rgb.Clone();
        public void SetTriggers(byte[] l, byte[] r) { Left = l; Right = r; }
        public void Flush() { }
    }

    /// <summary>
    /// The ride feeds the controller (TS RideFrame's padFx.update, PausedState's idle, Session's settings): on the menu
    /// the lightbar shows the lens and the triggers are off; riding, they stiffen where the bite starts (Classic: R2 clicks) and the settings set the rumble, triggers and
    /// lightbar; free fly and unstrapping let the triggers go; the pause menu stills the rumble; Outrun's monster turns the
    /// lightbar red as it closes and its footfalls rumble a stopped rider. A recorder stands in for the DualSense
    /// (DualSenseService never polls in batchmode). Play mode, needs packs/vail.
    /// </summary>
    public sealed class PadFeedRideTests
    {
        const double Dt = 1.0 / 60;
        static readonly byte[] Off = DualSenseReports.TriggerOff(), Click = DualSenseReports.TriggerWeapon(2, 4, 3),
            Dig = DualSenseReports.TriggerFeedback(8, 4, 7);

        App _app;
        PadRecorder _pad;
        IPadOutput _was;

        [SetUp]
        public void Fake()
        {
            App.TestProfile = true; // the TS default settings, nothing saved (BUG-202)
            _was = DualSenseService.Feedback.pad;
            _pad = new PadRecorder();
            DualSenseService.Feedback.pad = _pad;
        }

        [TearDown]
        public void Restore()
        {
            DualSenseService.Feedback.pad = _was;
            App.TestProfile = false;
        }

        IEnumerator Boot()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (_app.Menu == null || !_app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
        }

        void Ride(Mode m)
        {
            _app.Menu.Pick(m);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State, $"RIDE on {m} rides");
        }

        void Steps(int n, Sim.Input input = null)
        {
            for (int i = 0; i < n; i++) _app.Rides.Step(Dt, input ?? new Sim.Input());
        }

        void Set(string key, object value)
        {
            _app.Settings[key] = value;
            _app.Rides.ApplySettings(key);
        }

        /// <summary>the lightbar for the lens on the ride camera (TS dims the swatch to 0.55)</summary>
        byte[] LensLight()
        {
            int c = Lenses.Swatch(Object.FindAnyObjectByType<GoggleLens>().Worn);
            byte Dim(int shift) => (byte)System.Math.Round(((c >> shift) & 0xff) * 0.55, System.MidpointRounding.AwayFromZero);
            return new[] { Dim(16), Dim(8), Dim(0) };
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheRideFeedsThePad()
        {
            yield return Boot();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(LensLight(), _pad.Light, "on the menu the lightbar shows the lens");
            Assert.AreEqual(Off, _pad.Left, "and the triggers are off");
            Assert.AreEqual(Off, _pad.Right);

            _app.enabled = false; // the test runs the ride frames itself
            Ride(Mode.free);
            var rides = _app.Rides;
            var r = rides.Session.Rider;
            Steps(2);
            Assert.AreEqual(Off, _pad.Right, "adaptive triggers are off by default (TS)");
            Set("padTriggers", true);
            Steps(2);
            Assert.AreEqual(Dig, _pad.Left, "riding, both stiffen where the bite starts");
            Assert.AreEqual(Dig, _pad.Right);
            Set("snowTriggers", "classic");
            Steps(2);
            Assert.AreEqual(Click, _pad.Right, "Classic: R2 clicks near the top");

            DualSenseService.Feedback.Pulse(1, 1, 1);
            Steps(1);
            Assert.That(_pad.Strong, Is.EqualTo(0.8).Within(1e-9), "rumble at the default Vibration strength");
            rides.OpenPause();
            _app.enabled = true; // one frame of the app's own: the pause menu is up
            yield return null;
            _app.enabled = false;
            Assert.AreEqual((0.0, 0.0), (_pad.Strong, _pad.Weak), "paused: no rumble");
            Assert.AreEqual(Off, _pad.Left, "and the triggers off");
            Assert.AreEqual(Off, _pad.Right);
            _app.Pause.Hide();

            Set("rumble", false);
            DualSenseService.Feedback.Pulse(1, 1, 1);
            Steps(1);
            Assert.AreEqual((0.0, 0.0), (_pad.Strong, _pad.Weak), "Vibration off");
            Set("rumble", true);
            Set("padLightbar", false);
            Steps(1);
            Assert.AreEqual(new byte[3], _pad.Light, "Lightbar off: dark");
            Set("padLightbar", true);

            r.StrapState = StrapState.Off;
            Steps(1);
            Assert.AreEqual(Off, _pad.Right, "unstrapping: not riding, the triggers let go");
            r.StrapInNow();
            Steps(1);
            Assert.AreEqual(Click, _pad.Right, "strapped in again");

            _app.enabled = true; // the ride camera is made in the app's LateUpdate
            yield return null;
            _app.enabled = false;
            _app.Scene.Rig.EnterFree();
            Steps(1);
            Assert.AreEqual(Off, _pad.Right, "free fly: off the rider, the triggers let go");
            _app.BackToMenu();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheMonsterReachesThePad()
        {
            yield return Boot();
            _app.enabled = false;
            _app.Rides.OutrunSeed = 1;
            Ride(Mode.outrun);
            var o = _app.Rides.Outrun;
            var r = _app.Rides.Session.Rider;
            var brake = new Sim.Input { Brake = true };
            double stoppedStrong = 0;
            bool red = false;
            var lens = LensLight();
            for (int frame = 0; frame < 60 * 120 && o.phase != OutrunPhase.caught && !(red && stoppedStrong > 0); frame++)
            {
                Steps(1, brake);
                if (o.phase != OutrunPhase.chase) continue;
                if (r.Speed < 1 && !r.IsOnFoot) stoppedStrong = System.Math.Max(stoppedStrong, _pad.Strong);
                if (o.dist < 60) red |= _pad.Light[0] > lens[0] && _pad.Light[1] < lens[1];
            }
            Assert.True(red, "the lightbar pulses red as the monster closes");
            Assert.Greater(stoppedStrong, 0, "its footfalls rumble a stopped rider");
            _app.BackToMenu();
        }
    }
}
