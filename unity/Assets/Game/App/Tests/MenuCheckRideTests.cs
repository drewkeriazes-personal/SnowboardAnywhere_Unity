using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// TS menucheck's labels that the app's wiring carries (App, MenuFlow, SettingsFlow), through the app's own loop on
    /// a virtual keyboard: the menu before the resort is live, Settings over the menu and over the pause, riding keys
    /// behind the menu, the Outrun card, Reset all and Quit. Each walk boots Main once and ends at its first failure; each
    /// assert names its TS label (`tools/menucheck.mjs` line). The pause menu's own walks are UI.Tests' MenuCheckTests.
    /// Play mode, with packs/synth (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class MenuCheckRideTests
    {
        App _app;
        Keyboard _kb;
        InputSettings.BackgroundBehavior _background;
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;

        [SetUp]
        public void Devices()
        {
            App.TestProfile = true;
            _background = InputSystem.settings.backgroundBehavior;
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("MenuCheckKeyboard");
        }

        [TearDown]
        public void NoDevices()
        {
            InputSystem.RemoveDevice(_kb);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            App.TestProfile = false;
            RunOptions.Current = null;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        }

        SettingsScreen Screen => _app.SettingsScreen;
        PauseMenu Pause => _app.Pause;

        IEnumerator Tap(Key key)
        {
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
        }

        /// <summary>Main on synth; the menu exists, not yet live unless <paramref name="live"/></summary>
        IEnumerator Boot(bool live)
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json")))
                Assert.Ignore("no synth pack (set SBA_PACKS)");
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth" });
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(_app, "Main.unity has an App");
            for (float t0 = Time.realtimeSinceStartup; _app.Menu == null || live && !_app.Menu.ready;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, live ? "the menu goes live" : "the menu is built");
                yield return null;
            }
        }

        /// <summary>RIDE in Free ride, then the pause menu</summary>
        IEnumerator RideAndPause()
        {
            yield return Boot(true);
            _app.Menu.Pick(Mode.free);
            NavScreen.Press(_app.Menu.el.Q<Button>("ride"));
            yield return null;
            Assert.AreEqual(AppState.Ride, _app.State, "RIDE rides");
            yield return Tap(Key.Escape);
            yield return null;
            Assert.True(_app.Rides.Paused, "Esc pauses");
        }

        Button MenuLink(string text) => _app.Menu.el.Query<Button>(className: "link").Where(b => b.text == text).First();

        string FocusedRow => (Screen.screen.focused?.userData as Row)?.id;

        /// <summary>a settings row focused as the arrows would, its category open</summary>
        void FocusRow(string id)
        {
            Screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById(id)), false);
            Screen.screen.Focus(Screen.el.Q("row-" + id));
        }

        /// <summary>the pause menu's Settings, pressed with Enter: over the live game</summary>
        IEnumerator PauseSettings()
        {
            Pause.screen.Focus(Pause.el.Q("settings"));
            yield return Tap(Key.Enter);
            Assert.True(Screen.isOpen, "the pause's Settings opens the screen");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheMenuBeforeItIsLive()
        {
            yield return Boot(false);
            var menu = _app.Menu;
            Assert.False(menu.ready, ":89 checked while the resort still loads");
            Assert.True(_app.State == AppState.Menu && menu.shown && MenuNav.top == menu.nav,
                ":89 the menu shows, and takes the keys, before the session is ready");

            var hints = string.Join(" ", menu.el.Q(className: "hintbar").Query<Label>().ToList().Select(l => l.text));
            StringAssert.Contains("Enter", hints, ":95 keyboard hints");
            var text = string.Join(" | ", menu.el.Query<Label>().ToList().Select(l => l.text));
            Assert.False(text.Contains("Space jump") || text.Contains("steer ·"), ":96 no stale key line: " + text);

            var settings = MenuLink("SETTINGS");
            menu.nav.Focus(settings);
            yield return Tap(Key.Enter);
            Assert.True(Screen.isOpen && Screen.category == "gameplay" && FocusedRow == "feel",
                $":102 Enter opens settings on the first row (open {Screen.isOpen}, {Screen.category}, {FocusedRow})");
            Assert.True(Screen.el.ClassListContains("over-menu"), ":103 over the menu");
            Assert.AreEqual(DisplayStyle.None, Screen.el.Q(className: "peek").style.display.value, ":103 no peek over the menu");
            yield return Tap(Key.DownArrow);
            Assert.AreEqual("PRESS BALANCE", Screen.el.Q(className: "detail").Q<Label>(className: "h3")?.text,
                ":105 the detail panel follows the focus");

            var doc = _app.GetComponent<UIDocument>().panelSettings;
            float scale0 = doc.scale;
            FocusRow("uiScale");
            yield return Tap(Key.RightArrow);
            yield return Tap(Key.RightArrow);
            Assert.AreEqual(1.1, _app.Settings.num("uiScale"), 1e-6, "two steps up");
            Assert.AreEqual(scale0 * 1.1f, doc.scale, 1e-4, ":206 UI scale sets the panel's scale");
            yield return Tap(Key.LeftArrow);
            yield return Tap(Key.LeftArrow);
            Assert.AreEqual(scale0, doc.scale, 1e-4, "and back");

            yield return Tap(Key.Escape);
            Assert.False(Screen.isOpen, ":250 Esc closes settings");
            Assert.AreEqual(Visibility.Visible, menu.el.style.visibility.value, ":250 the menu is back");
            Assert.AreSame(settings, menu.nav.focused, ":250 the focus back on Settings");

            menu.nav.Focus(MenuLink("CONTROLS"));
            yield return Tap(Key.Enter);
            Assert.True(Screen.isOpen && Screen.category == "controls", $":253 Controls opens the Controls category ({Screen.category})");
            yield return Tap(Key.Escape);
            Assert.False(Screen.isOpen);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheLiveMenu()
        {
            yield return Boot(true);
            var menu = _app.Menu;
            menu.nav.Focus(menu.el.Q<Button>("ride"));
            yield return Tap(Key.M);
            yield return Tap(Key.Escape);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.True(_app.State == AppState.Menu && !_app.Rides.Paused && !Pause.open && menu.shown,
                $":267 riding keys do nothing behind the menu (state {_app.State}, paused {_app.Rides.Paused})");

            NavScreen.Press(menu.el.Q<Button>("outrun"));
            Assert.True(menu.el.Q("outrun").ClassListContains("on"), ":281 the Outrun card is on");
            Assert.AreEqual("OUTRUN", menu.el.Q<Label>("ride-mode").text, ":281 RIDE names Outrun");
            Assert.AreEqual(Mode.outrun, menu.mode);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SettingsOverThePause()
        {
            yield return RideAndPause();
            // the Weather group opens with the focus on it; down to Snow, right changes it
            Pause.screen.Focus(Pause.el.Q("q-clouds"));
            yield return Tap(Key.DownArrow);
            Assert.AreEqual("q-snowDay", Pause.screen.focused?.name);
            string snow0 = _app.Settings.str("snowDay");
            yield return Tap(Key.RightArrow);
            string snow1 = _app.Settings.str("snowDay");
            Assert.AreNotEqual(snow0, snow1, "quick Snow changes at once");

            yield return PauseSettings();
            FocusRow("snowDay");
            var on = Screen.el.Q("row-snowDay").Query<Button>(className: "segb").Where(b => b.ClassListContains("on")).First();
            Assert.AreEqual(snow1, on?.userData as string, ":400 Settings shows the snow set from Quick");

            Assert.True(Screen.el.ClassListContains("over-game"), ":449 settings over the game");
            string fps = "";
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 5 && !fps.EndsWith(" fps");)
            {
                yield return null;
                fps = Screen.el.Q<Label>(className: "fps").text;
            }
            StringAssert.IsMatch(@"^\d+ fps$", fps, ":449 with the fps readout");

            FocusRow("clouds");
            yield return Tap(Key.RightArrow);
            string want = Screen.el.Q("row-clouds").Q<Label>(className: "pv").text;
            yield return Tap(Key.Escape);
            Assert.False(Screen.isOpen, "Esc closes Settings onto the pause");
            Assert.AreEqual(want, Pause.el.Q("q-clouds").Q<Label>(className: "pv").text,
                ":473 quick toggles follow a change made in Settings");

            var ramp = Pause.el.Q(className: "shade").style.backgroundImage.value.texture;
            Assert.True(ramp != null, "the pause menu's backdrop is up");
            Object.Destroy(_app.gameObject);
            yield return null;
            Assert.True(ramp == null, "the app frees the pause menu's backdrop as it goes");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ResetAllThenQuit()
        {
            yield return RideAndPause();
            yield return PauseSettings();
            var all = Screen.el.Q<Button>("reset-all");
            NavScreen.Press(all);
            NavScreen.Press(all);
            Assert.AreEqual(0, Screen.Pending().Count, "the test profile is the defaults: Reset all leaves no graphics change waiting");
            yield return Tap(Key.Escape);
            Assert.False(Screen.isOpen);

            Pause.screen.Focus(Pause.el.Q("mode"));
            yield return Tap(Key.Enter);
            yield return Tap(Key.E);
            yield return Tap(Key.E);
            var difficulty = Pause.el.Q("q-outrun.difficulty");
            Pause.modeScreen.Focus(difficulty);
            yield return Tap(Key.RightArrow);
            Assert.AreEqual("skifree", SettingsRows.ById("outrun.difficulty").get(_app.Settings) as string,
                ":463 after Reset all the pause's Outrun options still apply");
            Assert.AreEqual("SkiFree", difficulty.Q<Label>(className: "pv").text, ":463 and the row shows it");
            yield return Tap(Key.Escape);
            Assert.AreSame(Pause.el.Q("mode"), Pause.screen.focused, "Esc closes Mode onto its button");

            var quit = Pause.el.Q("quit");
            Pause.screen.Focus(quit);
            yield return Tap(Key.Enter);
            Assert.True(Pause.open && _app.State == AppState.Ride, ":434 one press only arms it");
            yield return Tap(Key.Enter);
            yield return null;
            Assert.True(_app.State == AppState.Menu && _app.Menu.shown && !Pause.open, ":535 Quit pressed twice goes to the main menu");
        }
    }
}
