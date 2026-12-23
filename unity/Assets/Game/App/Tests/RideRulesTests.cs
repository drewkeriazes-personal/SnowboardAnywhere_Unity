using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// What only the production ride can show of the rules on top of the modes (TS RidingState, YetiEgg.ts): C's camera
    /// becomes Settings > Default camera (RideFlow's camera watch and the App's setting), and ducking the boundary rope
    /// wakes the out of bounds yeti (its setting on Every time), drawn and toasted, until the menu sends it away. The rules themselves
    /// are dotnet's (Ride.Tests, YetiEggCheckTests); this is their wiring, in one boot. Play mode, on the GPU, needs
    /// packs/vail.
    /// </summary>
    public sealed class RideRulesTests
    {
        const double Dt = 1.0 / 60;

        // the TS default settings and a fresh saves folder, not this machine's, and nothing saved (BUG-202)
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        static App _app;

        static IEnumerator Boot()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(_app, "Main.unity has an App");
            float t0 = Time.realtimeSinceStartup;
            while (_app.Menu == null || !_app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
        }

        static void Ride(Mode m)
        {
            _app.Menu.Pick(m);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State, $"RIDE on {m} rides");
        }

        static void Steps(int n)
        {
            for (int i = 0; i < n; i++) _app.Rides.Step(Dt, new Sim.Input());
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheCycledCameraIsTheDefaultAndTheRopeWakesTheYeti()
        {
            yield return Boot();

            // the app's own frames: C saves the camera it cycles to (TS RidingState); free fly does not
            Ride(Mode.free);
            Assert.AreEqual("chase", _app.Settings.str("camera"), "TS's default camera");
            while (_app.Scene.Rig == null) yield return null;
            yield return null; // the ride has seen the rig
            var rig = _app.Scene.Rig;
            Assert.AreEqual(CameraMode.chase, rig.mode, "the ride starts in the default camera");
            rig.Frame((float)Dt, new CameraInput { cycle = true });
            yield return null;
            Assert.AreEqual(CameraMode.close, rig.mode);
            Assert.AreEqual("close", _app.Settings.str("camera"), "C's pick is the default now");
            rig.Frame((float)Dt, new CameraInput { fly = true });
            yield return null;
            Assert.AreEqual(CameraMode.free, rig.mode);
            Assert.AreEqual("close", _app.Settings.str("camera"), "free fly is never the default");
            rig.Frame((float)Dt, new CameraInput { fly = true });
            yield return null;
            Assert.False(_app.Scene.Detached, "out of free fly, so the yeti tracks the rider");

            // the test steps the ride from here, so the rider is only where it is placed
            _app.enabled = false;
            var rides = _app.Rides;
            var egg = rides.Egg;
            Assert.NotNull(egg.dice, "Vail has a boundary");
            _app.Settings["yeti"] = "always";
            _app.SettingChanged("yeti");
            Assert.AreEqual(1, egg.dice.odds, "Settings > Yeti > Every time, picked mid-ride");
            RunOptions.Current.Apply(new[] { "-yetiodds", "0" }, true);
            Assert.AreEqual(0, egg.dice.odds, "-yetiodds is live, and wins");
            RunOptions.Current.Reset("yetiodds");
            Assert.AreEqual(1, egg.dice.odds, "reset: the setting's again");
            var (inX, inY, outX, outY) = RopeCrossing(_app.Scene.Boundary);
            var session = rides.Session;
            session.Place(inX, inY, 0, false);
            Steps(1);
            Assert.False(egg.on, "in bounds: asleep");
            session.Place(outX, outY, 0, false);
            Steps(1);
            Assert.AreEqual(Crossed.hit, egg.last, "over the rope, at odds 1: a hit");
            Assert.True(egg.on, "the yeti chases");
            Assert.Greater(rides.YetiMonsters.Shown, 0, "and is drawn");
            StringAssert.Contains(YetiEgg.OOB_TOAST, _app.Hud.el.Q<Label>("toast").text, "the toast says so");
            long puffs = _app.Scene.Puffs.Emitted;
            int yetis = egg.sim.monsters.Count;
            _app.BackToMenu();
            Assert.False(egg.on, "back to the menu: it is gone");
            Assert.AreEqual(puffs + 60 * yetis, _app.Scene.Puffs.Emitted, "in a cloud of snow (TS YetiEgg.end)");
            egg.end();
            Assert.AreEqual(puffs + 60 * yetis, _app.Scene.Puffs.Emitted, "once");
            Assert.AreEqual(0, rides.YetiMonsters.Shown, "and so is its view");
        }

        /// <summary>two points 5 m either side of the middle of a roped span: (in, out)</summary>
        static (double, double, double, double) RopeCrossing(Boundary b)
        {
            for (int ri = 0; ri < b.rings.Length; ri++)
            {
                var ring = b.rings[ri];
                int n = ring.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    double ex = ring[2 * j] - ring[2 * i], ey = ring[2 * j + 1] - ring[2 * i + 1], len = System.Math.Sqrt(ex * ex + ey * ey);
                    if (b.open[ri][i] != 0 || len < 4) continue;
                    double mx = ring[2 * i] + ex / 2, my = ring[2 * i + 1] + ey / 2, nx = ey / len * 5, ny = -ex / len * 5;
                    if (b.crossing(mx - nx, my - ny, mx + nx, my + ny) > 0) return (mx - nx, my - ny, mx + nx, my + ny);
                    if (b.crossing(mx + nx, my + ny, mx - nx, my - ny) > 0) return (mx + nx, my + ny, mx - nx, my - ny);
                }
            }
            Assert.Fail("no roped span");
            return default;
        }
    }
}
