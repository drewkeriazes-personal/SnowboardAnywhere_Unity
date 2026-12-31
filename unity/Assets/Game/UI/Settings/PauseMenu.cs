using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-455 (U-72): the TS FEAT-128 pause menu (ui/PauseMenu.ts, layout B): one column on the left over the live
    /// game. Where you are and this run's stats on top; Resume, Restart, Map, Mode, Replay, Gear, What's new, Settings; the quick toggles
    /// (camera, weather, time of day, music; left / right change them at once) with Weather opening to Snow, New snow and
    /// Valley fog under it (FEAT-169); Quit to main menu and Quit game beside the hint bar, each pressed twice. Mode opens its own screen: Free
    /// ride, a time trial course, or Outrun with its options. B / Esc resumes. The quick rows are SettingsRows' rows.
    /// </summary>
    public sealed class PauseMenu
    {
        public readonly VisualElement el = new VisualElement { name = "pause" };
        public bool open { get; private set; }
        /// <summary>a menu action; the string is the course id for trial</summary>
        public Action<PauseAction, string> onAction;
        /// <summary>Settings from here (the screen opens over the game)</summary>
        public Action openSettings;
        /// <summary>the gear room from here, the ride still paused behind it</summary>
        public Action openGear;
        /// <summary>the What's new page over this menu, what is new on it, and shutting it with the pause</summary>
        public Action openFun, closeFun;
        public Func<int> funCount;
        /// <summary>closes the Settings screen opened from here, with the pause (a listening slot stops, a change waiting drops)</summary>
        public Action closeSettings;
        public readonly NavScreen screen, modeScreen;
        /// <summary>the hour of the day now, for the head (null: the pack's sun); read again after a quick row changes it</summary>
        public Func<double?> dayHour;

        static readonly string[] QUICK = { "camera", "clouds", "timeOfDay", "dayClock", "playlist" };
        static readonly string[] WEATHER_SUB = { "snowDay", "newSnow", "valleyFog" };
        static readonly string[] OUTRUN_ROWS = { "outrun.difficulty", "outrun.escape", "outrun.gentle" };
        static readonly (Mode id, string label)[] MODES = { (Mode.free, "Free ride"), (Mode.trial, "Time trial"), (Mode.outrun, "Outrun") };
        /// <summary>the Weather group's open state, kept for the session, not saved</summary>
        static bool weatherOpen;

        readonly Settings settings;
        readonly Action<string> onChange;
        readonly VisualElement col, mainEl, modeEl, hintBar, coursesEl, qsub, qhead;
        /// <summary>Main and the Mode page scroll between the head and the foot (TS #pause .col overflow-y: auto)</summary>
        readonly ScrollView body;
        readonly Label resortEl, placeEl, statsEl;
        readonly List<Texture2D> textures = new List<Texture2D>();
        PauseInfo info;
        Mode modeTab;
        /// <summary>the quit button pressed once, until its time is up; another press of it quits</summary>
        string armed;
        float armedAt;
        const float ArmedSeconds = 3;
        static readonly (string id, string label)[] QUITS = { ("quit", "Quit to main menu"), ("quitGame", "Quit game") };
        readonly Func<float> clock;

        public PauseMenu(Settings settings, Action<string> onChange, Func<float> clock)
        {
            this.settings = settings;
            this.onChange = onChange;
            this.clock = clock;
            el.styleSheets.Add(UnityEngine.Resources.Load<StyleSheet>("SnowboardAnywhere/Settings"));
            el.pickingMode = PickingMode.Position;
            // TS #pause's gradient has stops in px and in % of the width, so each stretch between two is a ramp of its own that
            // Settings.uss places: a resize moves them and makes no new texture
            var shades = SettingsScreen.Add(el, "shades");
            shades.pickingMode = PickingMode.Ignore;
            shades.Add(Shade.Make("shade-col", true, textures, (0, 0.9f), (1, 0.78f)));
            shades.Add(Shade.Make("shade-mid", true, textures, (0, 0.78f), (1, 0.2f)));
            shades.Add(Shade.Make("shade-far", true, textures, (0, 0.2f), (1, 0)));
            col = SettingsScreen.Add(el, "col");
            var head = SettingsScreen.Add(col, "head");
            resortEl = SettingsScreen.Text(head, "eyebrow", "");
            placeEl = SettingsScreen.Text(head, "place", "");
            statsEl = SettingsScreen.Text(head, "stats", "");
            statsEl.enableRichText = true;

            body = new ScrollView(ScrollViewMode.Vertical)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden,
            };
            body.AddToClassList("body");
            col.Add(body);
            mainEl = SettingsScreen.Add(body, "main");
            var list = SettingsScreen.Add(mainEl, "list");
            foreach (var (a, label) in new[] { ("resume", "RESUME"), ("restart", "RESTART"), ("map", "MAP"), ("mode", "MODE"),
                ("replay", "REPLAY"), ("gear", "GEAR"), ("fun", "WHAT'S NEW"), ("settings", "SETTINGS") })
            {
                var b = SettingsScreen.Btn(list, "item", "", () => Press(a));
                b.name = a;
                b.AddToClassList("nav");
                if (a == "resume") b.AddToClassList("primary");
                FocusRing.Add(b, a == "resume" ? FocusLook.Gap : FocusLook.Bar);
                SettingsScreen.Text(b, "lbl", label);
                SettingsScreen.Text(b, "v", "").name = "v-" + a;
            }
            var quick = SettingsScreen.Add(mainEl, "quick");
            SettingsScreen.Text(quick, "sh", "QUICK");
            foreach (var q in QUICK)
            {
                if (q != "clouds") { QRow(quick, q, PauseText.QuickLabel[q]); continue; }
                var group = SettingsScreen.Add(quick, "qgroup");
                qhead = QRow(group, q, PauseText.QuickLabel[q]);
                qhead.AddToClassList("qhead");
                SettingsScreen.Text(qhead.Q(className: "lblbox"), "sum", "").name = "sum";
                qsub = SettingsScreen.Add(group, "qsub");
                foreach (var r in WEATHER_SUB) QRow(qsub, r, PauseText.QuickLabel[r]);
            }

            modeEl = SettingsScreen.Add(body, "modep");
            SettingsScreen.Text(modeEl, "sh", "MODE");
            var tabs = SettingsScreen.Add(modeEl, "tabs");
            foreach (var (m, label) in MODES)
            {
                var b = SettingsScreen.Btn(tabs, "tab", label.ToUpperInvariant(), () => ShowMode(m, false));
                b.name = "tab-" + m;
                b.AddToClassList("nav");
                b.userData = m;
            }
            tabs[0].AddToClassList("first");
            var free = Body(Mode.free, "Ride anywhere. Time trial gates show only if they are on in Settings.");
            Go(free, "freeride", "FREE RIDE", true);
            coursesEl = SettingsScreen.Add(Body(Mode.trial, "Pick a course: you start just above its start gate."), "courses");
            var outrun = Body(Mode.outrun, "A snow monster chases you down the mountain. Stay ahead, or get eaten.");
            foreach (var r in OUTRUN_ROWS) { var label = SettingsRows.ById(r).label.Replace("Outrun ", ""); QRow(outrun, r, char.ToUpperInvariant(label[0]) + label.Substring(1)); }
            Go(outrun, "outrunStart", "START THE CHASE", true);
            Go(outrun, "outrunStop", "STOP OUTRUN", false).AddToClassList("ghost");
            modeEl.style.display = DisplayStyle.None;

            var foot = SettingsScreen.Add(col, "foot");
            hintBar = SettingsScreen.Add(foot, "hintbar");
            var quits = SettingsScreen.Add(foot, "quits");
            foreach (var (id, label) in QUITS)
            {
                var qb = SettingsScreen.Btn(quits, "quit", label, () => Press(id));
                FocusRing.Add(qb, FocusLook.Bar);
                qb.name = id;
                qb.AddToClassList("nav");
            }

            screen = new NavScreen(col)
            {
                primary = () => el.Q("resume"),
                // B / Esc resumes from anywhere: the Weather group opens and folds with the focus, so it needs no back step
                onBack = () => Go(PauseAction.resume),
                onIntent = (i, down) => down && RowIntent(screen, i),
                onInputKind = Hints,
                // moving onto Weather drops its rows open, and moving off the group folds them away
                onFocus = f => { if (InWeatherGroup(f) != weatherOpen) SetWeather(!weatherOpen, false); Hints(); },
            };
            modeScreen = new NavScreen(modeEl)
            {
                primary = () =>
                {
                    var b = modeEl.Q("body-" + modeTab);
                    return b.Query(className: "go").Where(NavScreen.Shown).First() ?? b.Query(className: "course").Where(x => x.ClassListContains("on")).First() ?? b.Query(className: "nav").First();
                },
                onBack = CloseMode,
                onIntent = (i, down) =>
                {
                    if (!down) return false;
                    if (i == Intent.prevCat || i == Intent.nextCat) { int k = Array.FindIndex(MODES, m => m.id == modeTab); ShowMode(MODES[(k + (i == Intent.nextCat ? 1 : -1) + MODES.Length) % MODES.Length].id, true); return true; }
                    if (i == Intent.select && modeScreen.focused?.userData is Mode m2) { ShowMode(m2, true); return true; }
                    return RowIntent(modeScreen, i);
                },
                onInputKind = Hints,
            };
            SetWeather(weatherOpen, false);
            el.style.display = DisplayStyle.None;
        }

        VisualElement Body(Mode m, string text)
        {
            var b = SettingsScreen.Add(modeEl, "mbody");
            b.name = "body-" + m;
            SettingsScreen.Text(b, "p", text);
            return b;
        }

        Button Go(VisualElement parent, string action, string label, bool primary)
        {
            var b = SettingsScreen.Btn(parent, "go", label, () => Go((PauseAction)Enum.Parse(typeof(PauseAction), action)));
            b.name = action;
            b.AddToClassList("nav");
            if (primary) b.AddToClassList("primary");
            FocusRing.Add(b, primary ? FocusLook.Gap : FocusLook.Bar);
            return b;
        }

        VisualElement QRow(VisualElement parent, string id, string label)
        {
            var q = SettingsScreen.Add(parent, "qrow");
            q.name = "q-" + id;
            q.AddToClassList("nav");
            q.userData = id;
            var lb = SettingsScreen.Add(q, "lblbox");
            SettingsScreen.Text(lb, "lbl", label);
            var ctl = SettingsScreen.Add(q, "ctl");
            SettingsScreen.Btn(ctl, "arr", "‹", () => { Focused(q); Cycle(q, -1, false); });
            SettingsScreen.Text(ctl, "pv", "");
            SettingsScreen.Btn(ctl, "arr", "›", () => { Focused(q); Cycle(q, 1, false); });
            q.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is Button) return;
                Focused(q);
                if (q == qhead) SetWeather(!weatherOpen, false); else Cycle(q, 1, true);
            });
            return q;
        }

        bool InWeatherGroup(VisualElement f) => f != null && (f == qhead || qsub.Contains(f));

        void Focused(VisualElement q) => (modeEl.Contains(q) ? modeScreen : screen).Focus(q, false);

        bool RowIntent(NavScreen s, Intent i)
        {
            var f = s.focused;
            if (f == null || !f.ClassListContains("qrow")) return false;
            if (i == Intent.left || i == Intent.right)
            {
                int d = i == Intent.left ? -1 : 1;
                if (Cycle(f, d, false)) return true;
                // past the end of the row: right on Weather opens its rows, left on a nested one closes them
                if (d > 0 && f == qhead && !weatherOpen) SetWeather(true, false);
                else if (d < 0 && qsub.Contains(f)) SetWeather(false, true);
                return true;
            }
            if (i == Intent.select) { if (f == qhead) SetWeather(!weatherOpen, false); else Cycle(f, 1, true); return true; }
            return false;
        }

        // ---------------------------------------------------------------- the menu

        void Press(string a)
        {
            if (a == "settings") { openSettings?.Invoke(); return; }
            if (a == "gear") { openGear?.Invoke(); return; }
            if (a == "fun") { openFun?.Invoke(); return; }
            if (a == "mode") { OpenMode(); return; }
            if (a == "replay" && info?.replayBlocked != null) return;
            // pressed twice, so a quit isn't hit by accident
            if (QUITS.Any(q => q.id == a) && armed != a) { Arm(a); return; }
            Go((PauseAction)Enum.Parse(typeof(PauseAction), a));
        }

        void Arm(string quit)
        {
            bool polling = armed != null; // the other quit was armed: its timer serves this one
            armed = quit;
            armedAt = clock();
            foreach (var (id, label) in QUITS)
            {
                var b = el.Q<Button>(id);
                b.EnableInClassList("armed", id == armed);
                b.text = id == armed ? "Press again to quit" : label;
            }
            if (armed != null && !polling)
                el.schedule.Execute(() => { if (armed != null && clock() - armedAt >= ArmedSeconds) Arm(null); }).Every(100).Until(() => armed == null);
        }

        void Go(PauseAction a, string arg = null)
        {
            Hide();
            onAction?.Invoke(a, arg);
        }

        /// <summary>a quick toggle or Outrun option one step (A / click wraps); false when it was already at the end</summary>
        bool Cycle(VisualElement q, int d, bool wrap)
        {
            var r = SettingsRows.ById((string)q.userData);
            if (r == null || !RowStep.TryStep(r, settings, d, wrap ? StepRule.Cycle : StepRule.Nudge, out var next)) return false;
            r.set(settings, next);
            onChange("save");
            onChange(r.What);
            FillRows();
            if (info != null && dayHour != null) { info.hour = dayHour(); resortEl.text = PauseText.Eyebrow(info); }
            return true;
        }

        void FillRows()
        {
            el.Query(className: "qrow").ForEach(q =>
            {
                var t = PauseText.Shown(settings, (string)q.userData);
                if (t != "") q.Q<Label>(className: "pv").text = t;
            });
            qhead.Q<Label>("sum").text = weatherOpen ? "" : PauseText.WeatherSummary(settings);
        }

        // ---------------------------------------------------------------- the Weather group (FEAT-169)

        void SetWeather(bool on, bool focusHead)
        {
            weatherOpen = on;
            qhead.parent.EnableInClassList("open", on);
            qsub.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (focusHead) screen.Focus(qhead);
            FillRows();
            if (open) Hints();
        }


        // ---------------------------------------------------------------- Mode

        void OpenMode()
        {
            body.scrollOffset = Vector2.zero;
            mainEl.style.display = DisplayStyle.None;
            modeEl.style.display = DisplayStyle.Flex;
            ShowMode(info?.mode ?? Mode.free, false);
            MenuNav.Push(modeScreen);
            Hints();
        }

        void CloseMode()
        {
            if (modeEl.style.display == DisplayStyle.None) return;
            modeEl.style.display = DisplayStyle.None;
            mainEl.style.display = DisplayStyle.Flex;
            MenuNav.Pop(modeScreen);
            body.scrollOffset = Vector2.zero;
            screen.Focus(el.Q("mode"));
            Hints();
        }

        void ShowMode(Mode m, bool focus)
        {
            modeTab = m;
            modeEl.Query(className: "tab").ForEach(b => b.EnableInClassList("on", (Mode)b.userData == m));
            modeEl.Query(className: "mbody").ForEach(b => b.style.display = b.name == "body-" + m ? DisplayStyle.Flex : DisplayStyle.None);
            bool outrun = info?.mode == Mode.outrun;
            modeEl.Q("outrunStart").style.display = outrun ? DisplayStyle.None : DisplayStyle.Flex;
            modeEl.Q("outrunStop").style.display = outrun ? DisplayStyle.Flex : DisplayStyle.None;
            if (focus) modeScreen.FocusPrimary();
            Hints();
        }

        void DrawCourses()
        {
            coursesEl.Clear();
            if (info.courses.Count == 0) { SettingsScreen.Text(coursesEl, "dim", "No courses on this resort."); return; }
            // nearest start first, so the courses you can reach without a long hike lead the list (TS lists them by drop)
            foreach (var c in info.courses.OrderBy(c => c.away ?? double.PositiveInfinity))
            {
                var id = c.id;
                var b = SettingsScreen.Btn(coursesEl, "course", "", () => Go(PauseAction.trial, id));
                b.name = "course-" + id;
                b.AddToClassList("nav");
                FocusRing.Add(b, FocusLook.Bar);
                b.EnableInClassList("on", info.mode == Mode.trial && info.course == c.id);
                SettingsScreen.Text(b, "cn", c.name);
                string away = c.away is double a ? $" · {Units.Distance(a, info.metric)} away" : "";
                SettingsScreen.Text(b, "cl", Units.Distance(c.length, info.metric) + away);
                SettingsScreen.Text(b, "cb", PauseText.Best(c));
            }
        }

        // ---------------------------------------------------------------- show and hide

        void Fill(PauseInfo i)
        {
            info = i;
            if (dayHour != null) i.hour = dayHour();
            resortEl.text = PauseText.Eyebrow(i);
            placeEl.text = PauseText.Place(i);
            statsEl.text = PauseText.Stats(i);
            el.Q<Label>("v-mode").text = PauseText.ModeLabel(i);
            var replay = el.Q("replay");
            replay.EnableInClassList("blocked", i.replayBlocked != null);
            replay.tooltip = i.replayBlocked ?? "";
            el.Q<Label>("v-replay").text = i.replayBlocked ?? "";
            el.Q<Label>("v-fun").text = FunState.CountText(funCount?.Invoke() ?? 0);
            DrawCourses();
            FillRows();
        }

        /// <summary>after Settings closes: the quick toggles and the units can have changed there</summary>
        public void Refresh() { if (info != null) { info.metric = settings.metric; Fill(info); } }

        void Hints()
        {
            var h = new List<(string, string)> { ("select", "Select"), ("move", "Move"), ("adjust", "Change") };
            if (modeEl.style.display != DisplayStyle.None) { h.Add(("cat", "Mode")); h.Add(("back", "Back")); }
            else h.Add(("back", "Resume"));
            MenuNav.Hints(hintBar, h.ToArray());
        }

        public void Show(PauseInfo i)
        {
            Fill(i);
            open = true;
            Arm(null);
            el.style.display = DisplayStyle.Flex;
            MenuNav.Push(screen);
            Hints();
        }

        public void Hide()
        {
            if (!open) return;
            open = false;
            closeSettings?.Invoke(); // TS PauseMenu.hide: Options or Start over Settings closes both
            closeFun?.Invoke();
            if (modeEl.style.display != DisplayStyle.None) { modeEl.style.display = DisplayStyle.None; mainEl.style.display = DisplayStyle.Flex; MenuNav.Pop(modeScreen); }
            el.style.display = DisplayStyle.None;
            MenuNav.Pop(screen);
        }

        /// <summary>the Settings screen over the pause menu hides its column (TS body.settings-open)</summary>
        public void Behind(bool on) => col.style.visibility = on ? Visibility.Hidden : Visibility.Visible;

        /// <summary>frees the backdrop's textures (the app calls it when its screens go)</summary>
        public void Dispose()
        {
            foreach (var tex in textures) UnityEngine.Object.Destroy(tex);
            textures.Clear();
        }
    }
}
