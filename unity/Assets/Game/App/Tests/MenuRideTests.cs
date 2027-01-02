using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// FEAT-454 (U-71): Main.unity boots to the menu over the live resort with its ghosts, and RIDE starts each mode:
    /// the rider steps away from its start in Free ride, Time trial (the trial arms at its gate) and Outrun (the chase
    /// runs), and Esc's way back reaches the menu each time. FEAT-456 (U-73): the HUD line reads speed, slope and the snow
    /// while riding, the trial and Outrun panels show in their modes, and the HUD clears on the menu. FEAT-455 (U-72): the pause menu stands the ride still. BUG-207: it lets go of the cursor, and its Map opens the map. Play mode, on the GPU, with packs/vail (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class MenuRideTests
    {
        // the TS default settings and a fresh saves folder, not this machine's (stance, jump mode, a map drop-in...), and nothing saved (BUG-202)
        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        [UnityTest, Timeout(600000)]
        public IEnumerator RideStartsEachMode()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(app, "Main.unity has an App");
            float t0 = Time.realtimeSinceStartup;
            while (app.Menu == null || !app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            Assert.AreEqual(AppState.Menu, app.State);
            Assert.Greater(app.Ghosts.count, 0, "the menu has ghosts");
            // the ghosts ride in over the first seconds
            int most = 0;
            for (float s = Time.realtimeSinceStartup; Time.realtimeSinceStartup - s < 10;) { most = Mathf.Max(most, app.Ghosts.shown); yield return null; }
            Assert.Greater(most, 0, "a ghost rides through the shot");

            // the account panel and the resort picker share the space over the cards, one at a time (TS's one .pop)
            var pop = app.Menu.el.Q("account-pop");
            var picker = app.Menu.el.Q("resort-picker");
            Assert.AreEqual("Playing as guest", app.Menu.account.Q<Label>("who").text, "the corner's account line");
            app.OpenAccount();
            Assert.AreEqual(DisplayStyle.Flex, pop.style.display.value, "the account panel opens");
            Submit(app.Menu.el.Q<Button>("change"));
            Assert.AreEqual((DisplayStyle.None, DisplayStyle.Flex), (pop.style.display.value, picker.style.display.value), "Change resort swaps it for the picker");
            app.OpenAccount();
            Assert.AreEqual((DisplayStyle.Flex, DisplayStyle.None), (pop.style.display.value, picker.style.display.value), "and back");

            // RIDE starts at the pack's start (meta.start), and the menu says where with its label (TS Session.ts startLabel)
            var meta = app.Scene.Session.Pack.Meta;
            Assert.NotNull(meta.StartLabel, "Vail's start has a label");
            Assert.AreEqual(meta.StartLabel, app.Menu.el.Q<Label>(className: "where").text, "the menu's start line");

            var ride = app.Menu.el.Q<Button>("ride");
            foreach (var m in new[] { Mode.free, Mode.trial, Mode.outrun })
            {
                app.Menu.Pick(m);
                Submit(ride);
                yield return null;
                Assert.AreEqual(AppState.Ride, app.State, $"RIDE on {m} rides");
                Assert.False(app.Menu.shown, "the menu is away");
                if (m == Mode.free)
                    Assert.That(Geom2D.Length(app.Rides.Session.Rider.X - meta.StartX, app.Rides.Session.Rider.Y - meta.StartY),
                        Is.LessThan(0.5), "Free ride drops in at meta.start");
                Assert.AreEqual(DisplayStyle.None, pop.style.display.value, "RIDE closes the account panel");
                double x = app.Rides.Session.Rider.X, y = app.Rides.Session.Rider.Y;
                // a second of game time, not a frame count: the ride steps on Time.deltaTime, and once the tiles are in a
                // batchmode frame can take about 1 ms (120 frames were 0.13 s, 1.5 cm from a standing start)
                for (float s = Time.time; Time.time - s < 1;) yield return null;
                double moved = System.Math.Abs(app.Rides.Session.Rider.X - x) + System.Math.Abs(app.Rides.Session.Rider.Y - y);
                Assert.Greater(moved, 0.1, $"{m}: the rider moves off the start");
                if (m == Mode.trial) Assert.AreNotEqual(TrialState.idle, app.Rides.Trial.state, "the trial arms at its start gate");
                if (m == Mode.outrun) Assert.True(app.Rides.Outrun.active, "Outrun runs");
                Assert.True(app.Hud.snow.Shown, $"{m}: the snow, slope and altitude");
                TestContext.WriteLine($"{m}: HUD line {app.Hud.lineText.Replace('\n', '|')}");
                Assert.AreEqual(m == Mode.trial, app.Hud.el.Q("trial").style.display.value == DisplayStyle.Flex, $"{m}: the trial panel");
                Assert.AreEqual(m == Mode.outrun, app.Hud.el.Q("outrun").style.display.value == DisplayStyle.Flex, $"{m}: the Outrun panel");
                // FEAT-455 (U-72): the pause menu stands the ride still; Quit's way back closes it
                // free or first person camera after a click; a batchmode player holds no lock, so there it is not checked
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                bool locked = UnityEngine.Cursor.lockState == CursorLockMode.Locked;
                app.Rides.OpenPause();
                yield return null;
                Assert.True(app.Rides.Paused, $"{m}: paused");
                if (locked) Assert.AreEqual(CursorLockMode.None, UnityEngine.Cursor.lockState, $"{m}: the pause menu lets go of the cursor");
                else TestContext.WriteLine($"{m}: the cursor lock did not hold (batchmode), its release is not checked");
                double px = app.Rides.Session.Rider.X, py = app.Rides.Session.Rider.Y;
                for (int i = 0; i < 30; i++) yield return null;
                Assert.AreEqual((px, py), (app.Rides.Session.Rider.X, app.Rides.Session.Rider.Y), $"{m}: the ride stands still while paused");
                if (m == Mode.free)
                {
                    // BUG-207: Pause > Map opens the map over the ride (TS Session pause.onAction 'map'); closing it rides on
                    Submit(app.Pause.el.Q<Button>("map"));
                    yield return null;
                    Assert.AreEqual(AppState.Map, app.State, "Pause > Map opens the map");
                    Assert.False(app.Rides.Paused);
                    Assert.Zero(Camera.main.GetComponent<Lens.GoggleLens>().Curve, "the map's mountain view is flat, as its clicks read it");
                    app.Map.Close();
                    yield return null;
                    Assert.AreEqual(AppState.Ride, app.State, "the map closes back to the ride");
                    app.Rides.OpenPause();
                    yield return null;
                }
                app.BackToMenu();
                yield return null;
                Assert.AreEqual(AppState.Menu, app.State, "back on the menu");
                Assert.False(app.Rides.Paused, "the pause menu closes with the ride");
                Assert.True(app.Menu.shown);
                Assert.AreEqual("", app.Hud.lineText, "the HUD is away on the menu");
            }
        }

        /// <summary>Enter / Space / Cross on a focused button: the same path a keyboard or pad takes</summary>
        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }
    }
}
