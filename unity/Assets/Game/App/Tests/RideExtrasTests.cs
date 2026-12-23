using System.Collections;
using System.Collections.Generic;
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
    /// The settings that were saved but did nothing now reach the ride, through Settings' own apply and the shipped
    /// frame (the ride frame, the camera, the HUD frame): Reduce motion stills the camera shake, the first person shake,
    /// the speed lines and the menus; look speed and invert look Y reach the ride camera; the speed lines show at speed
    /// and not in free fly; the first person goggles show with FP goggles in first person only. Each check adds to one
    /// list, so a run shows every case that failed. Play mode, needs packs/vail.
    /// </summary>
    public sealed class RideExtrasTests
    {
        const float Dt = 1f / 60;
        App _app;
        readonly List<string> _failed = new List<string>();

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        void Check(bool ok, string what)
        {
            if (!ok) _failed.Add(what);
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
            _app.enabled = false;
            _app.Menu.Pick(Mode.free);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            yield return null;
        }

        void Set(string key, object value)
        {
            _app.Settings[key] = value;
            _app.SettingChanged(key);
        }

        void Frame(double speed = -1)
        {
            _app.Rides.Step(Dt, new Sim.Input());
            if (speed >= 0) _app.Rides.Session.Rider.Speed = speed;
            _app.Scene.LateFrame(Dt, RideView.Riding);
            _app.Rides.HudFrame(Dt);
        }

        CameraRig Rig => _app.Scene.Rig;

        [UnityTest, Timeout(900000)]
        public IEnumerator SavedSettingsReachTheRide()
        {
            yield return Boot();
            Frame();

            // Reduce motion: off, the shakes are the settings'; on, all still, and the menus' root says so
            Set("camShake", true);
            Set("fpShake", 0.5);
            Set("speedLines", true);
            Frame();
            Check(Rig.grindCam, "the grind camera on by default");
            Check(Rig.camShake && Mathf.Approximately(Rig.fpShake, 0.5f), "shake as set without Reduce motion");
            Set("reduceMotion", true);
            Frame(30);
            Check(!Rig.grindCam, "Reduce motion: no grind camera");
            Check(!Rig.camShake, "Reduce motion: no camera shake");
            Check(Rig.fpShake == 0, "Reduce motion: no first person shake");
            Check(_app.Hud.speedLines.lines.Strength == 0, "Reduce motion: no speed lines");
            Check(_app.Menu.el.parent.ClassListContains("reduce-motion"), "Reduce motion: the menus stop animating");
            Set("reduceMotion", false);
            Check(!_app.Menu.el.parent.ClassListContains("reduce-motion"), "and animate again");

            // the speed lines: at speed, not below 18 m/s, not in free fly
            Frame(30);
            Check(_app.Hud.speedLines.lines.Strength == 1, $"speed lines at 30 m/s (got {_app.Hud.speedLines.lines.Strength})");
            Frame(10);
            Check(_app.Hud.speedLines.lines.Strength == 0, "none at 10 m/s");
            _app.Scene.RideCamera.SetMode(CameraMode.free);
            Frame(30);
            Check(_app.Hud.speedLines.lines.Strength == 0, "none in free fly");
            Set("speedLines", false);
            _app.Scene.RideCamera.SetMode(CameraMode.chase);
            Frame(30);
            Check(_app.Hud.speedLines.lines.Strength == 0, "none with the setting off");

            // look speed and invert look Y onto the ride camera
            Set("lookSens", 2.0);
            Set("invertLookY", true);
            Frame();
            var cam = _app.Scene.RideCamera;
            Check(cam.LookSpeed == 2 && cam.InvertLookY, "look speed and invert look Y reach the camera");

            // the goggles: in first person with FP goggles, the frame at 0.5 + 0.5 * strength; the effects without it
            var goggles = _app.Hud.goggles;
            Set("fpVignette", true);
            Set("goggleStrength", 0.4);
            _app.Scene.RideCamera.SetMode(CameraMode.fp);
            Frame();
            double opacity = goggles.fx.FrameOpacity;
            Check(Mathf.Approximately((float)opacity, 0.7f), $"the frame shows in first person (got {opacity})");
            Check(goggles.el.style.display == DisplayStyle.Flex, "the goggles are drawn");
            Set("fpVignette", false);
            Frame();
            Check(goggles.fx.FrameOpacity == 0 && goggles.fx.Shown, "FP goggles off: no frame, the lens effects still run");
            _app.Scene.RideCamera.SetMode(CameraMode.helmet);
            Set("fpVignette", true);
            Frame();
            Check(goggles.fx.FrameOpacity == 0 && !goggles.fx.Shown, "the helmet cam has no goggles");

            Assert.That(_failed, Is.Empty, string.Join("\n", _failed));
        }
    }
}
