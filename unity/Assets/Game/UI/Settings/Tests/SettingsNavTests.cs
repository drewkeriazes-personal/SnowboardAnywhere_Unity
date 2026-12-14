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
    /// and so on through all of them: every row the screen draws for the pad is reached. Right on a toggle and on a seg
    /// changes it, the change is saved under `settings` at once, and it loads back. In the pause menu, down reaches every
    /// item, right on Weather opens its group, and Circle / B resumes.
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

        static string Id(VisualElement e) => e?.userData is Row r ? r.id : e?.ClassListContains("key") == true ? "slot" : e?.name;

        /// <summary>TS drawCredits: Credits lists the loaded tracks (title, artist, licence, source, playlist), or the no-music note</summary>
        [UnityTest]
        public IEnumerator CreditsListTheMusic()
        {
            var screen = new SettingsScreen(Settings.Defaults());
            root.Add(screen.el);
            var tracks = new List<Credit>
            {
                new Credit { title = "Bus Stop", artist = "HoliznaCC0", license = "CC0 1.0", url = "https://example.org/bus-stop", playlist = "Lofi hip-hop" },
                new Credit { title = "mine", playlist = "Mine" },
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
            Assert.That(host.Query<Label>().ToList().Select(l => l.text), Has.Some.StartsWith("No playlist shipped"));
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
            var want = SettingsRows.All.Where(r => r.kind != RowKind.info && r.kind != RowKind.custom && r.hidden?.Invoke() != true && !SettingsRows.CatHidden(SettingsRows.CatOf(r))).Select(r => r.id).ToList();
            TestContext.WriteLine($"reached {reached.Count}: {string.Join(", ", reached)}");
            Assert.IsEmpty(want.Where(id => !reached.Contains(id)).ToList(), "every row on the pad; missed");
            Assert.Contains("slot", reached.ToList(), "the key and button slots");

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

        static void Focus(SettingsScreen screen, string id)
        {
            var e = screen.el.Q("row-" + id);
            screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById(id)), false);
            screen.screen.Focus(e);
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
            CollectionAssert.IsSubsetOf(new[] { "resume", "restart", "map", "mode", "replay", "settings", "q-camera", "q-clouds", "q-timeOfDay", "q-playlist", "quit" }, reached);
            // right past the last sky opens Weather; its rows come into the walk
            pause.screen.Focus(pause.el.Q("q-clouds"));
            for (int i = 0; i < 10; i++) yield return Tap(pad.dpad.right);
            Assert.AreEqual("storm", s.str("clouds"));
            yield return Tap(pad.dpad.down);
            Assert.AreEqual("q-snowDay", Id(pause.screen.focused));
            yield return Tap(pad.buttonEast); // closes the group onto Weather
            Assert.AreEqual("q-clouds", Id(pause.screen.focused));
            Assert.True(pause.open);
            yield return Tap(pad.buttonEast); // resumes
            Assert.False(pause.open);
            Assert.AreEqual(PauseAction.resume, got);
        }
    }
}
