using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// FEAT-454 (U-71): Main.unity boots to the menu over the live resort with its ghosts, and RIDE starts each mode:
    /// Free ride rides (the sim steps away from the start), Time trial and Outrun say they are not ported yet (U-27)
    /// and stay on the menu. Play mode, on the GPU, with packs/vail (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class MenuRideTests
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator RideStartsEachMode()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(app, "Main.unity has an App");
            float t0 = Time.realtimeSinceStartup;
            while (app.menu == null || !app.menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            Assert.AreEqual(App.State.Menu, app.state);
            Assert.Greater(app.ghosts.count, 0, "the menu has ghosts");
            // the ghosts ride in over the first seconds
            int most = 0;
            for (float s = Time.realtimeSinceStartup; Time.realtimeSinceStartup - s < 10;) { most = Mathf.Max(most, app.ghosts.shown); yield return null; }
            Assert.Greater(most, 0, "a ghost rides through the shot");

            var ride = app.menu.el.Q<Button>("ride");
            foreach (var m in new[] { Mode.trial, Mode.outrun })
            {
                app.menu.Pick(m);
                Submit(ride);
                yield return null;
                Assert.AreEqual(App.State.Menu, app.state, $"{m} stays on the menu");
                StringAssert.Contains("not ported yet", app.menu.note);
            }

            app.menu.Pick(Mode.free);
            Submit(ride);
            yield return null;
            Assert.AreEqual(App.State.Ride, app.state, "RIDE on Free ride rides");
            Assert.False(app.menu.shown, "the menu is away");
            double x = app.ride.sim.x, y = app.ride.sim.y;
            for (int i = 0; i < 120; i++) yield return null;
            Assert.Greater(System.Math.Abs(app.ride.sim.x - x) + System.Math.Abs(app.ride.sim.y - y), 0.01, "the rider moves off the start");
        }

        /// <summary>Enter / Space / Cross on a focused button: the same path a keyboard or pad takes</summary>
        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }
    }
}
