using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    public enum PauseAction { resume, restart, map, quit, replay, freeride, trial, outrunStart, outrunStop }

    /// <summary>a time trial course in the Mode screen</summary>
    public struct PauseCourse
    {
        public string id, name;
        public double length;
        public double? best;
        /// <summary>how far the rider is from its start (m), or null if not known</summary>
        public double? away;
    }

    /// <summary>what the pause menu shows, read from the ride each time it opens (TS PauseInfo)</summary>
    public sealed class PauseInfo
    {
        public string resort, place;
        /// <summary>this run so far (null: no run going)</summary>
        public (double time, double distance, double vertical, double topSpeed)? run;
        public int dayRuns;
        public double dayVertical;
        public bool metric;
        /// <summary>free, trial or outrun; for a trial, the course id</summary>
        public Mode mode;
        public string course;
        /// <summary>null when the replay viewer can open, else why not</summary>
        public string replayBlocked;
        public List<PauseCourse> courses = new List<PauseCourse>();
    }

    /// <summary>
    /// FEAT-455 (U-72): the TS FEAT-128 pause menu (ui/PauseMenu.ts, layout B): one column on the left over the live
    /// game. Where you are and this run's stats on top; Resume, Restart, Map, Mode, Replay, Settings; the quick toggles
    /// (camera, weather, time of day, music; left / right change them at once) with Weather opening to Snow, New snow and
    /// Valley fog under it (FEAT-169); Quit to main menu in the hint bar, pressed twice. Mode opens its own screen: Free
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
        public readonly NavScreen screen, modeScreen;

        static readonly string[] QUICK = { "camera", "clouds", "timeOfDay", "playlist" };
        static readonly string[] WEATHER_SUB = { "snowDay", "newSnow", "valleyFog" };
        static readonly Dictionary<string, string> QUICK_LABEL = new Dictionary<string, string>
        {
            ["camera"] = "Camera", ["clouds"] = "Weather", ["timeOfDay"] = "Time of day", ["playlist"] = "Music", ["snowDay"] = "Snow", ["newSnow"] = "New snow", ["valleyFog"] = "Valley fog",
        };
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
        PauseInfo info;
        Mode modeTab;
        float quitArmed = -1e9f;
        readonly Func<float> clock;

        public PauseMenu(Settings settings, Action<string> onChange, Func<float> clock)
        {
            this.settings = settings;
            this.onChange = onChange;
            this.clock = clock;
            el.styleSheets.Add(UnityEngine.Resources.Load<StyleSheet>("SnowboardAnywhere/Settings"));
            el.pickingMode = PickingMode.Position;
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
            foreach (var (a, label) in new[] { ("resume", "RESUME"), ("restart", "RESTART"), ("map", "MAP"), ("mode", "MODE"), ("replay", "REPLAY"), ("settings", "SETTINGS") })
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
                if (q != "clouds") { QRow(quick, q, QUICK_LABEL[q]); continue; }
                var group = SettingsScreen.Add(quick, "qgroup");
                qhead = QRow(group, q, QUICK_LABEL[q]);
                qhead.AddToClassList("qhead");
                SettingsScreen.Text(qhead.Q(className: "lblbox"), "sum", "").name = "sum";
                qsub = SettingsScreen.Add(group, "qsub");
                foreach (var r in WEATHER_SUB) QRow(qsub, r, QUICK_LABEL[r]);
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
            var qb = SettingsScreen.Btn(foot, "quit", "Quit to main menu", () => Press("quit"));
            FocusRing.Add(qb, FocusLook.Bar);
            qb.name = "quit";
            qb.AddToClassList("nav");

            screen = new NavScreen(col)
            {
                primary = () => el.Q("resume"),
                // B / Esc inside the open Weather group closes it onto Weather; anywhere else it resumes
                onBack = () => { if (InWeather()) SetWeather(false, true); else Go(PauseAction.resume); },
                onIntent = (i, down) => down && RowIntent(screen, i),
                onInputKind = Hints,
                onFocus = _ => Hints(),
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
            if (a == "mode") { OpenMode(); return; }
            if (a == "replay" && info?.replayBlocked != null) return;
            if (a == "quit" && clock() - quitArmed > 3)
            {
                // pressed twice: Quit sits in the hint bar so it isn't hit by accident
                quitArmed = clock(); QuitLabel();
                return;
            }
            Go((PauseAction)Enum.Parse(typeof(PauseAction), a));
        }

        void QuitLabel()
        {
            bool on = clock() - quitArmed < 3;
            var b = el.Q<Button>("quit");
            b.EnableInClassList("armed", on);
            b.text = on ? "Press again to quit" : "Quit to main menu";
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
            if (r == null || !r.valued) return false;
            if (r.kind == RowKind.toggle) r.set(settings, !(r.get(settings) is bool b && b));
            else if (r.opts != null)
            {
                var opts = r.opts(settings);
                int i = SettingsRows.IndexOf(opts, r.get(settings));
                int j = wrap ? ((i + d) % opts.Length + opts.Length) % opts.Length : Math.Max(0, Math.Min(opts.Length - 1, i + d));
                if (j == i) return false;
                r.set(settings, opts[j].v);
            }
            else return false;
            onChange("save");
            onChange(r.What);
            FillRows();
            return true;
        }

        /// <summary>a row's value as Settings shows it</summary>
        string Shown(string id)
        {
            var r = SettingsRows.ById(id);
            var v = r.get(settings);
            if (r.kind == RowKind.toggle) return v is bool b && b ? "On" : "Off";
            if (r.opts == null) return "";
            var opts = r.opts(settings);
            int i = SettingsRows.IndexOf(opts, v);
            return i >= 0 ? opts[i].label : SettingsRows.Str(v);
        }

        void FillRows()
        {
            el.Query(className: "qrow").ForEach(q => { var t = Shown((string)q.userData); if (t != "") q.Q<Label>(className: "pv").text = t; });
            // closed, Weather names the snow under it: "Fresh · 6 in · Valley fog"
            var parts = new[] { Shown("snowDay"), settings.str("newSnow") != null && settings.str("newSnow") != "none" ? Shown("newSnow") : "", settings.on("valleyFog") ? QUICK_LABEL["valleyFog"] : "" };
            qhead.Q<Label>("sum").text = weatherOpen ? "" : string.Join(" · ", parts.Where(p => p != ""));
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

        bool InWeather() => weatherOpen && screen.focused != null && qhead.parent.Contains(screen.focused);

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

        static string Clock(double t)
        {
            int m = (int)Math.Floor(t / 60);
            double s = t - m * 60;
            return m > 0 ? $"{m}:{Units.F(s, 1).PadLeft(4, '0')}" : $"{Units.F(s, 1)} s";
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
                SettingsScreen.Text(b, "cb", c.best != null ? Clock(c.best.Value) : "no time yet");
            }
        }

        // ---------------------------------------------------------------- show and hide

        void Fill(PauseInfo i)
        {
            info = i;
            resortEl.text = $"PAUSED · {i.resort.ToUpperInvariant()}";
            placeEl.text = (string.IsNullOrEmpty(i.place) ? i.resort : i.place).ToUpperInvariant();
            bool m = i.metric;
            string st(string v, string l) => $"<b>{v}</b> {l.ToUpperInvariant()}    ";
            statsEl.text = i.run != null
                ? st(Clock(i.run.Value.time), "time") + st(Units.Distance(i.run.Value.distance, m), "distance") + st(Units.Height(i.run.Value.vertical, m), "vertical") + st(Units.Speed(i.run.Value.topSpeed, m), "top speed")
                : "No run going.    " + (i.dayRuns > 0 ? st(i.dayRuns.ToString(), i.dayRuns == 1 ? "run today" : "runs today") + st(Units.Height(i.dayVertical, m), "vertical today") : "");
            string course = i.mode == Mode.trial ? i.courses.FirstOrDefault(c => c.id == i.course).name ?? "Time trial" : "";
            el.Q<Label>("v-mode").text = i.mode == Mode.free ? "Free ride" : i.mode == Mode.outrun ? "Outrun" : course;
            var replay = el.Q("replay");
            replay.EnableInClassList("blocked", i.replayBlocked != null);
            replay.tooltip = i.replayBlocked ?? "";
            el.Q<Label>("v-replay").text = i.replayBlocked ?? "";
            DrawCourses();
            FillRows();
        }

        /// <summary>after Settings closes: the quick toggles and the units can have changed there</summary>
        public void Refresh() { if (info != null) { info.metric = settings.metric; Fill(info); } }

        void Hints()
        {
            var h = new List<(string, string)> { ("select", "Select"), ("move", "Move"), ("adjust", "Change") };
            if (modeEl.style.display != DisplayStyle.None) { h.Add(("cat", "Mode")); h.Add(("back", "Back")); }
            else h.Add(("back", InWeather() ? "Close" : "Resume"));
            MenuNav.Hints(hintBar, h.ToArray());
        }

        public void Show(PauseInfo i)
        {
            Fill(i);
            open = true;
            quitArmed = -1e9f; QuitLabel();
            el.style.display = DisplayStyle.Flex;
            MenuNav.Push(screen);
            Hints();
        }

        public void Hide()
        {
            if (!open) return;
            open = false;
            if (modeEl.style.display != DisplayStyle.None) { modeEl.style.display = DisplayStyle.None; mainEl.style.display = DisplayStyle.Flex; MenuNav.Pop(modeScreen); }
            el.style.display = DisplayStyle.None;
            MenuNav.Pop(screen);
        }

        /// <summary>the Settings screen over the pause menu hides its column (TS body.settings-open)</summary>
        public void Behind(bool on) => col.style.visibility = on ? Visibility.Hidden : Visibility.Visible;
    }
}
