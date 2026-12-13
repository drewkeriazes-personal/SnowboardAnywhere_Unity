using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The ride HUD's pieces that follow the rider (TS RideFrame): the press meter over the head (first person: low in the
    /// middle; free fly: none), the key hints for what the rider is doing, the one-time key layout note, and the peak and
    /// town names on the horizon with Settings > Peak names and the storm. Each frame is the shipped one: the ride frame,
    /// the camera, then the HUD frame. Play mode, needs packs/vail.
    /// </summary>
    public sealed class HudRideTests
    {
        const float Dt = 1f / 60;
        App _app;

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        /// <summary>the menu, then RIDE on Free ride with the app's own loop off (the test runs the frames)</summary>
        IEnumerator Boot(bool keysNote = false)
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
            _app.enabled = false;
            if (keysNote) _app.Settings["keysNote"] = true;
            _app.Menu.Pick(Mode.free);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            yield return null; // the HUD lays out
        }

        RideSession Session => _app.Rides.Session;
        PressMeter Meter => _app.Hud.pressMeter;

        void Frame(float dt = Dt)
        {
            _app.Rides.Step(dt, new Sim.Input());
            _app.Scene.LateFrame(dt, RideView.Riding);
            _app.Rides.HudFrame(dt);
        }

        /// <summary>a held press as the sim leaves it, on top of a normal frame</summary>
        void Press(double balance, double dir)
        {
            Frame();
            var r = Session.Rider;
            r.Pressing = true; r.PressBalance = balance; r.PressDir = dir;
            _app.Rides.HudFrame(Dt);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator PressMeterOverTheHead()
        {
            yield return Boot();
            for (int i = 0; i < 5; i++) Frame();
            Assert.False(Meter.Visible, "no press, no meter");
            Press(0.4, 1);
            Assert.True(Meter.Visible, "a press shows it");
            Assert.AreEqual(20, Meter.NeedleDegrees, 1e-4, "the needle at the balance, 50 degrees at full");
            Assert.True(Meter.CrossAtTop, "the nose is loaded: the cross at the top");
            Assert.True(_app.Scene.Driver.Eye(out var eye));
            var v = Camera.main.WorldToViewportPoint(eye + Vector3.up * 0.4f);
            var size = _app.Hud.el.layout.size;
            var bottom = Meter.Position + new Vector2((8 + 0.8f * 38) * 1.7f, 100 * 1.7f);
            Assert.AreEqual(v.x * size.x, bottom.x, 1, "its bottom centre 0.4 m over the head");
            Assert.AreEqual((1 - v.y) * size.y, bottom.y, 1);

            _app.Scene.Rig.mode = CameraMode.fp;
            Press(-3, 1);
            Assert.AreEqual(-55, Meter.NeedleDegrees, 1e-4, "a runaway clamps at 1.1");
            bottom = Meter.Position + new Vector2((8 + 0.8f * 38) * 1.7f, 100 * 1.7f);
            Assert.AreEqual(size.x * 0.5f, bottom.x, 1, "first person: low in the middle");
            Assert.AreEqual(size.y * 0.78f, bottom.y, 1);

            _app.Scene.Rig.mode = CameraMode.free;
            Press(0.2, 1);
            Assert.False(Meter.Visible, "not in free fly");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheNeedleStaysWhereThePressWasLost()
        {
            yield return Boot();
            Press(0.9, -1);
            Assert.False(Meter.CrossAtTop, "the tail loaded: the cross at the bottom");
            Session.Rider.Pressing = false;
            Session.Rider.PressBalance = 0; // as the sim's end of a press
            _app.Rides.HudFrame(Dt);
            Assert.False(Meter.Visible, "fading out");
            Assert.AreEqual(45, Meter.NeedleDegrees, 1e-4, "the needle where the press was lost, not back at the middle");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator HintsFollowTheRider()
        {
            yield return Boot();
            Frame();
            StringAssert.Contains("steer", _app.Hud.hintsText, "on the snow: the riding keys");
            StringAssert.DoesNotContain("unstrap", _app.Hud.hintsText);
            Session.Rider.OnGround = false;
            _app.Rides.HudFrame(0.1f);
            StringAssert.Contains("steer", _app.Hud.hintsText, "redrawn at 4 Hz, not every frame");
            Session.Rider.OnGround = false;
            _app.Rides.HudFrame(0.2f);
            StringAssert.Contains("front flip", _app.Hud.hintsText, "in the air: the trick keys");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator KeysNoteShowsOnce()
        {
            yield return Boot(keysNote: true);
            Frame();
            StringAssert.StartsWith($"<b>{KeyHints.KeysNote}</b>\n", _app.Hud.hintsText, "the note over the hints");
            Assert.False(_app.Settings.on("keysNote"), "cleared, so the next session does not show it");
            for (int i = 0; i < 26; i++) { Session.Rider.OnGround = true; _app.Rides.HudFrame(1); }
            StringAssert.DoesNotContain(KeyHints.KeysNote, _app.Hud.hintsText, "gone after 25 s");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator LabelsFollowTheSetting()
        {
            yield return Boot();
            // look along the horizon toward the most labels: the eight headings, the one showing most
            int best = 0, heading = 0;
            double x = Session.Rider.X, y = Session.Rider.Y;
            void Face(int i)
            {
                Session.Place(x, y, i * Mathf.PI / 4, false);
                for (int f = 0; f < 4; f++) Frame();
            }
            for (int i = 0; i < 8; i++)
            {
                Face(i);
                if (_app.Hud.Horizon.ShownCount > best) (best, heading) = (_app.Hud.Horizon.ShownCount, i);
            }
            Assert.Greater(best, 0, "Vail's peaks and towns show on the horizon");
            TestContext.WriteLine($"most labels in one view: {best}, heading {heading * 45} deg");
            Face(heading);
            _app.Settings["showLabels"] = false;
            Frame();
            Assert.AreEqual(0, _app.Hud.Horizon.ShownCount, "Settings > Peak names off");
            _app.Settings["showLabels"] = true;
            _app.Settings["clouds"] = "storm";
            _app.Scene.ApplySettings(_app.Settings, "clouds");
            Frame();
            Assert.True(_app.Scene.Storm);
            Assert.AreEqual(0, _app.Hud.Horizon.ShownCount, "hidden in a storm");
        }
    }
}
