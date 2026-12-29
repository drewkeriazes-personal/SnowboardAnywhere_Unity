using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// TS menucheck's settings walk on the keyboard (Input System test fixture, a virtual keyboard and pad, no pack): Esc
    /// while a key or controller slot listens cancels only the slot, a second slot takes over the listening, Esc with a
    /// graphics change waiting asks Apply or Discard and Esc on the question keeps editing, Q / E, the arrows and Enter
    /// change rows, R arms then resets, Esc clears a search before it closes, and Export writes the saves file. Each frame
    /// runs the menus, then the screen, in the order App runs them, so a key the slot took never reaches the menus. The
    /// controller's focus walks past the keyboard key slots, and the pause closing closes Settings over it. The pause menu
    /// alone: down walks the Weather rows, Mode opens, switches and closes onto its button, and one Quit press only arms it.
    /// The labels the app's wiring carries are App.Tests' MenuCheckRideTests.
    /// </summary>
    public sealed class MenuCheckTests : InputTestFixture
    {
        Keyboard kb;
        Gamepad pad;
        GameObject go;
        VisualElement root;
        SettingsScreen screen;
        MemorySaveStore store;

        public override void Setup()
        {
            base.Setup();
            pad = InputSystem.AddDevice<Gamepad>(); // the controller slots draw its glyphs
            kb = InputSystem.AddDevice<Keyboard>();
            kb.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            // alone in a fresh scene: a game left running by another test (Main.unity's App) would drive the menus too.
            // The test runner's own InitTestScene stays: unloading it hangs a run where no earlier test replaced it.
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Menu check test " + Guid.NewGuid().ToString("N"));
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene"))
                    yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Menu check test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 800;
            store = new MemorySaveStore();
            var s = Settings.Defaults();
            screen = new SettingsScreen(s);
            root.Add(screen.el);
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            screen.Close();
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            UnityEngine.Object.Destroy(go);
            yield return null;
        }

        IEnumerator Open(string cat = null)
        {
            screen.Open(new SettingsOpen { overGame = false, cat = cat, onChange = w => { if (w == "save") screen.s.Save(store); } });
            MenuNav.Frame(0.016f); // nothing held: the screen takes directions from now
            yield return null;
            yield return null;
        }

        /// <summary>one frame of App's menus: MenuNav, then the settings screen (App.cs runs them in this order)</summary>
        void Frame()
        {
            MenuNav.Frame(0.016f);
            screen.Tick(0.016f);
        }

        /// <summary>one press and release (a [UnityTest]'s input lands on the next frame), the menus run on each</summary>
        IEnumerator Tap(ButtonControl k)
        {
            Press(k);
            yield return null;
            Frame();
            Release(k);
            yield return null;
            Frame();
        }

        void Focus(string id)
        {
            screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById(id)), false);
            screen.screen.Focus(screen.el.Q("row-" + id));
        }

        /// <summary>an action's key or controller slot (TS `button.key[data-action][data-slot]`), found afresh: listening redraws</summary>
        Button Slot(string label, int i, bool padSlot = false) =>
            screen.el.Q(padSlot ? "mount-padkeys" : "mount-keys").Query(className: "keyrow")
                .Where(r => (string)r.userData == label).First().Query<Button>(className: "key").ToList()[i];

        /// <summary>a keymap (`keys` or `padKeys`) as one comparable line</summary>
        static string Bound(Dictionary<string, object> map) => string.Join(";", map.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => kv.Key + "=" + string.Join(",", ((List<object>)kv.Value).Select(x => x?.ToString()))));

        [UnityTest]
        public IEnumerator EscWhileASlotListensCancelsOnlyTheSlot()
        {
            yield return Open("controls");
            const string jump = "jump (hold, release)";
            string keyBefore = Slot(jump, 0).text, keysBefore = Bound(screen.s.obj("keys"));
            screen.screen.Focus(Slot(jump, 0));
            yield return Tap(kb.enterKey);
            Assert.AreEqual("...", Slot(jump, 0).text, "Enter on a slot listens");
            Assert.True(MenuNav.suspended, "the menus wait while it listens");
            yield return Tap(kb.escapeKey);
            Assert.True(screen.isOpen, "Esc cancels only the slot: the settings stay open");
            Assert.False(MenuNav.suspended, "the menus have the keys again");
            Assert.AreEqual(keyBefore, Slot(jump, 0).text, "the slot shows its key again");
            Assert.AreEqual(keysBefore, Bound(screen.s.obj("keys")), "Escape is never bound");

            string padBefore = Slot(jump, 0, true).text, padKeysBefore = Bound(screen.s.obj("padKeys"));
            screen.screen.Focus(Slot(jump, 0, true));
            yield return Tap(kb.enterKey);
            Assert.AreEqual("...", Slot(jump, 0, true).text, "a controller slot listens too");
            yield return Tap(kb.escapeKey);
            Assert.True(screen.isOpen, "Esc cancels only the controller slot");
            Assert.False(MenuNav.suspended);
            Assert.AreEqual(padBefore, Slot(jump, 0, true).text);
            Assert.AreEqual(padKeysBefore, Bound(screen.s.obj("padKeys")));
        }

        [UnityTest]
        public IEnumerator ASecondSlotTakesOverTheListening()
        {
            yield return Open("controls");
            const string jump = "jump (hold, release)";
            NavScreen.Press(Slot(jump, 0));
            Assert.AreEqual("...", Slot(jump, 0).text);
            // a click on another slot while one listens (TS clicks; the menus' keys wait, so the mouse is the way)
            NavScreen.Press(Slot("camera", 1));
            var second = Slot("camera", 1);
            Assert.AreEqual("...", second.text, "the second slot shows it listens");
            Assert.AreSame(second, screen.screen.focused, "and keeps the focus");
            Assert.AreNotEqual("...", Slot(jump, 0).text, "the first one stops");
            yield return Tap(kb.escapeKey);
            Assert.True(screen.isOpen);
            Assert.AreNotEqual("...", Slot("camera", 1).text);
        }

        [UnityTest]
        public IEnumerator EscWithAGraphicsChangeAsksApplyOrDiscard()
        {
            yield return Open();
            bool shadows = screen.s.on("shadows");
            Focus("shadows");
            yield return Tap(kb.enterKey);
            Assert.AreEqual(1, screen.Pending().Count, "Shadows waits for Apply");
            Assert.AreEqual(shadows, screen.s.on("shadows"), "not saved yet");

            var apply = screen.el.Q("leave-apply");
            yield return Tap(kb.escapeKey);
            Assert.True(screen.isOpen && NavScreen.Shown(apply), "Esc with a change waiting asks Apply or Discard");
            Assert.True(apply.ClassListContains("nav-focus"), "the focus on Apply");
            yield return Tap(kb.escapeKey);
            Assert.False(NavScreen.Shown(apply), "Esc on the question keeps editing");
            Assert.True(screen.isOpen);
            Assert.AreEqual(1, screen.Pending().Count, "the change still waits");

            yield return Tap(kb.escapeKey);
            yield return Tap(kb.rightArrowKey);
            Assert.True(screen.el.Q("leave-discard").ClassListContains("nav-focus"), "right goes to Discard");
            yield return Tap(kb.enterKey);
            Assert.False(screen.isOpen, "Discard closes the settings");
            Assert.AreEqual(shadows, screen.s.on("shadows"), "nothing saved");
            yield return Open();
            Assert.AreEqual(0, screen.Pending().Count, "Discard put every graphics setting back");
        }

        [UnityTest]
        public IEnumerator TheKeyboardWalksTheSettings()
        {
            yield return Open();
            Assert.AreEqual("gameplay", screen.category);
            yield return Tap(kb.eKey);
            Assert.AreEqual("controls", screen.category, "E: the next category");
            yield return Tap(kb.qKey);
            Assert.AreEqual("gameplay", screen.category, "Q: back");

            Focus("invertSteer");
            yield return Tap(kb.rightArrowKey);
            Assert.True(Settings.Load(store).on("invertSteer"), "right turns a toggle on and saves it");
            yield return Tap(kb.enterKey);
            Assert.False(Settings.Load(store).on("invertSteer"), "Enter flips it");

            double fov0 = Settings.Defaults().num("fov");
            Focus("fov");
            yield return Tap(kb.rightArrowKey);
            Assert.AreEqual(fov0 + 1, Settings.Load(store).num("fov"), "right steps a slider");
            Focus("camera");
            yield return Tap(kb.rightArrowKey);
            Assert.AreEqual("close", Settings.Load(store).str("camera"), "right steps a picker");

            var resetCamera = screen.el.Q("page-camera").Q<Button>(className: "reset-cat");
            yield return Tap(kb.rKey);
            Assert.AreEqual(fov0 + 1, screen.s.num("fov"), "one R only arms the reset");
            Assert.True(resetCamera.ClassListContains("armed"));
            yield return Tap(kb.rKey);
            var reset = Settings.Load(store);
            Assert.AreEqual((fov0, "chase"), (reset.num("fov"), reset.str("camera")), "a second R resets the category");

            var search = screen.el.Q<TextField>("search");
            search.value = "speed";
            Assert.True(NavScreen.Shown(screen.el.Q("row-speedFov")), "search finds rows in any category");
            Assert.False(NavScreen.Shown(screen.el.Q("row-fov")));
            yield return Tap(kb.escapeKey);
            Assert.True(screen.isOpen, "Esc clears the search first");
            Assert.AreEqual("", search.value);

            Focus("keys-reset");
            yield return Tap(kb.enterKey);
            Assert.True(screen.isOpen, "settings actions stay in the screen");
            yield return Tap(kb.escapeKey);
            Assert.False(screen.isOpen, "then Esc closes");
        }

        static bool KeyboardSlot(VisualElement e) => e != null && e.ClassListContains("key") && !e.ClassListContains("pad");

        /// <summary>TS "pad focus skips keyboard key slots": the D-pad never lands on one, the keyboard still does</summary>
        [UnityTest]
        public IEnumerator ThePadSkipsTheKeyboardSlots()
        {
            yield return Open("controls");
            screen.screen.Focus(Slot("jump (hold, release)", 0)); // where a click left it before the pad was picked up
            var walk = new List<string>();
            bool padSlot = false;
            for (int i = 0; i < 80; i++)
            {
                var before = screen.screen.focused;
                yield return Tap(pad.dpad.down);
                var f = screen.screen.focused;
                walk.Add(KeyboardSlot(f) ? "SLOT" : f?.userData is Row r ? r.id : f?.name ?? "item");
                padSlot |= f != null && f.ClassListContains("key") && f.ClassListContains("pad");
                if (f == before) break;
            }
            TestContext.WriteLine(string.Join(" > ", walk));
            Assert.That(walk, Has.None.EqualTo("SLOT"), "pad focus skips keyboard key slots");
            Assert.True(padSlot, "but reaches the controller's button slots");

            screen.screen.Focus(screen.el.Q("row-keys-reset"));
            bool keySlot = false;
            for (int i = 0; i < 80 && !keySlot; i++)
            {
                yield return Tap(kb.upArrowKey);
                keySlot = KeyboardSlot(screen.screen.focused);
            }
            Assert.True(keySlot, "the keyboard still reaches the key slots");
        }

        /// <summary>
        /// TS "closing pause closes settings and cancels a listening slot": Options over Settings resumes (RideModes hides
        /// the pause), and the pause's hide closes Settings as SettingsFlow wires it: a keyboard slot stops listening and the
        /// next key is not bound, a controller slot never takes the Start that closed it, a waiting graphics change drops
        /// </summary>
        [UnityTest]
        public IEnumerator ClosingThePauseClosesSettingsAndCancelsAListeningSlot()
        {
            var pause = new PauseMenu(screen.s, _ => { }, () => Time.time);
            root.Add(pause.el);
            pause.closeSettings = screen.Close; // SettingsFlow's wiring
            const string jump = "jump (hold, release)";
            string keysBefore = Bound(screen.s.obj("keys")), padKeysBefore = Bound(screen.s.obj("padKeys"));
            bool shadows = screen.s.on("shadows");

            IEnumerator OverThePause()
            {
                pause.Show(new PauseInfo { resort = "Synth", place = "Top", mode = Mode.free });
                screen.Open(new SettingsOpen
                {
                    overGame = true, cat = "controls", onChange = w => { if (w == "save") screen.s.Save(store); },
                });
                MenuNav.Frame(0.016f);
                yield return null;
                yield return null;
            }

            yield return OverThePause();
            Focus("shadows");
            yield return Tap(kb.enterKey);
            Assert.AreEqual(1, screen.Pending().Count, "a graphics change waits");
            NavScreen.Press(Slot(jump, 0));
            Assert.True(MenuNav.suspended, "a key slot listens");
            pause.Hide();
            Assert.False(screen.isOpen, "the settings close with the pause");
            Assert.False(MenuNav.suspended, "the slot stops listening: the menus have the keys again");
            yield return Tap(kb.jKey);
            Assert.AreEqual(keysBefore, Bound(screen.s.obj("keys")), "the next key is not bound");
            Assert.AreEqual(shadows, Settings.Load(store).on("shadows"), "the waiting change is dropped, not saved");

            yield return OverThePause();
            Assert.AreEqual(0, screen.Pending().Count, "nothing waits when it opens again");
            NavScreen.Press(Slot(jump, 0, true));
            yield return null;
            Frame(); // every button let go: the slot is armed
            yield return Tap(pad.startButton); // the screen sees Start first (App runs it before the ride's frame)
            pause.Hide(); // then the ride's paused frame resumes on it
            Assert.False(screen.isOpen);
            Assert.False(MenuNav.suspended);
            Assert.AreEqual(padKeysBefore, Bound(screen.s.obj("padKeys")), "Start is never bound");
        }

        /// <summary>the pause menu over a free ride, alone (its Settings is the App test's), on the clock given</summary>
        IEnumerator Pause(PauseMenu pause)
        {
            root.Add(pause.el);
            pause.Show(new PauseInfo { resort = "Synth", place = "Top", mode = Mode.free });
            MenuNav.Frame(0.016f);
            yield return null;
            yield return null;
        }

        /// <summary>
        /// TS ":380" down walks the Weather group's rows in order. Unity opens the group when the focus lands on it (a
        /// recorded change, docs/port-decisions.md), so down from Weather walks Snow, New snow, Valley fog, then out to Time
        /// of day with the group folded again
        /// </summary>
        [UnityTest]
        public IEnumerator DownWalksTheWeatherRows()
        {
            var pause = new PauseMenu(screen.s, _ => { }, () => Time.realtimeSinceStartup);
            yield return Pause(pause);
            var group = pause.el.Q(className: "qgroup");
            pause.screen.Focus(pause.el.Q("q-clouds"));
            Assert.True(group.ClassListContains("open"), "the focus on Weather drops its rows open");
            var walk = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                yield return Tap(kb.downArrowKey);
                walk.Add(pause.screen.focused?.name);
            }
            Assert.AreEqual(new[] { "q-snowDay", "q-newSnow", "q-valleyFog", "q-timeOfDay" }, walk.ToArray(),
                ":380 down walks Snow, New snow, Valley fog, then out to Time of day");
            Assert.False(group.ClassListContains("open"), "off the group, it folds away");
            pause.Hide();
        }

        /// <summary>
        /// TS ":409" Mode opens its screen and E switches mode, ":412" the Outrun tab focuses Start the chase, ":414" Esc
        /// closes Mode onto its button
        /// </summary>
        [UnityTest]
        public IEnumerator ModeOpensSwitchesAndClosesOntoItsButton()
        {
            var pause = new PauseMenu(screen.s, _ => { }, () => Time.realtimeSinceStartup);
            yield return Pause(pause);
            VisualElement main = pause.el.Q(className: "main"), page = pause.el.Q(className: "modep");
            pause.screen.Focus(pause.el.Q("mode"));
            yield return Tap(kb.enterKey);
            Assert.True(NavScreen.Shown(page) && !NavScreen.Shown(main), ":409 Enter on Mode opens its own screen");
            Assert.True(pause.el.Q("tab-free").ClassListContains("on"), "on the ride's mode");
            yield return Tap(kb.eKey);
            Assert.True(pause.el.Q("tab-trial").ClassListContains("on"), ":409 E switches to Time trial");
            yield return Tap(kb.eKey);
            Assert.AreEqual("outrunStart", pause.modeScreen.focused?.name, ":412 the Outrun tab focuses Start the chase");
            yield return Tap(kb.escapeKey);
            Assert.True(pause.open, ":414 the pause stays");
            Assert.True(NavScreen.Shown(main) && !NavScreen.Shown(page), "Mode closes");
            Assert.AreSame(pause.el.Q("mode"), pause.screen.focused, ":414 the focus back on Mode");
            pause.Hide();
        }

        /// <summary>TS ":434" one Quit press only arms it; showing the pause again disarms it, and a second press quits</summary>
        [UnityTest]
        public IEnumerator OneQuitPressOnlyArmsIt()
        {
            float now = 100;
            var pause = new PauseMenu(screen.s, _ => { }, () => now);
            PauseAction? got = null;
            pause.onAction = (a, _) => got = a;
            yield return Pause(pause);
            var quit = pause.el.Q<Button>("quit");
            pause.screen.Focus(quit);
            yield return Tap(kb.enterKey);
            Assert.True(pause.open && got == null, ":434 one Quit press only arms it");
            Assert.True(quit.ClassListContains("armed"));
            Assert.AreEqual("Press again to quit", quit.text);

            pause.Hide();
            yield return Pause(pause);
            Assert.False(quit.ClassListContains("armed"), "a pause shown again starts disarmed");
            pause.screen.Focus(quit);
            yield return Tap(kb.enterKey);
            Assert.True(pause.open && got == null, "so its first press arms again");
            now += 1;
            yield return Tap(kb.enterKey);
            Assert.AreEqual(PauseAction.quit, got, "the second press within 3 s quits");
            Assert.False(pause.open);
        }

        /// <summary>the label and the press agree: once 3 s are up both are back to the first press, for each quit button</summary>
        [UnityTest]
        public IEnumerator AQuitPressRunsOutAndQuitGameHasItsOwn()
        {
            float now = 100;
            var pause = new PauseMenu(screen.s, _ => { }, () => now);
            PauseAction? got = null;
            pause.onAction = (a, _) => got = a;
            yield return Pause(pause);
            Button quit = pause.el.Q<Button>("quit"), game = pause.el.Q<Button>("quitGame");
            NavScreen.Press(quit);
            now += 3.5f;
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual("Quit to main menu", quit.text, "the time is up");
            Assert.False(quit.ClassListContains("armed"));

            NavScreen.Press(quit);
            NavScreen.Press(game);
            Assert.True(pause.open && got == null, "a press of the other button does not count as the second");
            Assert.AreEqual(("Quit to main menu", "Press again to quit"), (quit.text, game.text));
            NavScreen.Press(game);
            Assert.AreEqual(PauseAction.quitGame, got);
        }

        [UnityTest]
        public IEnumerator TheMainMenusQuitClosesTheGame()
        {
            var menu = new MainMenu(new MenuInfo { place = "Vail", resortName = "Vail", start = "Starts at Born Free" });
            root.Add(menu.el);
            menu.Show();
            int quits = 0;
            menu.QuitGame += () => quits++;
            yield return null;
            NavScreen.Press(menu.el.Q("quit-link"));
            Assert.AreEqual(1, quits);
            menu.Dispose();
        }

        /// <summary>TS saveexportcheck through the screen: Export writes the file, the row says how many (dotnet checks the rest)</summary>
        [UnityTest]
        public IEnumerator ExportWritesTheSavesFile()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sba-menu-export-" + Guid.NewGuid().ToString("N"));
            try
            {
                var saves = new FileSaveStore(Path.Combine(tmp, "saves"));
                saves.setItem("pressBest:synth", "4.25");
                saves.setItem("settings", "{}");
                string folder = Path.Combine(tmp, "exports");
                var at = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
                screen.exportSaves = () => SavesIO.Export(saves, folder, at);
                yield return Open();
                Focus("saves-export");
                yield return Tap(kb.enterKey);
                string file = Path.Combine(folder, "snowboardanywhere-saves-2026-12-21.json");
                Assert.AreEqual($"1 save exported to {file}", screen.el.Q("row-saves-export").Q<Label>(className: "status").text);
                StringAssert.Contains("\"pressBest:synth\":4.25", File.ReadAllText(file), "the save is in the file it names");
            }
            finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
        }
    }
}
