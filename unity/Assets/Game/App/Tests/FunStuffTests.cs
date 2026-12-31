using System.Collections;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The What's new page through Main.unity: over the live menu and a paused ride, a switch that acts at once, the ways
    /// out of the pause, and going somewhere without touching the saved start. Play mode, with packs/synth, and
    /// packs/breckenridge for the parks synth has none of.
    /// </summary>
    public sealed class FunStuffTests
    {
        App _app;

        [SetUp]
        public void Profile() => App.TestProfile = true;

        [TearDown]
        public void NoProfile()
        {
            App.TestProfile = false;
            RunOptions.Current = null;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        }

        IEnumerator Boot(string pack = "synth")
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), pack, "meta.json")))
                Assert.Ignore($"no {pack} pack (set SBA_PACKS)");
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", pack });
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            for (float t0 = Time.realtimeSinceStartup; _app.Menu == null || !_app.Menu.ready;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
        }

        IEnumerator Pause()
        {
            NavScreen.Press(_app.Menu.el.Q<Button>("ride"));
            for (int i = 0; i < 30; i++) yield return null;
            _app.Rides.OpenPause();
            yield return null;
        }

        VisualElement Page => _app.GetComponent<UIDocument>().rootVisualElement.Q("fun-stuff");

        IEnumerator PressCard(string id)
        {
            // the list is the build's own: the card's release may stand shut
            foreach (var row in Page.Query<Button>(className: "older").Where(NavScreen.Shown).ToList()) NavScreen.Press(row);
            MenuNav.top.Focus(Page.Q("fun-" + id));
            MenuNav.top.Handle(Intent.select, true);
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FromTheMenuASwitchActsAndTheMenuComesBack()
        {
            yield return Boot();
            var link = _app.Menu.el.Q<Button>("fun-link");
            NavScreen.Press(link);
            yield return null;
            Assert.NotNull(Page, "the page is up");
            Assert.AreEqual(Visibility.Hidden, _app.Menu.el.style.visibility.value, "the menu steps out");
            yield return PressCard("helmet-cam");
            Assert.AreEqual("helmet", _app.Settings.str("camera"));
            MenuNav.top.Handle(Intent.back, true);
            Assert.Null(Page);
            Assert.AreEqual(Visibility.Visible, _app.Menu.el.style.visibility.value);
            Assert.AreSame(_app.Menu.nav, MenuNav.top, "the menu has the keys");
            Assert.AreEqual(DisplayStyle.None, link.Q<Label>(className: "news-count").style.display.value, "the page was read");
            string names = link.Q<Label>(className: "news-names").text;
            Assert.IsNotEmpty(names);
            StringAssert.DoesNotContain("Helmet cam", names, "tried");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FromAPausedRide()
        {
            yield return Boot();
            yield return Pause();
            NavScreen.Press(_app.Pause.el.Q<Button>("fun"));
            yield return null;
            yield return PressCard("helmet-cam");
            Assert.AreEqual(CameraMode.helmet, _app.Scene.Rig.mode, "the ride behind it changes now");
            Assert.True(_app.Rides.Paused);

            _app.Pause.Hide(); // Options over the page resumes
            Assert.Null(Page, "the pause takes the page with it");
            Assert.IsNull(MenuNav.top);

            _app.Rides.OpenPause();
            NavScreen.Press(_app.Pause.el.Q<Button>("fun"));
            NavScreen.Press(Page.Q<Button>("fun-flags"));
            yield return null;
            Assert.Null(Page);
            Assert.True(_app.SettingsScreen.isOpen);
            _app.SettingsScreen.Close();
            Assert.NotNull(Page, "back from Feature flags to the page");

            yield return PressCard("superpipe");
            Assert.True(_app.Rides.Paused, "one press only asks: it would end the ride");
            StringAssert.Contains("again", Page.Q("fun-superpipe").Q<Button>().text);

            Assert.False(_app.Rides.TrialsOn);
            yield return PressCard("challenge-ghosts");
            Assert.False(_app.Rides.Paused);
            Assert.True(_app.Rides.TrialsOn, "turned on, and off to a course");
        }

        /// <summary>out of a chase from the pause, then from the main menu, where a ride has to start first</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheParkFromAChaseAndFromTheMenuKeepsTheSavedStart()
        {
            yield return Boot("breckenridge");
            if (!(_app.Scene.Parks?.DropIn("", out _) is double[] park && _app.Scene.Parks.PipeDropIn() is double[] pipe))
            {
                Assert.Ignore("this breckenridge pack is from before the parks and the pipe");
                yield break;
            }
            var start = _app.Rides.SpawnPoint;
            _app.Menu.Pick(Mode.outrun);
            yield return Pause();
            Assert.True(_app.Rides.Outrun.active);
            _app.OpenFun();
            yield return PressCard("terrain-parks");
            Assert.False(_app.Rides.Paused);
            Assert.False(_app.Rides.Outrun.active, "the chase ends");
            AtPark(park, start);
            _app.Scene.Session.Place(park[0] + 200, park[1], 0, false);
            _app.Rides.OpenPause();
            yield return null;
            NavScreen.Press(_app.Pause.el.Q<Button>("restart"));
            AtPark(park, start);
            _app.Rides.OpenPause();
            _app.OpenFun();
            yield return PressCard("superpipe");
            Assert.False(_app.Rides.Paused);
            AtPark(pipe, start);

            _app.BackToMenu();
            _app.OpenFun();
            yield return PressCard("terrain-parks");
            Assert.AreEqual(AppState.Ride, _app.State);
            Assert.False(_app.Rides.Outrun.active, "Free ride, whatever the cards say");
            AtPark(park, start);
        }

        /// <summary>the lamps' night is this ride's: the saved Time of day is not touched, and the menu gives it back</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NightHeldForARideGoesWithIt()
        {
            yield return Boot();
            yield return Pause();
            object saved = _app.Settings["timeOfDay"];
            double sun = _app.Scene.Sky.TrueSunElevation;
            _app.Scene.HoldNight(true);
            yield return null;
            Assert.Less(_app.Scene.Sky.TrueSunElevation, -10);
            Assert.AreEqual(saved, _app.Settings["timeOfDay"]);
            _app.SettingChanged("timeOfDay");
            yield return null;
            Assert.AreEqual(sun, _app.Scene.Sky.TrueSunElevation, 0.5, "a pick ends it");
            _app.Scene.HoldNight(true);
            _app.BackToMenu();
            yield return Pause(); // riding again: the menu draws its own hour
            Assert.AreEqual(sun, _app.Scene.Sky.TrueSunElevation, 0.5, "and so does the main menu");
        }

        void AtPark(double[] park, double[] start)
        {
            var r = _app.Scene.Session.Rider;
            Assert.Less(System.Math.Abs(r.X - park[0]) + System.Math.Abs(r.Y - park[1]), 10, "above the first feature");
            Assert.AreSame(start, _app.Rides.SpawnPoint, "where RIDE starts is left alone");
        }
    }
}
