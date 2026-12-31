using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The menus at the window sizes and UI scales a player uses (1280x720, 1920x1080 and 1024x768, at UI scale 0.8, 1
    /// and 1.5; the panel is the window over the scale, as UiPanel sets it): the main menu, the pause menu and its Mode
    /// page, and every settings category. Nothing pressable overlaps another, everything pressable is on screen or in a
    /// list that scrolls, and no label needs more room than it has. Then the time trial list with Vail's 187 courses
    /// scrolls with the wheel and keeps the pad's focus in view, and the settings screen's close button does what Esc
    /// and Circle / B do.
    /// </summary>
    public sealed class MenuLayoutTests : InputTestFixture
    {
        static readonly (int w, int h)[] Windows = { (1280, 720), (1920, 1080), (1024, 768) };
        static readonly float[] Scales = { 0.8f, 1f, 1.5f };
        const float Slack = 1.5f;

        Gamepad pad;
        Keyboard kb;
        GameObject go;
        VisualElement root;

        public override void Setup()
        {
            base.Setup();
            pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            kb = InputSystem.AddDevice<Keyboard>();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            // alone in a fresh scene, as SettingsNavTests: a game left running by another test would drive the menus too
            var scene = SceneManager.CreateScene("Menu layout test " + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene")) yield return SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Menu layout test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            Viewport.Track(root);
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            Object.Destroy(go);
            yield return null;
        }

        IEnumerator Size(float w, float h)
        {
            root.style.width = w; root.style.height = h;
            yield return null;
            yield return null;
            yield return null;
        }

        IEnumerator Tap(UnityEngine.InputSystem.Controls.ButtonControl b)
        {
            Press(b);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(b);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        static PauseInfo VailInfo(int courses, string ridden)
        {
            var info = new PauseInfo
            {
                resort = "Vail", place = "Riva Ridge", metric = false, mode = ridden == null ? Mode.free : Mode.trial, course = ridden,
                run = (754.2, 5210.4, 1021.7, 24.6), dayRuns = 3, dayVertical = 2400, replayBlocked = "Not ported yet (FEAT-655)",
            };
            for (int i = 0; i < courses; i++)
            {
                string name = i % 7 == 0 ? $"Riva Ridge to Lower Born Free and Gitalong Road {i}" : $"Course {i}";
                info.courses.Add(new PauseCourse { id = "c" + i, name = name, length = 900 + i * 13, best = i % 3 == 0 ? 95.4 + i : (double?)null });
            }
            return info;
        }

        /// <summary>Vail's menu, a preview pack, with the account line at its longest: a guest with the no-config reason</summary>
        static MainMenu VailMenu()
        {
            var menu = new MainMenu(new MenuInfo
            {
                place = "Mid-Vail and the Back Bowls", region = "Colorado",
                facts = "Elev. 11,570 ft at the top · 195 runs · 31 lifts · 3,450 ft vertical",
                resortName = "Vail", resortMeta = "top 11,570 ft · 3,450 ft vertical · 195 runs · 31 lifts",
                start = "Starts at Born Free", built = 3, preview = true,
            });
            new AccountLine(menu.account, FirebaseAccount.Unavailable("Sign-in is off: this build has no Firebase config. You can play as a guest."), () => { });
            menu.SetVersion("v19 (v20 is out)");
            return menu;
        }

        /// <summary>the page at a resort with nothing built, whose cards say the most</summary>
        static FunSheet Fun(Settings s)
        {
            var state = new FunState(new SnowboardAnywhere.Sim.MemorySaveStore(), s, FunSheetTests.Shipped);
            var keys = new KeyLabels(s, k => k);
            var world = new FunWorld { Resort = "Park City Mountain" };
            return new FunSheet(FunSheetTests.Shipped) { Cards = () => state.Cards(world, keys) };
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MenusFitEveryWindowAndScale()
        {
            var s = Settings.Defaults();
            var menu = VailMenu();
            var pause = new PauseMenu(s, _ => { }, () => Time.realtimeSinceStartup);
            var settings = new SettingsScreen(s);
            menu.FunNews = () => (13, "Challenge ghosts  ·  Soak up a landing  ·  Rider and outfits"); // as long as it gets
            var fun = Fun(s);
            root.Add(menu.el); root.Add(pause.el); root.Add(settings.el);
            var problems = new List<string>();
            foreach (var (w, h) in Windows)
                foreach (var scale in Scales)
                {
                    string at = $"{w}x{h} at {scale}";
                    yield return Size(w / scale, h / scale);
                    Assert.AreEqual(w / scale <= Viewport.NarrowWidth, root.ClassListContains("narrow"), $"{at}: narrow");
                    Assert.AreEqual(h / scale <= Viewport.ShortHeight, root.ClassListContains("short"), $"{at}: short");

                    menu.Show();
                    yield return null;
                    problems.AddRange(Check(menu.el, $"{at} main menu"));
                    menu.Hide();

                    pause.Show(VailInfo(187, null));
                    yield return null;
                    yield return null;
                    problems.AddRange(Check(pause.el, $"{at} pause"));
                    NavScreen.Press(pause.el.Q("mode"));
                    yield return null;
                    NavScreen.Press(pause.el.Q("tab-trial"));
                    yield return null;
                    yield return null;
                    problems.AddRange(Check(pause.el, $"{at} pause > Mode > Time trial"));
                    NavScreen.Press(pause.el.Q("tab-outrun"));
                    yield return null;
                    problems.AddRange(Check(pause.el, $"{at} pause > Mode > Outrun"));
                    pause.Hide();

                    fun.Open(pause.el, "Park City Mountain", false, () => { });
                    yield return null;
                    yield return null;
                    problems.AddRange(Check(fun.el, $"{at} fun stuff"));
                    fun.Close();

                    settings.Open(new SettingsOpen { overGame = true, onChange = _ => { } });
                    foreach (var (cat, _) in SettingsRows.CATEGORIES.Where(c => !SettingsRows.CatHidden(c.id)))
                    {
                        settings.OpenCat(cat, true);
                        yield return null;
                        yield return null;
                        problems.AddRange(Check(settings.el, $"{at} settings > {cat}"));
                    }
                    settings.Close();
                }
            foreach (var p in problems) TestContext.WriteLine(p);
            Assert.IsEmpty(problems, $"{problems.Count} layout problems (each is printed above)");
        }

        // ---------------------------------------------------------------- the checks

        static bool Shown(VisualElement e)
        {
            for (var p = e; p != null; p = p.hierarchy.parent)
            {
                var st = p.resolvedStyle;
                if (st.display == DisplayStyle.None || st.visibility == Visibility.Hidden || st.opacity == 0) return false;
            }
            return e.worldBound.width > 0 && e.worldBound.height > 0;
        }

        /// <summary>what of the element shows: its box cut by the viewport of every list it is in</summary>
        static Rect Visible(VisualElement e, out bool inList)
        {
            Rect r = e.worldBound;
            inList = false;
            for (var p = e.hierarchy.parent; p != null; p = p.hierarchy.parent)
            {
                if (!p.ClassListContains("unity-scroll-view__content-viewport")) continue;
                inList = true;
                r = Cut(r, p.worldBound);
            }
            return r;
        }

        static Rect Cut(Rect a, Rect b)
        {
            float x0 = Mathf.Max(a.xMin, b.xMin), y0 = Mathf.Max(a.yMin, b.yMin);
            float x1 = Mathf.Min(a.xMax, b.xMax), y1 = Mathf.Min(a.yMax, b.yMax);
            return x1 > x0 && y1 > y0 ? Rect.MinMaxRect(x0, y0, x1, y1) : Rect.zero;
        }

        static string Name(VisualElement e)
        {
            string text = e is TextElement te && !string.IsNullOrEmpty(te.text) ? te.text : e.Q<Label>()?.text;
            string t = string.IsNullOrEmpty(text) ? "" : $" \"{text}\"";
            return $"{e.GetType().Name}#{e.name}.{string.Join(".", e.GetClasses().Where(c => !c.StartsWith("unity-")))}{t}";
        }

        /// <summary>overlapping or off-screen pressables, and labels too small for their text</summary>
        List<string> Check(VisualElement screen, string at)
        {
            var problems = new List<string>();
            Rect panel = root.worldBound;
            var items = screen.Query<VisualElement>().Where(e => (e is Button || e.ClassListContains("nav")) && Shown(e)).ToList();
            var seen = new List<(VisualElement e, Rect r)>();
            foreach (var e in items)
            {
                var r = Visible(e, out bool inList);
                if (r.width <= 0) { if (!inList) problems.Add($"{at}: {Name(e)} is cut off entirely"); continue; }
                var b = e.worldBound;
                bool off = b.xMax > panel.xMax + Slack || b.yMax > panel.yMax + Slack || b.xMin < panel.xMin - Slack || b.yMin < panel.yMin - Slack;
                if (!inList && off)
                    problems.Add($"{at}: {Name(e)} at {e.worldBound} is off the {panel.width:F0}x{panel.height:F0} panel");
                foreach (var (o, or) in seen)
                {
                    if (o.Contains(e) || e.Contains(o)) continue;
                    var c = Cut(Shrink(r), Shrink(or));
                    if (c.width > 0) problems.Add($"{at}: {Name(e)} overlaps {Name(o)}");
                }
                seen.Add((e, r));
            }
            foreach (var l in screen.Query<Label>().Where(x => !string.IsNullOrEmpty(x.text) && Shown(x)).ToList())
            {
                var box = l.contentRect;
                var shown = Visible(l, out bool inList);
                if (inList && shown != l.worldBound) continue; // scrolled partly out of its list
                bool wraps = l.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                bool ellipsis = l.resolvedStyle.textOverflow == TextOverflow.Ellipsis;
                const VisualElement.MeasureMode free = VisualElement.MeasureMode.Undefined;
                var need = wraps
                    ? l.MeasureTextSize(l.text, box.width, VisualElement.MeasureMode.Exactly, float.NaN, free)
                    : l.MeasureTextSize(l.text, float.NaN, free, float.NaN, free);
                if (!wraps && !ellipsis && need.x > box.width + Slack)
                    problems.Add($"{at}: {Name(l)} needs {need.x:F0} px wide, has {box.width:F0}");
                if (need.y > box.height + Slack) problems.Add($"{at}: {Name(l)} needs {need.y:F0} px high, has {box.height:F0}");
            }
            return problems;
        }

        static Rect Shrink(Rect r) => Rect.MinMaxRect(r.xMin + Slack, r.yMin + Slack, r.xMax - Slack, r.yMax - Slack);

        // ---------------------------------------------------------------- the time trial list

        static bool InView(VisualElement e)
        {
            var list = e.GetFirstAncestorOfType<ScrollView>();
            var v = list.contentViewport.worldBound;
            return e.worldBound.yMin >= v.yMin - Slack && e.worldBound.yMax <= v.yMax + Slack;
        }

        [UnityTest]
        public IEnumerator TimeTrialListScrolls([Values(1f, 1.5f)] float scale)
        {
            yield return Size(1280 / scale, 720 / scale);
            var pause = new PauseMenu(Settings.Defaults(), _ => { }, () => Time.realtimeSinceStartup);
            root.Add(pause.el);
            string got = null;
            pause.onAction = (a, c) => { if (a == PauseAction.trial) got = c; };
            pause.Show(VailInfo(187, "c150"));
            MenuNav.Frame(0.016f);
            yield return null;
            NavScreen.Press(pause.el.Q("mode"));
            yield return null;
            yield return null;
            var focused = MenuNav.top.focused;
            Assert.AreEqual("course-c150", focused.name, "Mode opens on the course being ridden");
            Assert.True(InView(focused), "the ridden course is in view as Mode opens");
            var list = focused.GetFirstAncestorOfType<ScrollView>();
            Assert.Greater(list.contentViewport.layout.height, 88, "the list keeps room between the head and the foot");

            for (int i = 0; i < 30; i++)
            {
                yield return Tap(pad.dpad.down);
                Assert.True(InView(MenuNav.top.focused), $"down {i + 1}: the focused course stays in view");
            }
            for (int i = 0; i < 40; i++)
            {
                yield return Tap(pad.dpad.up);
                Assert.True(InView(MenuNav.top.focused), $"up {i + 1}: the focused course stays in view");
            }

            float before = list.scrollOffset.y;
            var wheel = new Event { type = EventType.ScrollWheel, delta = new Vector2(0, -12), mousePosition = list.contentViewport.worldBound.center };
            using (var e = WheelEvent.GetPooled(wheel))
            {
                e.target = list.contentViewport;
                list.contentViewport.SendEvent(e);
            }
            yield return null;
            Assert.AreNotEqual(before, list.scrollOffset.y, "the wheel scrolls the list");

            yield return Tap(pad.buttonSouth);
            Assert.NotNull(got, "Cross rides the focused course");
            Assert.False(pause.open);
        }

        // ---------------------------------------------------------------- the close button is Esc

        public enum Way { Esc, Circle, Close }

        IEnumerator Back(SettingsScreen screen, Way way)
        {
            if (way == Way.Esc) yield return Tap(kb.escapeKey);
            else if (way == Way.Circle) yield return Tap(pad.buttonEast);
            else { NavScreen.Press(screen.el.Q<Button>("close")); yield return null; }
        }

        [UnityTest]
        public IEnumerator CloseDoesWhatEscDoes([Values(false, true)] bool overGame, [Values] Way way)
        {
            yield return Size(1280, 720);
            var s = Settings.Defaults();
            var screen = new SettingsScreen(s);
            root.Add(screen.el);
            int closed = 0;
            void Open() => screen.Open(new SettingsOpen { overGame = overGame, onChange = _ => { }, onClose = () => closed++ });

            Open();
            MenuNav.Frame(0.016f);
            yield return null;
            yield return Back(screen, way);
            Assert.False(screen.isOpen, $"{way}: closes");
            Assert.AreEqual(1, closed);

            Open();
            var search = screen.el.Q<TextField>("search");
            search.value = "fog";
            yield return null;
            yield return Back(screen, way);
            Assert.True(screen.isOpen, $"{way}: a search typed clears first");
            Assert.AreEqual("", search.value);
            yield return Back(screen, way);
            Assert.False(screen.isOpen, $"{way}: then closes");
            Assert.AreEqual(2, closed);

            Open();
            screen.OpenCat(SettingsRows.CatOf(SettingsRows.ById("shadows")), false);
            screen.screen.Focus(screen.el.Q("row-shadows"));
            screen.screen.Handle(Intent.select, true);
            Assert.AreEqual(1, screen.Pending().Count);
            yield return Back(screen, way);
            Assert.True(screen.isOpen, $"{way}: graphics changes waiting ask first");
            Assert.AreEqual(DisplayStyle.Flex, screen.el.Q(className: "leave").style.display.value);
            screen.Close();
        }
    }
}
