using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The rules on top of the modes, in the production ride (TS modes/Modes.ts, YetiEgg.ts): Settings > Gameplay > Time
    /// trials puts the gates out in Free ride and T goes to the nearest course start; ducking the boundary rope wakes the
    /// out of bounds yeti (odds set to 1) with its toast, and going back to the menu sends it away; Outrun's boost key
    /// burns adrenaline for the boost, which the rider and the camera feel and a new run starts without; and C's camera becomes the default camera. Play mode, on the
    /// GPU, needs packs/vail.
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

        /// <summary>the rider 150 m across the slope, so a T that moves the rider shows (the start can sit by a course's gate)</summary>
        static void AwayFromTheStart()
        {
            var r = _app.Rides.Session.Rider;
            _app.Rides.Session.Place(r.X + 150, r.Y, r.Heading, false);
        }

        static void SetTrials(bool on)
        {
            _app.Settings["timeTrials"] = on;
            _app.Rides.ApplySettings("timeTrials");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TimeTrialsSettingAndTheTKey()
        {
            yield return Boot();
            Ride(Mode.free);
            var rides = _app.Rides;
            var r = rides.Session.Rider;
            Assert.False(rides.TrialsOn, "off by default");
            Assert.False(_app.Scene.Trial.Enabled, "no gates in Free ride by default");
            AwayFromTheStart();
            double x0 = r.X, y0 = r.Y;
            rides.TrialKey();
            Assert.AreEqual((x0, y0), (r.X, r.Y), "T does nothing while the gates are in");

            SetTrials(true);
            Assert.True(rides.TrialsOn && _app.Scene.Trial.Enabled, "the setting puts the gates out in Free ride");

            var near = rides.Trial.nearestStart(r.X, r.Y);
            Assert.NotNull(near, "Vail has courses");
            rides.TrialKey();
            double back = System.Math.Sqrt(System.Math.Pow(r.X - near.start[0], 2) + System.Math.Pow(r.Y - near.start[1], 2));
            Assert.That(back, Is.EqualTo(6).Within(1e-6), "T: 6 m above the nearest start gate on its line");
            Assert.That(r.Heading, Is.EqualTo(System.Math.Atan2(near.dir[0], near.dir[1])).Within(1e-9), "facing down the course");
            // the app's own frames from here: the rider settles into the gate and the HUD draws
            for (float s = Time.time; Time.time - s < 1;) yield return null;
            Assert.AreNotEqual(TrialState.idle, rides.Trial.state, "the trial arms at the gate in Free ride");
            Assert.AreEqual(DisplayStyle.Flex, _app.Hud.el.Q("trial").style.display.value, "the trial panel shows");

            SetTrials(false);
            Assert.False(rides.TrialsOn || _app.Scene.Trial.Enabled, "off again: the gates go");
            Assert.AreEqual(TrialState.idle, rides.Trial.state, "and the run with them");
            _app.BackToMenu();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator DuckingTheRopeWakesTheYeti()
        {
            yield return Boot();
            _app.enabled = false;
            Ride(Mode.free);
            var rides = _app.Rides;
            var egg = rides.Egg;
            Assert.NotNull(egg.dice, "Vail has a boundary");
            egg.dice.odds = 1;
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
            _app.BackToMenu();
            Assert.False(egg.on, "back to the menu: it is gone");
            Assert.AreEqual(0, rides.YetiMonsters.Shown, "and so is its view");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator OutrunBoost()
        {
            yield return Boot();
            _app.enabled = false;
            SetTrials(true);
            Ride(Mode.outrun);
            var rides = _app.Rides;
            var o = rides.Outrun;
            var r = rides.Session.Rider;
            Assert.True(o.running, "the run is on");
            AwayFromTheStart();
            double x0 = r.X, y0 = r.Y;
            rides.TrialKey();
            Assert.AreEqual((x0, y0), (r.X, r.Y), "T does nothing while Outrun runs");

            rides.BoostKey();
            Assert.False(o.boosting, "no adrenaline, no boost");
            o.adrenaline = Outrun.BOOST_COST;
            rides.BoostKey();
            Assert.True(o.boosting, "the boost key boosts");
            Steps(1);
            Assert.True(r.Boost, "the rider feels it (less drag)");
            Assert.AreEqual(12, _app.Scene.FovBoost, "and the camera widens");

            _app.BackToMenu();
            Ride(Mode.outrun);
            Steps(1);
            Assert.False(r.Boost, "a new run starts without it");
            Assert.AreEqual(0, _app.Scene.FovBoost);
            _app.BackToMenu();
            Ride(Mode.free);
            rides.BoostKey();
            Steps(1);
            Assert.False(r.Boost, "no boost outside Outrun");
            _app.BackToMenu();
        }

        /// <summary>C saves the camera it cycles to as Settings > Default camera (TS RidingState); free fly does not</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator TheCycledCameraIsTheDefault()
        {
            yield return Boot();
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
            _app.BackToMenu();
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
