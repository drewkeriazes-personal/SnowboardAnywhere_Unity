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
    /// The ride HUD's pieces that follow the rider (TS RideFrame): where the press meter sits (over the head; first person:
    /// low in the middle; free fly: none), and the peak and town names on the horizon with Settings > Peak names and the
    /// storm. Each frame is the shipped one: the ride frame, the camera, then the HUD frame. What the meter and the key
    /// hints show is tested without Unity (Hud.Tests' BalanceMeterTests, RideHintsTests). Play mode, needs packs/vail.
    /// </summary>
    public sealed class HudRideTests
    {
        const float Dt = 1f / 60;
        App _app;

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        /// <summary>the menu, then RIDE on Free ride with the app's own loop off (the test runs the frames)</summary>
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
            _app.enabled = false;
            _app.Menu.Pick(Mode.free);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            yield return null; // the HUD lays out
        }

        RideSession Session => _app.Rides.Session;
        BalanceMeterState Meter => _app.Hud.balance.State;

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
        public IEnumerator TheBalanceMeterIsOverTheHead()
        {
            yield return Boot();
            for (int i = 0; i < 5; i++) Frame();
            Assert.False(Meter.Visible, "no press, no meter");
            Press(0.4, 1);
            Assert.True(Meter.Visible, "a press shows it");
            Assert.True(_app.Scene.Driver.Eye(out var eye));
            var v = Camera.main.WorldToViewportPoint(eye + Vector3.up * 0.4f);
            var size = _app.Hud.el.layout.size;
            Assert.AreEqual(v.x * size.x, Meter.X, 1, "its bottom centre 0.4 m over the head");
            Assert.AreEqual((1 - v.y) * size.y, Meter.Y, 1);

            _app.Scene.Rig.mode = CameraMode.fp;
            for (int i = 0; i < 60; i++) Press(-0.3, 1); // it eases over
            Assert.AreEqual(size.x * 0.5f, Meter.X, 1, "first person: low in the middle");
            Assert.AreEqual(size.y * 0.78f, Meter.Y, 1);

            _app.Scene.Rig.mode = CameraMode.free;
            for (int i = 0; i < 20; i++) Press(0.2, 1);
            Assert.False(Meter.Visible, "not in free fly");
        }

        /// <summary>the clocks are QuietHudTests'; here, that the words on the screen follow them, the setting and the clean view</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator TheQuietHudFadesTheLineAndTheHints()
        {
            yield return Boot();
            VisualElement line = _app.Hud.el.Q("hud"), hints = _app.Hud.el.Q("help");
            _app.Settings["hud"] = "full";
            Frame();
            yield return null;
            Assert.AreEqual((1f, 1f), (line.resolvedStyle.opacity, hints.resolvedStyle.opacity), "Full: all up");
            _app.Settings["hud"] = "quiet";
            // off the snow at speed: no stop and no news, so the line's 4 s run out
            var r = Session.Rider;
            for (int i = 0; i < 6 * 60; i++) { r.OnGround = false; r.IsOnFoot = false; r.Speed = 12; _app.Rides.HudFrame(Dt); }
            yield return null;
            Assert.AreEqual(Visibility.Hidden, line.resolvedStyle.visibility, "Quiet: the line gone");
            Assert.AreEqual(Visibility.Visible, hints.resolvedStyle.visibility, "the keys still up in the first minute");
            _app.Hud.el.AddToClassList("clean");
            yield return null;
            Assert.AreEqual(Visibility.Hidden, hints.resolvedStyle.visibility, "the replay viewer's clean view still hides them");
            _app.Hud.el.RemoveFromClassList("clean");
            _app.Settings["hud"] = "full";
            _app.Rides.HudFrame(Dt);
            yield return null;
            Assert.AreEqual(Visibility.Visible, line.resolvedStyle.visibility, "Full again");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheSnowStandsInTheCornerAndTheFrameRateFollowsItsSetting()
        {
            yield return Boot();
            for (int i = 0; i < 10; i++) Frame();
            yield return null;
            VisualElement snow = _app.Hud.el.Q("snow"), line = _app.Hud.el.Q("hud"), fps = _app.Hud.el.Q("fps");
            Assert.True(_app.Hud.snow.Shown, "on the snow");
            Assert.AreEqual(Session.Rider.Snow.kind.ToString().ToUpperInvariant(), snow.Q<Label>("name").text);
            Assert.LessOrEqual(line.worldBound.yMax, snow.worldBound.yMin + 1, "the height's text over it");
            Assert.AreEqual(DisplayStyle.None, fps.resolvedStyle.display, "no frame rate until it is asked for");
            _app.Settings["showFps"] = true;
            _app.Settings["riderHud"] = "off";
            Frame();
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, fps.resolvedStyle.display);
            StringAssert.EndsWith(" fps", ((Label)fps).text);
            Assert.False(_app.Hud.snow.Shown, "Rider HUD off: no snow either");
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
