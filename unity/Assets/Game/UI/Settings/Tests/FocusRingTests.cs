using System.Collections;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The pad's focus look on the menus (TS theme.css .nav-focus): every main menu item focused shows its gold ring,
    /// RIDE and the pause menu's primary buttons with TS's dark gap inside it, no ring is cut by the list it is in, a
    /// selected mode card keeps its bottom bar, and the pause rows and Settings keep their gold borders. A virtual pad
    /// moves the focus once, so the ring follows the pad, not only <see cref="NavScreen.Focus"/>.
    /// </summary>
    public sealed class FocusRingTests : InputTestFixture
    {
        static readonly Color Accent = new Color32(0xff, 0xd1, 0x66, 0xff), BgDeep = new Color32(0x06, 0x0a, 0x14, 0xff);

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
            // alone in a fresh scene, as MenuLayoutTests: a game left running by another test would drive the menus too
            var scene = SceneManager.CreateScene("Focus ring test " + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene"))
                    yield return SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Focus ring test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 720;
            Viewport.Track(root);
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            Object.Destroy(go);
            yield return null;
        }

        static VisualElement Ring(VisualElement item) => item.Children().FirstOrDefault(c => c.ClassListContains("focus-ring"));

        static void AreColor(Color want, Color got, string what) =>
            Assert.That(Vector4.Distance(want, got), Is.LessThan(0.01f), $"{what}: {got} is not {want}");

        /// <summary>the item's ring shows, gold, `spread` px outside its box on every side and cut by no list</summary>
        static void ShowsRing(VisualElement item, float spread, string what)
        {
            var ring = Ring(item);
            Assert.NotNull(ring, $"{what} has a focus ring");
            var st = ring.resolvedStyle;
            Assert.AreEqual(1f, st.opacity, $"{what}: the ring shows");
            Assert.AreEqual(2f, st.borderLeftWidth, $"{what}: 2 px");
            Assert.AreEqual(2f, st.borderBottomWidth, $"{what}: 2 px");
            AreColor(Accent, st.borderTopColor, $"{what}: gold");
            AreColor(Accent, st.borderRightColor, $"{what}: gold");
            Rect r = ring.worldBound, b = item.worldBound;
            Assert.AreEqual(b.xMin - spread, r.xMin, 0.5f, $"{what}: the ring's left edge");
            Assert.AreEqual(b.yMin - spread, r.yMin, 0.5f, $"{what}: the ring's top edge");
            Assert.AreEqual(b.xMax + spread, r.xMax, 0.5f, $"{what}: the ring's right edge");
            Assert.AreEqual(b.yMax + spread, r.yMax, 0.5f, $"{what}: the ring's bottom edge");
            for (var p = item.hierarchy.parent; p != null; p = p.hierarchy.parent)
                if (p.ClassListContains("unity-scroll-view__content-viewport"))
                    Assert.True(p.worldBound.Contains(r.min + Vector2.one * 0.5f) && p.worldBound.Contains(r.max - Vector2.one * 0.5f),
                        $"{what}: the ring {r} is cut by its list's viewport {p.worldBound}");
        }

        /// <summary>RIDE and the primaries: TS `0 0 0 3px var(--bg-deep), 0 0 0 5px var(--accent)`</summary>
        static void ShowsGap(VisualElement item, string what)
        {
            ShowsRing(item, 5, what);
            var inner = Ring(item).Q(className: "focus-in").resolvedStyle;
            Assert.AreEqual(3f, inner.borderTopWidth, $"{what}: the 3 px gap");
            Assert.AreEqual(3f, inner.borderLeftWidth, $"{what}: the 3 px gap");
            AreColor(BgDeep, inner.borderTopColor, $"{what}: the gap is --bg-deep");
        }

        static void HasGoldBorder(VisualElement e, string what)
        {
            var st = e.resolvedStyle;
            Assert.AreEqual(2f, st.borderTopWidth, $"{what}: a 2 px border");
            AreColor(Accent, st.borderTopColor, $"{what}: gold");
        }

        /// <summary>
        /// A ring is a child, and a TextElement with a child loses its text measure: a button sized by its own text (the
        /// corner links, "reset to resort start") must keep its text on one line, not shrink to its padding and wrap at
        /// every letter, also after its text changes.
        /// </summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator TextButtonsWithARingKeepTheirTextOnOneLine()
        {
            var menu = new MainMenu(new MenuInfo
            {
                place = "Mid-Vail", region = "Colorado", facts = "195 runs", resortName = "Vail", resortMeta = "31 lifts",
                start = "Starts at Born Free", built = 3,
            });
            var line = new AccountLine(menu.account, FirebaseAccount.Unavailable(""), () => { });
            root.Add(menu.el);
            menu.Show();
            menu.SetStart("Continues at your map drop-in", true); // shows "reset to resort start"
            yield return null;
            yield return null;
            var texts = menu.el.Query<Button>().Where(b => !string.IsNullOrEmpty(b.text) && !b.parent.ClassListContains("seg"))
                .Where(b => b.resolvedStyle.display != DisplayStyle.None).ToList();
            Assert.That(texts.Select(b => b.text), Has.Member("reset to resort start"), "the text buttons include the start links");
            Assert.That(texts, Has.Member(line.link), "and the account link");
            foreach (var b in texts) OnOneLine(b);

            line.link.text = "A much longer account label";
            yield return null;
            yield return null;
            yield return null;
            OnOneLine(line.link);
        }

        static void OnOneLine(Button b)
        {
            var size = b.MeasureTextSize(b.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            Assert.GreaterOrEqual(b.contentRect.width + 0.5f, size.x, $"'{b.text}': as wide as its text");
            Assert.Less(b.contentRect.height, size.y * 1.5f, $"'{b.text}': one line high");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator EveryMainMenuItemShowsTheGoldRing()
        {
            root.AddToClassList("reduce-motion"); // the ring snaps on, so each check reads it at once
            var menu = new MainMenu(new MenuInfo
            {
                place = "Mid-Vail", region = "Colorado", facts = "195 runs", resortName = "Vail", resortMeta = "31 lifts",
                start = "Starts at Born Free", built = 3,
            });
            var line = new AccountLine(menu.account, FirebaseAccount.Unavailable(""), () => { });
            root.Add(menu.el);
            menu.Show();
            MenuNav.Push(menu.nav);
            yield return null;
            MenuNav.Frame(0.016f); // a frame with no direction held, so the next press counts
            yield return null;
            var ride = menu.el.Q<Button>("ride");
            ShowsGap(ride, "RIDE, focused when the menu opens");

            Press(pad.dpad.down);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(pad.dpad.down);
            yield return null;
            MenuNav.Frame(0.016f);
            yield return null;
            Assert.AreNotSame(ride, menu.nav.focused, "D-pad down moved the focus");
            Assert.AreEqual(0f, Ring(ride).resolvedStyle.opacity, "RIDE's ring goes with the focus");
            ShowsRing(menu.nav.focused, 2, "the item D-pad down reached");

            var items = menu.nav.Items();
            Assert.That(items, Has.Member(line.link), "the account line's link is a menu item");
            foreach (var item in items)
            {
                menu.nav.Focus(item);
                yield return null;
                string what = $"{item.name} {(item as Button)?.text}".Trim();
                if (item == ride) ShowsGap(item, what);
                else if (item.parent.ClassListContains("seg"))
                {
                    // TS clips the ring in .seg (overflow hidden) too: the bar and the wash inside show
                    var inner = Ring(item).Q(className: "focus-in").resolvedStyle;
                    Assert.AreEqual(1f, Ring(item).resolvedStyle.opacity, $"{what}: shows");
                    Assert.AreEqual(3f, inner.borderLeftWidth, $"{what}: the 3 px bar");
                    AreColor(Accent, inner.borderLeftColor, $"{what}: gold bar");
                }
                else ShowsRing(item, 2, what);
            }

            var on = menu.el.Q<Button>(Mode.free.ToString());
            Assert.True(on.ClassListContains("on"));
            menu.nav.Focus(on);
            yield return null;
            Assert.AreEqual(3f, on.resolvedStyle.borderBottomWidth, "the selected card keeps its 3 px bottom bar");
            AreColor(Accent, on.resolvedStyle.borderBottomColor, "gold");

            // without Reduce motion the ring fades in over TS's 0.15 s
            root.RemoveFromClassList("reduce-motion");
            menu.nav.Focus(items.First(i => i != ride));
            yield return null;
            menu.nav.Focus(ride);
            yield return null;
            Assert.Less(Ring(ride).resolvedStyle.opacity, 1f, "fading in");
            yield return new WaitForSecondsRealtime(0.3f);
            ShowsGap(ride, "RIDE after the fade");
            line.Dispose();
            menu.Dispose();
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator PausePrimariesShowTheGapAndRowsAndSettingsStayGold()
        {
            root.AddToClassList("reduce-motion");
            var s = Settings.Defaults();
            var pause = new PauseMenu(s, _ => { }, () => Time.realtimeSinceStartup);
            root.Add(pause.el);
            var info = new PauseInfo { resort = "Vail", place = "Riva Ridge", mode = Mode.free };
            info.courses.Add(new PauseCourse { id = "born-free", name = "Born Free", length = 1834.5, away = 120 });
            pause.Show(info);
            yield return null;
            yield return null;
            var resume = pause.el.Q<Button>("resume");
            Assert.AreSame(resume, pause.screen.focused, "the pause menu opens on RESUME");
            ShowsGap(resume, "RESUME");
            Assert.AreEqual(1f, resume.resolvedStyle.borderTopWidth, "RESUME's own border is unchanged");

            foreach (var name in new[] { "restart", "map", "mode", "replay", "settings" })
            {
                var item = pause.el.Q<Button>(name);
                pause.screen.Focus(item);
                yield return null;
                ShowsRing(item, 2, $"the pause menu's {name.ToUpperInvariant()}");
            }
            var quit = pause.el.Q<Button>(className: "quit");
            pause.screen.Focus(quit);
            yield return null;
            ShowsRing(quit, 2, "Quit to main menu");

            var row = pause.el.Q("q-camera");
            pause.screen.Focus(row);
            yield return null;
            HasGoldBorder(row, "a pause quick row");

            NavScreen.Press(pause.el.Q("mode"));
            yield return null;
            yield return null;
            var free = pause.el.Q<Button>("freeride");
            Assert.AreSame(free, pause.modeScreen.focused, "the Mode page opens on FREE RIDE");
            ShowsGap(free, "FREE RIDE");
            NavScreen.Press(pause.el.Q("tab-trial"));
            yield return null;
            yield return null;
            var course = pause.el.Q<Button>("course-born-free");
            pause.modeScreen.Focus(course);
            yield return null;
            ShowsRing(course, 2, "a time trial course");
            pause.Hide();

            var settings = new SettingsScreen(s);
            root.Add(settings.el);
            settings.Open(new SettingsOpen { overGame = true, onChange = _ => { } });
            yield return null;
            yield return null;
            var srow = settings.screen.Items().First(e => e.ClassListContains("srow"));
            settings.screen.Focus(srow);
            yield return null;
            AreColor(Accent, srow.resolvedStyle.borderTopColor, "a Settings row is gold");
            var cat = settings.screen.Items().First(e => e.ClassListContains("cat"));
            settings.screen.Focus(cat);
            yield return null;
            HasGoldBorder(cat, "a Settings category");
            settings.Close();
        }
    }
}
