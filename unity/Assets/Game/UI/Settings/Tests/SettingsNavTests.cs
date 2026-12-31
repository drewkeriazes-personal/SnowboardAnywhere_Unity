using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// FEAT-455 (U-72): a controller walks the settings screen and the pause menu (Input System test fixture, a virtual
    /// Gamepad, no pack and no keyboard). D-pad down steps through every row of a category, R1 goes to the next category,
    /// and so on through all of them: every row the screen draws for the pad is reached, and never a keyboard key slot
    /// (TS PAD_SKIP). Right on a toggle and on a seg changes it, the change is saved under `settings` at once,
    /// and it loads back. In the pause menu, down reaches every item, right on Weather opens its group, and Circle / B
    /// resumes.
    /// </summary>
    public sealed class SettingsNavTests : InputTestFixture
    {
        Gamepad pad;
        GameObject go;
        VisualElement root;

        public override void Setup()
        {
            base.Setup();
            pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            // alone in a fresh scene: a game left running by another test (Main.unity's App) would drive the menus too.
            // The test runner's own InitTestScene stays: unloading it hangs a run where no earlier test replaced it.
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Settings nav test " + System.Guid.NewGuid().ToString("N"));
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene")) yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Settings test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 800;
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            Object.Destroy(go);
            yield return null;
        }

        /// <summary>one press and release of a pad button (a [UnityTest]'s input lands on the next frame), the menus run on each</summary>
        IEnumerator Tap(UnityEngine.InputSystem.Controls.ButtonControl b)
        {
            Press(b);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(b);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        static string Id(VisualElement e) => e?.userData is Row r ? r.id
            : e?.ClassListContains("key") == true ? (e.ClassListContains("pad") ? "slot" : "keyslot") : e?.name;

        /// <summary>TS drawCredits: Credits lists the loaded tracks (title, artist, licence, source, playlist), or the no-music note</summary>
        [UnityTest]
        public IEnumerator CreditsListTheMusic()
        {
            var screen = new SettingsScreen(Settings.Defaults());
            root.Add(screen.el);
            var tracks = new List<Credit>
            {
                new Credit { Title = "Bus Stop", Artist = "HoliznaCC0", License = "CC0 1.0", Url = "https://example.org/bus-stop", Playlist = "Lofi hip-hop" },
                new Credit { Title = "mine", Playlist = "Mine" },
            };
            screen.Open(new SettingsOpen { overGame = false, onChange = _ => { }, cat = "credits", credits = () => tracks });
            yield return null;
            var host = screen.el.Q("mount-credits");
            var rows = host.Query(className: "credit-row").ToList();
            Assert.AreEqual(2, rows.Count, "one row per track");
            string Line(VisualElement r) => string.Join(" ", r.Query<TextElement>().ToList().Select(t => t.text));
            Assert.AreEqual("Bus Stop by HoliznaCC0 (CC0 1.0) source Lofi hip-hop", Line(rows[0]));
            Assert.AreEqual("mine Mine", Line(rows[1]), "a plain filename: just the title and its playlist");
            var texts = host.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(texts, Has.Some.StartsWith("Playlists without tracks play the built-in jukebox"));
            Assert.That(texts, Has.Some.Contains("ambientCG"));
            screen.Close();
            tracks.Clear();
            screen.Open(new SettingsOpen { overGame = false, onChange = _ => { }, cat = "credits", credits = () => tracks });
            yield return null;
            Assert.AreEqual(0, host.Query(className: "credit-row").ToList().Count);
            Assert.That(host.Query<Label>().ToList().Select(l => l.text), Has.Some.StartsWith("No music installed"));
        }

        [UnityTest]
        public IEnumerator PadReachesEveryRow()
        {
            var store = new MemorySaveStore();
            var s = Settings.Defaults();
            var screen = new SettingsScreen(s);
            root.Add(screen.el);
            var changes = new List<string>();
            screen.Open(new SettingsOpen { overGame = false, onChange = w => { if (w == "save") s.Save(store); else changes.Add(w); } });
            MenuNav.Frame(0.016f); // nothing held: the screen takes directions from now
            yield return null;
            yield return null;

            var reached = new HashSet<string>();
            var cats = SettingsRows.CATEGORIES.Where(c => !SettingsRows.CatHidden(c.id)).ToList();
            foreach (var c in cats)
            {
                Assert.AreEqual(c.id, screen.category);
                reached.Add(Id(screen.screen.focused));
                for (int i = 0; i < 80; i++)
                {
                    var before = screen.screen.focused;
                    yield return Tap(pad.dpad.down);
                    // the bottom of the page: down stays put, or goes across to the category column (TS's spatial move does too)
                    if (screen.screen.focused == before) break;
                    bool inRows = screen.screen.focused.GetFirstAncestorOfType<ScrollView>()?.ClassListContains("rows") == true;
                    if (!inRows) { screen.screen.Focus(before); break; }
                    reached.Add(Id(screen.screen.focused));
                }
                yield return Tap(pad.rightShoulder);
            }
            Assert.AreEqual(cats[0].id, screen.category, "R1 comes round to the first category");
            var want = SettingsRows.All.Where(r => r.kind != RowKind.info && r.kind != RowKind.custom
                && r.hidden?.Invoke() != true && !SettingsRows.CatHidden(SettingsRows.CatOf(r))).Select(r => r.id).ToList();
            TestContext.WriteLine($"reached {reached.Count}: {string.Join(", ", reached)}");
            Assert.IsEmpty(want.Where(id => !reached.Contains(id)).ToList(), "every row on the pad; missed");
            Assert.Contains("slot", reached.ToList(), "the controller's button slots");
            Assert.False(reached.Contains("keyslot"), "not the keyboard key slots");

            // right on a toggle and on a seg change them, saved at once
            Focus(screen, "invertSteer");
            yield return Tap(pad.dpad.right);
            Assert.True(s.on("invertSteer"));
            Focus(screen, "units");
            yield return Tap(pad.dpad.right);
            Assert.AreEqual("metric", s.str("units"));
            Assert.That(changes, Does.Contain("invertSteer").And.Contain("units"));
            var back = Settings.Load(store);
            Assert.True(back.on("invertSteer"));
            Assert.AreEqual("metric", back.str("units"));

            // a held graphics row waits for Apply; Circle / B asks Apply or Discard; Discard leaves it as it was
            Focus(screen, "shadows");
            yield return Tap(pad.buttonSouth);
            Assert.True(s.on("shadows"), "Shadows waits for Apply");
            Assert.AreEqual(1, screen.Pending().Count);
            yield return Tap(pad.buttonEast);
            Assert.True(screen.isOpen, "the leave prompt is up");
            yield return Tap(pad.dpad.right); // Apply, then Discard
            yield return Tap(pad.buttonSouth);
            Assert.False(screen.isOpen);
            Assert.True(s.on("shadows"), "discarded");
        }

        sealed class FakeWindow : IGameWindow
        {
            public DisplayState Now { get; private set; } = new DisplayState(WindowMode.Borderless, (1920, 1080));
            public (int wide, int high) Desktop => (1920, 1080);
            public IEnumerable<(int wide, int high)> Sizes => new[] { (1280, 720), (1920, 1080) };
            public bool CanTakeOver => true;
            public void Set(DisplayState state) => Now = state;
        }

        /// <summary>Full screen asks to be kept: Circle goes back, Cross keeps it, and closing the screen goes back</summary>
        [UnityTest]
        public IEnumerator FullScreenAsksToBeKept()
        {
            var window = new FakeWindow();
            var settings = Settings.Defaults();
            settings.Display = new GameDisplay(window, null);
            var screen = new SettingsScreen(settings);
            root.Add(screen.el);
            screen.Open(new SettingsOpen { cat = "graphics" });
            MenuNav.Frame(0.016f);
            yield return null;
            var ask = screen.el.Q("keep-yes").parent.parent.parent;
            bool Asking() { screen.Tick(0.016f); return ask.style.display == DisplayStyle.Flex; }

            Focus(screen, "displayMode");
            yield return Tap(pad.dpad.right);
            Assert.AreEqual(WindowMode.Full, window.Now.Mode);
            Assert.True(Asking());
            yield return Tap(pad.buttonEast);
            Assert.AreEqual((WindowMode.Borderless, false), (window.Now.Mode, Asking()), "back to what it was");
            Assert.True(screen.isOpen);

            yield return Tap(pad.dpad.right);
            Assert.True(Asking());
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual((WindowMode.Full, false), (window.Now.Mode, Asking()), "kept");

            yield return Tap(pad.dpad.left);
            yield return Tap(pad.dpad.left);
            Assert.AreEqual((WindowMode.Windowed, (1280, 720), false), (window.Now.Mode, window.Now.Size, Asking()), "a window needs no question");
            Assert.AreEqual("1280 x 720", screen.el.Q("row-screenSize").Q<Label>(className: "pv").text);

            yield return Tap(pad.dpad.right);
            yield return Tap(pad.dpad.right);
            Assert.True(Asking());
            screen.Close();
            Assert.AreEqual(WindowMode.Borderless, window.Now.Mode);
        }

        static void Focus(SettingsScreen screen, string id)
        {
            var e = screen.el.Q("row-" + id);
            screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById(id)), false);
            screen.screen.Focus(e);
        }

        /// <summary>
        /// a mouse click on <paramref name="el"/>, as far as the row sees it: a Button runs its action (a submit, since
        /// a pointer sent straight to it skips the panel's capture its Clickable needs), then the click bubbles up to the row
        /// </summary>
        static IEnumerator Click(VisualElement el)
        {
            if (el is Button b) using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
            var up = new Event { type = EventType.MouseUp, mousePosition = el.worldBound.center, button = 0, clickCount = 1 };
            using (EventBase e = ClickEvent.GetPooled(up)) { e.target = el; el.SendEvent(e); }
            yield return null;
        }

        /// <summary>BUG-251: the mouse switches a toggle from its pill, and a seg button picks only its own value</summary>
        [UnityTest]
        public IEnumerator MouseSwitchesPillsAndSegs()
        {
            var s = Settings.Defaults();
            var screen = new SettingsScreen(s);
            root.Add(screen.el);
            screen.Open(new SettingsOpen { overGame = false, onChange = _ => { } });
            yield return null;
            yield return null;
            foreach (var part in new[] { "tgl", "knob" })
            {
                foreach (var id in new[] { "timeTrials", "invertSteer" })
                {
                    screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById(id)), false);
                    yield return null;
                    bool was = s.on(id);
                    yield return Click(screen.el.Q("row-" + id).Q(className: part));
                    Assert.AreEqual(!was, s.on(id), $"a click on {id}'s .{part} switches it");
                }
            }
            screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById("units")), false);
            yield return null;
            var segs = screen.el.Q("row-units").Query<Button>(className: "segb").ToList();
            var metric = segs.Single(b => (string)b.userData == "metric");
            yield return Click(metric);
            Assert.AreEqual("metric", s.str("units"), "the seg picks its own value, and the row does not step on past it");
            yield return Click(metric);
            Assert.AreEqual("metric", s.str("units"), "a second click on it keeps it");
        }

        static string Default(VisualElement row) => row.Q<Button>(className: "dflt").text;

        /// <summary>a flag is one value on two pages: changed on Feature flags, its own category's row shows it, and back</summary>
        [UnityTest]
        public IEnumerator AFlagIsOneValueShownTwice()
        {
            var s = Settings.Defaults();
            var screen = new SettingsScreen(s);
            root.Add(screen.el);
            screen.Open(new SettingsOpen { overGame = false, onChange = _ => { }, cat = SettingsRows.Flags });
            MenuNav.Frame(0.016f);
            yield return null;
            yield return null;
            VisualElement flag = screen.el.Q("flag-speedFov"), home = screen.el.Q("row-speedFov");
            Assert.AreEqual("Default: Off", Default(flag));
            screen.screen.Focus(flag);
            yield return Tap(pad.dpad.right);
            Assert.True(s.on("speedFov"));
            foreach (var e in new[] { flag, home })
            {
                Assert.AreEqual("On", e.Q<Label>(className: "tv").text, e.name);
                Assert.AreEqual("Changed, put back to Off", Default(e), e.name);
            }
            yield return Tap(pad.rightStickButton);
            Assert.False(s.on("speedFov"), "R3 puts the focused row back");
            Assert.AreEqual("Default: Off", Default(home));
            yield return Tap(pad.rightStickButton);
            Assert.False(s.on("speedFov"), "nothing to put back");
        }

        /// <summary>Changed lists what differs, once each, keeps an edited row under the focus and drops one put back</summary>
        [UnityTest]
        public IEnumerator ChangedListsOnlyWhatDiffers()
        {
            var s = Settings.Defaults();
            s["speedFov"] = true;
            s["fov"] = 70.0;
            s.obj("keys")["jump"] = new List<object> { "KeyJ" };
            var screen = new SettingsScreen(s);
            root.Add(screen.el);
            screen.Open(new SettingsOpen { overGame = false, onChange = _ => { } });
            MenuNav.Frame(0.016f);
            yield return null;
            var changed = screen.el.Q<Button>("changed");
            NavScreen.Press(changed);
            yield return null;
            string[] Rows() => screen.el.Query(className: "srow").Where(NavScreen.Shown).ToList().Select(e => e.name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "row-speedFov", "row-fov", "row-keys" }, Rows(), "each once, the flag in its own category");
            Assert.AreEqual(1, screen.el.Query(className: "keyrow").Where(NavScreen.Shown).ToList().Count, "only the key that moved");

            var fov = screen.el.Q("row-fov");
            screen.screen.Focus(fov);
            yield return Tap(pad.dpad.left);
            yield return Tap(pad.dpad.left);
            Assert.AreEqual(68.0, s.num("fov"));
            Assert.AreSame(fov, screen.screen.focused, "stepped onto its default, it stays under the focus");
            screen.screen.Focus(screen.el.Q("row-speedFov"));
            yield return Tap(pad.rightStickButton);
            CollectionAssert.AreEquivalent(new[] { "row-keys" }, Rows(), "a put back relists");
            Assert.True(NavScreen.Shown(screen.screen.focused), "the focus moves to something shown");

            yield return Tap(pad.buttonEast);
            Assert.True(screen.isOpen, "Circle leaves the list first");
            Assert.False(changed.ClassListContains("on"));
        }

        /// <summary>the pause menu's time trials: nearest start first, each saying how far away its start is</summary>
        [UnityTest]
        public IEnumerator PauseListsTheNearestCourseFirst()
        {
            var pause = new PauseMenu(Settings.Defaults(), _ => { }, () => Time.realtimeSinceStartup);
            root.Add(pause.el);
            var info = new PauseInfo { resort = "Vail", place = "Born Free", metric = true, mode = Mode.free };
            info.courses.Add(new PauseCourse { id = "far", name = "Far", length = 2000, away = 3200 });
            info.courses.Add(new PauseCourse { id = "unknown", name = "Unknown", length = 900 });
            info.courses.Add(new PauseCourse { id = "near", name = "Near", length = 1800, away = 240 });
            info.courses.Add(new PauseCourse { id = "mid", name = "Mid", length = 1500, away = 800 });
            pause.Show(info);
            yield return null;
            var rows = pause.el.Query<Button>(className: "course").ToList();
            Assert.AreEqual(new[] { "course-near", "course-mid", "course-far", "course-unknown" }, rows.Select(r => r.name).ToArray(),
                "nearest first, a course with no distance last");
            Assert.AreEqual("1.80 km · 240 m away", rows[0].Q<Label>(className: "cl").text, "the length, then how far away");
            Assert.AreEqual("900 m", rows[3].Q<Label>(className: "cl").text, "no distance, no line for it");
        }

        [UnityTest]
        public IEnumerator PadWalksThePauseMenu()
        {
            var s = Settings.Defaults();
            var pause = new PauseMenu(s, _ => { }, () => Time.realtimeSinceStartup);
            root.Add(pause.el);
            PauseAction? got = null;
            pause.onAction = (a, _) => got = a;
            var info = new PauseInfo { resort = "Vail", place = "Born Free", metric = false, mode = Mode.free };
            info.courses.Add(new PauseCourse { id = "born-free", name = "Born Free", length = 1834.5 });
            pause.Show(info);
            MenuNav.Frame(0.016f);
            yield return null;
            yield return null;
            Assert.AreEqual("resume", Id(pause.screen.focused));
            var reached = new List<string> { "resume" };
            for (int i = 0; i < 30; i++)
            {
                var before = pause.screen.focused;
                yield return Tap(pad.dpad.down);
                if (pause.screen.focused == before) break;
                reached.Add(Id(pause.screen.focused));
            }
            TestContext.WriteLine(string.Join(", ", reached));
            CollectionAssert.IsSubsetOf(new[] { "resume", "restart", "map", "mode", "replay", "gear", "fun", "settings", "q-camera", "q-clouds", "q-timeOfDay", "q-playlist", "quit" }, reached);
            // right past the last sky opens Weather; its rows come into the walk
            pause.screen.Focus(pause.el.Q("q-clouds"));
            for (int i = 0; i < 10; i++) yield return Tap(pad.dpad.right);
            Assert.AreEqual("storm", s.str("clouds"));
            yield return Tap(pad.dpad.down);
            Assert.AreEqual("q-snowDay", Id(pause.screen.focused));
            yield return Tap(pad.dpad.up); // back onto Weather, still open
            Assert.AreEqual("q-clouds", Id(pause.screen.focused));
            Assert.True(pause.open);
            yield return Tap(pad.buttonEast); // resumes from the group too
            Assert.False(pause.open);
            Assert.AreEqual(PauseAction.resume, got);
        }
    }
}
