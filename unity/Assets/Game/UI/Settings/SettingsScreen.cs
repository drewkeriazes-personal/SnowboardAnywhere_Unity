using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>how the settings screen opens (TS SettingsOpen)</summary>
    public sealed class SettingsOpen
    {
        public bool overGame;
        /// <summary>a setting changed (already saved): `what` names it as TS onChange</summary>
        public Action<string> onChange;
        /// <summary>FEAT-285: the held graphics options are in the settings and saved; apply them</summary>
        public Action onApply;
        public string cat;
        /// <summary>the live frame rate, over the game</summary>
        public Func<double> fps;
        public Action onClose;
    }

    /// <summary>
    /// FEAT-455 (U-72): the TS FEAT-128 settings screen (ui/SettingsOverlay.ts, layout B) in UI Toolkit: categories on
    /// the left, rows of label and control in the middle, the focused row's detail on the right, the search box, Peek over
    /// the game, the per-category and Reset all double press, the key and controller slots (SettingsSlots.cs), and the
    /// FEAT-285 draft: the held graphics rows edit a copy until Apply, and leaving with changes waiting asks Apply, Discard
    /// or Keep editing. Every row comes from SettingsRows; rows whose system the Unity version does not have yet say so in
    /// the detail panel (`Waiting`). One instance, reused; `Tick` runs it each frame while open.
    /// </summary>
    public sealed partial class SettingsScreen
    {
        public readonly VisualElement el = new VisualElement { name = "settings-screen" };
        public readonly Settings s;
        public readonly NavScreen screen;
        /// <summary>Gameplay > Saves: Export (returns the status line) and Import of a path (null: ask for one)</summary>
        public Func<string> exportSaves;
        public Func<string, string> importSaves;
        /// <summary>a file picker for Import where the platform has one (null result: none, or cancelled)</summary>
        public Func<string> pickFile;
        /// <summary>Peek: the screens step out of the way while it is held</summary>
        public event Action<bool> peeked;

        /// <summary>the rows the Unity version keeps but has no system for yet, with the card that brings it</summary>
        public static readonly Dictionary<string, string> Waiting = new Dictionary<string, string>
        {
            ["camera"] = "U-59", ["speedFov"] = "U-59", ["camShake"] = "U-59", ["speedLines"] = "U-59", ["fpShake"] = "U-59", ["seeThroughTrees"] = "U-60",
            ["fpVignette"] = "U-58", ["goggleStrength"] = "U-58", ["goggleLens"] = "U-58", ["lensStrength"] = "U-58", ["lookSens"] = "U-59", ["invertLookY"] = "U-59",
            ["rumble"] = "U-79", ["vibration"] = "U-79", ["padTriggers"] = "U-79", ["padLightbar"] = "U-79", ["padGyro"] = "U-79", ["gyroSens"] = "U-79",
            ["treeDensity"] = "U-45", ["forestDensity"] = "U-45", ["snowDeform"] = "U-49", ["cachePacks"] = "U-74", ["keepBuiltData"] = "U-41", ["built-clear"] = "U-41",
            ["clouds"] = "U-57", ["valleyFog"] = "U-57", ["snowDay"] = "U-42", ["newSnow"] = "U-42", ["timeOfDay"] = "U-56", ["month"] = "U-56",
            ["showMarkers"] = "U-52", ["showLabels"] = "U-55", ["roadsOnSnow"] = "U-54", ["liftLines"] = "U-52",
            ["sfx"] = "U-76", ["music"] = "U-76", ["mute"] = "U-76", ["musicSource"] = "U-77", ["playlist"] = "U-77",
            ["outfit.preset"] = "U-61", ["outfit.jacket"] = "U-61", ["outfit.pants"] = "U-61", ["outfit.helmet"] = "U-61", ["outfit.gloves"] = "U-61", ["outfit.board"] = "U-61", ["reduceMotion"] = "U-59",
        };

        static readonly HashSet<string> NO_RESET = new HashSet<string> { "credits", "launcher" };
        SettingsOpen o;
        string cat = "gameplay";
        Settings draft;
        readonly TextField search;
        readonly VisualElement detail, hintBar, leave, cathint, peekB, nomatch;
        readonly ScrollView rowsEl, catsEl;
        readonly Label fpsEl;
        readonly NavScreen leaveScreen;
        readonly Dictionary<string, VisualElement> pages = new Dictionary<string, VisualElement>();
        readonly List<(Row r, VisualElement e)> rowEls = new List<(Row, VisualElement)>();
        readonly Dictionary<string, string> status = new Dictionary<string, string>();
        (string what, float t)? armed;
        float fpsTimer, rumbleLeft;
        Gamepad rumbling;
        bool peeking;

        public bool isOpen => o != null;
        public string category => cat;

        public SettingsScreen(Settings s)
        {
            this.s = s;
            draft = s.Copy();
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Settings"));
            el.pickingMode = PickingMode.Position;

            var top = Add(el, "top");
            Text(top, "title", "SETTINGS");
            cathint = Add(top, "cathint");
            search = new TextField { name = "search" };
            search.AddToClassList("search");
            search.AddToClassList("nav");
            search.textEdition.placeholder = "Search settings";
            search.RegisterValueChangedCallback(_ => ApplySearch());
            top.Add(search);
            peekB = Btn(top, "peek", "Hold to peek", null);
            peekB.RegisterCallback<PointerDownEvent>(_ => Peek(true), TrickleDown.TrickleDown);
            peekB.RegisterCallback<PointerUpEvent>(_ => Peek(false));
            peekB.RegisterCallback<PointerLeaveEvent>(_ => Peek(false));
            fpsEl = Text(top, "fps", "");
            Btn(top, "close", "×", Back).name = "close";

            var body = Add(el, "body");
            // the categories scroll when the window is too short for them (TS #settings .cats overflow: auto)
            catsEl = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden };
            catsEl.AddToClassList("cats");
            body.Add(catsEl);
            foreach (var (id, label) in SettingsRows.CATEGORIES)
            {
                var b = Btn(catsEl, "cat", label.ToUpperInvariant(), () => OpenCat(id, false));
                b.name = "cat-" + id;
                b.AddToClassList("nav");
                b.userData = id;
                if (SettingsRows.CatHidden(id)) b.style.display = DisplayStyle.None;
            }
            Add(catsEl, "grow");
            var all = Btn(catsEl, "reset-all", "Reset all", () => AskReset("all"));
            all.AddToClassList("nav");
            all.name = "reset-all";

            rowsEl = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden };
            rowsEl.AddToClassList("rows");
            body.Add(rowsEl);
            foreach (var (id, label) in SettingsRows.CATEGORIES) rowsEl.Add(pages[id] = Page(id, label));
            nomatch = Text(rowsEl, "nomatch", "No settings match.");
            detail = Add(body, "detail");

            hintBar = Add(el, "hintbar");

            leave = Add(el, "leave");
            var box = Add(leave, "box");
            Text(box, "h3", "GRAPHICS CHANGES WAITING");
            Text(box, "p", "Apply them now (a short loading screen while the renderer rebuilds), or discard them and keep the graphics as they are?");
            var btns = Add(box, "btns");
            foreach (var (k, label) in new[] { ("apply", "Apply"), ("discard", "Discard"), ("stay", "Keep editing") })
            {
                var b = Btn(btns, "act", label, () => Leave(k));
                b.name = "leave-" + k;
                b.AddToClassList("nav");
                if (k == "apply") b.AddToClassList("primary");
            }
            leave.style.display = DisplayStyle.None;
            leaveScreen = new NavScreen(leave) { primary = () => leave.Q("leave-apply"), onBack = CloseLeave };

            screen = new NavScreen(el)
            {
                primary = FirstRow,
                onBack = Back,
                onIntent = Intent_,
                onInputKind = Hints,
                onFocus = ShowDetail,
            };
            el.style.display = DisplayStyle.None;
        }

        // ---------------------------------------------------------------- open and close

        public void Open(SettingsOpen open)
        {
            o = open;
            el.EnableInClassList("over-game", o.overGame);
            el.EnableInClassList("over-menu", !o.overGame);
            peekB.style.display = o.overGame ? DisplayStyle.Flex : DisplayStyle.None;
            search.SetValueWithoutNotify("");
            draft = s.Copy();
            leave.style.display = DisplayStyle.None;
            el.style.display = DisplayStyle.Flex;
            DrawSlots();
            FillAll();
            ApplySearch();
            OpenCat(o.cat ?? cat, false);
            MenuNav.typing = search;
            MenuNav.Push(screen);
            Hints();
            fpsEl.text = "";
        }

        /// <summary>Esc / B and the close button alike: a search typed clears first, then the screen closes</summary>
        public void Back()
        {
            if (search.value == "") { RequestClose(); return; }
            search.value = ""; // its change callback runs the search
            screen.Focus(search);
        }

        /// <summary>close, but with graphics changes waiting ask Apply or Discard first</summary>
        public void RequestClose()
        {
            if (Pending().Count == 0) { Close(); return; }
            CancelListen();
            leave.style.display = DisplayStyle.Flex;
            MenuNav.Push(leaveScreen);
        }

        void CloseLeave()
        {
            leave.style.display = DisplayStyle.None;
            MenuNav.Pop(leaveScreen);
        }

        void Leave(string how)
        {
            if (how == "stay") { CloseLeave(); return; }
            if (how == "apply") Apply(); else Discard();
            CloseLeave();
            Close();
        }

        /// <summary>close now; graphics changes still waiting are dropped</summary>
        public void Close()
        {
            if (o == null) return;
            var was = o;
            if (MenuNav.Open(leaveScreen)) CloseLeave();
            draft = s.Copy();
            CancelListen();
            Peek(false);
            armed = null;
            o = null;
            el.style.display = DisplayStyle.None;
            MenuNav.Pop(screen);
            if (MenuNav.typing == search) MenuNav.typing = null;
            search.Blur();
            was.onClose?.Invoke();
        }

        /// <summary>once a frame while open: the fps readout, the reset arming running out, the slot listening</summary>
        public void Tick(float dt)
        {
            if (o == null) return;
            if (o.fps != null && (fpsTimer += dt) >= 0.5f) { fpsTimer = 0; fpsEl.text = $"{Math.Round(o.fps())} fps"; }
            if (armed != null && Time.realtimeSinceStartup - armed.Value.t >= 3) { armed = null; ArmLabels(); Hints(); }
            TickListen();
            if (rumbling != null && (rumbleLeft -= dt) <= 0) { rumbling.SetMotorSpeeds(0, 0); rumbling = null; }
        }

        // ---------------------------------------------------------------- building

        VisualElement Page(string c, string label)
        {
            var page = Add(null, "page");
            page.name = "page-" + c;
            Text(page, "pagetitle", label.ToUpperInvariant());
            bool first = true;
            foreach (var sec in SettingsRows.SECTIONS.Where(x => x.cat == c))
            {
                var sect = Add(page, "sect");
                var sh = Add(sect, "sh");
                Text(sh, "sh-title", sec.title.ToUpperInvariant());
                if (first && !NO_RESET.Contains(c))
                {
                    var b = Btn(sh, "reset-cat", $"Reset {label.ToLowerInvariant()}", () => AskReset(c));
                    b.AddToClassList("nav");
                    b.userData = "reset:" + c;
                }
                first = false;
                foreach (var r in sec.rows) sect.Add(RowEl(r));
            }
            return page;
        }

        VisualElement RowEl(Row r)
        {
            var e = new VisualElement { name = "row-" + r.id, userData = r };
            e.AddToClassList("srow");
            rowEls.Add((r, e));
            if (r.kind == RowKind.info) { e.AddToClassList("info"); Text(e, "txt", r.desc(s)); return e; }
            if (r.kind == RowKind.custom) { e.AddToClassList("block"); Add(e, "mount").name = "mount-" + r.mount; return e; }
            e.AddToClassList("nav");
            e.RegisterCallback<ClickEvent>(ev => { screen.Focus(e, false); if (ev.target == e || ev.target is Label) Activate(r, e); });
            Text(e, "lbl", r.label);
            Text(e, "pend", "PENDING");
            var ctl = Add(e, "ctl");
            Text(e, "sdesc", ""); // the description under the focused row where the detail panel has no room
            switch (r.kind)
            {
                case RowKind.action:
                    if (r.id == "saves-import")
                    {
                        var path = new TextField { name = "import-path" };
                        path.AddToClassList("path");
                        path.textEdition.placeholder = "Path to the export .json";
                        ctl.Add(path);
                    }
                    var act = Btn(ctl, "act", r.button, () => { screen.Focus(e, false); RunAction(r.action); });
                    act.name = "act";
                    Text(ctl, "status", "");
                    break;
                case RowKind.toggle:
                    Text(ctl, "tv", "");
                    Add(Add(ctl, "tgl"), "knob");
                    break;
                case RowKind.seg:
                    var seg = Add(ctl, "seg");
                    foreach (var op in r.opts(s)) { var v = op.v; Btn(seg, "segb", op.label, () => { screen.Focus(e, false); Change(r, v); }).userData = SettingsRows.Str(v); }
                    seg[0].AddToClassList("first");
                    break;
                case RowKind.pick:
                    Btn(ctl, "arr", "‹", () => { screen.Focus(e, false); Adjust(r, -1); }).name = "prev";
                    Text(ctl, "pv", "");
                    Btn(ctl, "arr", "›", () => { screen.Focus(e, false); Adjust(r, 1); }).name = "next";
                    break;
                case RowKind.slider:
                    var sl = new Slider((float)r.min, (float)r.max) { focusable = false };
                    sl.AddToClassList("range");
                    sl.RegisterValueChangedCallback(ev =>
                    {
                        double q = Math.Round(Math.Round(ev.newValue / r.step) * r.step, 4);
                        if (SettingsRows.Str(q) != SettingsRows.Str(r.get(Src(r)))) Change(r, q);
                    });
                    ctl.Add(sl);
                    Text(ctl, "val", "");
                    break;
                case RowKind.color:
                    var sw = Add(ctl, "swatch");
                    sw.name = "swatch";
                    var hex = new TextField { name = "hex", maxLength = 7 };
                    hex.AddToClassList("hex");
                    hex.RegisterCallback<FocusOutEvent>(_ => { var t = hex.value.Trim(); if (System.Text.RegularExpressions.Regex.IsMatch(t, "^#[0-9a-fA-F]{6}$")) Change(r, t.ToLowerInvariant()); else FillAll(); });
                    ctl.Add(hex);
                    break;
            }
            return e;
        }

        // ---------------------------------------------------------------- values

        /// <summary>the settings a row reads and writes: the draft for a held graphics row, else the live settings</summary>
        Settings Src(Row r) => r.held ? draft : s;
        /// <summary>the held fields changed in the draft and not applied yet</summary>
        public List<string> Pending() => SettingsRows.HELD_FIELDS.Where(f => !Equals(draft[f], s[f])).ToList();

        void FillAll()
        {
            int pending = Pending().Count;
            foreach (var (r, e) in rowEls)
            {
                var src = Src(r);
                e.EnableInClassList("gone", r.hidden?.Invoke() == true);
                e.EnableInClassList("overridden", r.note?.Invoke(src) != null);
                e.EnableInClassList("waiting", Waiting.ContainsKey(r.id));
                if (r.kind == RowKind.action)
                {
                    var b = e.Q<Button>("act");
                    string st = status.TryGetValue(r.id, out var m) ? m : "";
                    if (r.id == "gfx-apply")
                    {
                        st = pending > 0 ? $"{pending} {(pending == 1 ? "change" : "changes")} waiting" : "Nothing to apply";
                        b.SetEnabled(pending > 0);
                        b.EnableInClassList("primary", pending > 0);
                    }
                    e.Q<Label>(className: "status").text = st;
                    continue;
                }
                if (!r.valued) continue;
                object v = r.get(src);
                e.EnableInClassList("pending", r.held && SettingsRows.Str(v) != SettingsRows.Str(r.get(s)));
                switch (r.kind)
                {
                    case RowKind.toggle:
                        e.EnableInClassList("on", v is bool on && on);
                        e.Q<Label>(className: "tv").text = v is bool on2 && on2 ? "On" : "Off";
                        break;
                    case RowKind.seg:
                        var opts = r.opts(src);
                        e.Query<Button>(className: "segb").ForEach(b => b.EnableInClassList("on", (string)b.userData == SettingsRows.Str(v)));
                        e.EnableInClassList("custom", SettingsRows.IndexOf(opts, v) < 0);
                        break;
                    case RowKind.pick:
                        var po = r.opts(src);
                        int i = SettingsRows.IndexOf(po, v);
                        e.Q<Label>(className: "pv").text = i >= 0 ? po[i].label : "Custom";
                        e.Q<Button>("prev").SetEnabled(i > 0);
                        e.Q<Button>("next").SetEnabled(i < po.Length - 1);
                        if (r.id == "goggleLens")
                        {
                            var sw = SettingsRows.LENSES.FirstOrDefault(l => l.id == (string)v).swatch;
                            e.Q<Label>(className: "pv").style.color = !string.IsNullOrEmpty(sw) && ColorUtility.TryParseHtmlString(sw, out var c) ? c : (StyleColor)StyleKeyword.Null;
                        }
                        break;
                    case RowKind.slider:
                        double d = v is double dv ? dv : 0;
                        e.Q<Slider>().SetValueWithoutNotify((float)d);
                        e.Q<Label>(className: "val").text = r.fmt(d);
                        break;
                    case RowKind.color:
                        string hex = v as string ?? "";
                        e.Q<TextField>("hex").SetValueWithoutNotify(hex);
                        if (ColorUtility.TryParseHtmlString(hex, out var col)) e.Q("swatch").style.backgroundColor = col;
                        break;
                }
            }
            // a section whose rows are all gone hides
            el.Query(className: "sect").ForEach(sec => sec.EnableInClassList("gone", sec.Query(className: "srow").Where(x => !x.ClassListContains("gone")).ToList().Count == 0));
            ShowDetail(screen?.focused);
        }

        void Change(Row r, object v)
        {
            if (r.set == null) return;
            if (r.external) { r.set(s, v); FillAll(); return; }
            if (r.held) { r.set(draft, v); FillAll(); Hints(); return; } // FEAT-285: waits for Apply
            r.set(s, v);
            Commit(r.What);
        }

        /// <summary>FEAT-285: the held graphics options go live; the settings screen stays open</summary>
        void Apply()
        {
            if (Pending().Count == 0) return;
            foreach (var f in SettingsRows.HELD_FIELDS) s[f] = draft[f];
            o?.onChange?.Invoke("save");
            if (o?.onApply != null) o.onApply(); else o?.onChange?.Invoke("quality");
            draft = s.Copy();
            FillAll(); Hints();
        }

        void Discard() { draft = s.Copy(); FillAll(); Hints(); }

        void Commit(params string[] whats)
        {
            o?.onChange?.Invoke("save");
            foreach (var w in whats.Distinct()) o?.onChange?.Invoke(w);
            FillAll();
        }

        /// <summary>left / right on a row; true when the row took it</summary>
        bool Adjust(Row r, int d)
        {
            if (!r.valued) return false;
            var src = Src(r);
            object v = r.get(src);
            if (r.kind == RowKind.toggle) { Change(r, d > 0); return true; }
            if (r.kind == RowKind.seg || r.kind == RowKind.pick)
            {
                var opts = r.opts(src);
                int i = SettingsRows.IndexOf(opts, v);
                int j = i < 0 ? (d > 0 ? 0 : opts.Length - 1) : Math.Max(0, Math.Min(opts.Length - 1, i + d));
                if (j != i) Change(r, opts[j].v);
                return true;
            }
            if (r.kind == RowKind.slider)
            {
                double n = Math.Round(Math.Max(r.min, Math.Min(r.max, (v is double x ? x : 0) + d * r.step)) / r.step, MidpointRounding.AwayFromZero) * r.step;
                double f = double.Parse(Units.F(n, 4), System.Globalization.CultureInfo.InvariantCulture);
                if (SettingsRows.Str(f) != SettingsRows.Str(v)) Change(r, f);
                return true;
            }
            return false;
        }

        /// <summary>A / Enter / click on a row</summary>
        void Activate(Row r, VisualElement e)
        {
            var src = Src(r);
            if (r.kind == RowKind.toggle) Change(r, !(r.get(src) is bool b && b));
            else if (r.kind == RowKind.seg || r.kind == RowKind.pick)
            {
                var opts = r.opts(src);
                int i = SettingsRows.IndexOf(opts, r.get(src));
                Change(r, opts[(i + 1) % opts.Length].v);
            }
            else if (r.kind == RowKind.color) e.Q<TextField>("hex").Focus();
            else if (r.kind == RowKind.action) RunAction(r.action);
        }

        void RunAction(string a)
        {
            if (a == "keys-reset") { s["keys"] = Settings.MigrateKeys(null).keys; s["keysNote"] = false; Commit("keys"); DrawSlots(); }
            else if (a == "pad-reset") { s["padKeys"] = Settings.MigratePadKeys(null); Commit("padKeys"); DrawSlots(); }
            else if (a == "gfx-apply") Apply();
            else if (a == "rumble-test") status["rumble-test"] = TestRumble();
            else if (a == "built-clear") status["built-clear"] = "Nothing saved";
            else if (a == "saves-export") status["saves-export"] = exportSaves?.Invoke() ?? "";
            else if (a == "saves-import")
            {
                var field = el.Q<TextField>("import-path");
                string path = field.value.Trim();
                if (path == "") { path = pickFile?.Invoke() ?? ""; field.SetValueWithoutNotify(path); }
                status["saves-import"] = path == "" ? "Type the path to the export file, then Import" : importSaves?.Invoke(path) ?? "";
            }
            FillAll();
        }

        string TestRumble()
        {
            rumbling = Gamepad.current;
            if (rumbling == null) return "No controller";
            rumbling.SetMotorSpeeds(0.6f, 0.9f);
            rumbleLeft = 0.35f;
            return "Rumbled the controller";
        }

        // ---------------------------------------------------------------- reset

        /// <summary>the first press arms, a second within 3 s resets</summary>
        void AskReset(string what)
        {
            float now = Time.realtimeSinceStartup;
            if (armed != null && armed.Value.what == what && now - armed.Value.t < 3) { armed = null; Reset(what); }
            else armed = (what, now);
            ArmLabels(); Hints();
        }

        void ArmLabels()
        {
            el.Query<Button>(className: "reset-cat").ForEach(b =>
            {
                string c = ((string)b.userData).Substring(6);
                bool on = armed?.what == c;
                b.EnableInClassList("armed", on);
                b.text = on ? "Press again to reset" : $"Reset {SettingsRows.CatLabel(c).ToLowerInvariant()}";
            });
            var all = el.Q<Button>("reset-all");
            all.EnableInClassList("armed", armed?.what == "all");
            all.text = armed?.what == "all" ? "Press again" : "Reset all";
        }

        void Reset(string what)
        {
            var d = Settings.Defaults();
            if (what == "all")
            {
                // the held graphics options reset in the draft and wait for Apply like any other change to them
                var applied = SettingsRows.HELD_FIELDS.ToDictionary(f => f, f => s[f]);
                foreach (var kv in d.v) s[kv.Key] = kv.Value;
                foreach (var f in SettingsRows.HELD_FIELDS) { draft[f] = s[f]; s[f] = applied[f]; }
                Commit("reset", "clouds");
            }
            else
            {
                var whats = new List<string>();
                var lens = s["goggleLens"]; // the outfit preset carries a lens, but the lens is Camera's setting
                foreach (var r in SettingsRows.RowsOf(what)) if (r.set != null && !r.external) { r.set(Src(r), r.get(d)); if (!r.held) whats.Add(r.What); }
                if (what == "rider") s["goggleLens"] = lens;
                if (what == "controls") { s["keys"] = d["keys"]; s["padKeys"] = d["padKeys"]; s["keysNote"] = false; whats.Add("keys"); whats.Add("padKeys"); }
                Commit(whats.ToArray());
            }
            DrawSlots();
        }

        // ---------------------------------------------------------------- categories, search, detail, peek

        public void OpenCat(string c, bool focusFirst)
        {
            cat = c;
            if (search.value != "") { search.SetValueWithoutNotify(""); ApplySearch(); }
            catsEl.Query<Button>(className: "cat").ForEach(b => b.EnableInClassList("on", (string)b.userData == c));
            foreach (var kv in pages) kv.Value.style.display = kv.Key == c ? DisplayStyle.Flex : DisplayStyle.None;
            rowsEl.scrollOffset = Vector2.zero;
            armed = null; ArmLabels();
            if (focusFirst) screen.Focus(FirstRow());
            Hints();
        }

        VisualElement FirstRow()
        {
            var items = screen?.Items() ?? new List<VisualElement>();
            return items.FirstOrDefault(e => e.GetFirstAncestorOfType<ScrollView>() == rowsEl && !e.ClassListContains("reset-cat")) ?? el.Q("cat-" + cat);
        }

        void Cycle(int d)
        {
            var shown = SettingsRows.CATEGORIES.Where(c => !SettingsRows.CatHidden(c.id)).Select(c => c.id).ToList();
            int i = shown.IndexOf(cat);
            string next = shown[((i + d) % shown.Count + shown.Count) % shown.Count];
            bool inCats = screen.focused != null && catsEl.Contains(screen.focused);
            OpenCat(next, !inCats);
            if (inCats) screen.Focus(el.Q("cat-" + next));
        }

        static string SearchText(Row r, Settings s) => $"{r.label} {r.desc(s)}".ToLowerInvariant();

        void ApplySearch()
        {
            var q = search.value.Trim().ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            bool on = q.Length > 0;
            el.EnableInClassList("searching", on);
            foreach (var (r, e) in rowEls) e.EnableInClassList("miss", on && !q.All(w => SearchText(r, s).Contains(w)));
            el.Query(className: "keyrow").ForEach(k => k.EnableInClassList("miss", on && !q.All(w => ((string)k.userData).Contains(w))));
            // a key block shows when one of its keys matched
            foreach (var (r, e) in rowEls) if (on && r.kind == RowKind.custom && e.Query(className: "keyrow").Where(k => !k.ClassListContains("miss")).ToList().Count > 0) e.RemoveFromClassList("miss");
            bool any = false;
            foreach (var kv in pages)
            {
                var page = kv.Value;
                page.Query(className: "sect").ForEach(sec => sec.EnableInClassList("miss", on && sec.Query(className: "srow").Where(x => !x.ClassListContains("miss") && !x.ClassListContains("gone") && !x.ClassListContains("keyrow")).ToList().Count == 0));
                bool vis = page.Query(className: "sect").Where(x => !x.ClassListContains("miss") && !x.ClassListContains("gone")).ToList().Count > 0;
                if (on) { page.style.display = vis && !SettingsRows.CatHidden(kv.Key) ? DisplayStyle.Flex : DisplayStyle.None; any |= vis && !SettingsRows.CatHidden(kv.Key); }
                else page.style.display = kv.Key == cat ? DisplayStyle.Flex : DisplayStyle.None;
            }
            catsEl.Query<Button>(className: "cat").ForEach(b => b.EnableInClassList("on", !on && (string)b.userData == cat));
            nomatch.style.display = on && !any ? DisplayStyle.Flex : DisplayStyle.None;
            Hints();
        }

        void ShowDetail(VisualElement f)
        {
            if (detail == null) return;
            detail.Clear();
            var rowE = f;
            while (rowE != null && !(rowE.userData is Row)) rowE = rowE.parent;
            if (rowE?.userData is Row r)
            {
                var src = Src(r);
                string keyLabel = f.ClassListContains("key") ? f.parent.parent.Q<Label>(className: "lbl")?.text : null;
                Text(detail, "eyebrow", SettingsRows.CatLabel(SettingsRows.CatOf(r)).ToUpperInvariant());
                Text(detail, "h3", (keyLabel ?? r.label).ToUpperInvariant());
                Text(detail, "p", r.desc(src));
                if (rowE.Q<Label>(className: "sdesc") is Label sdesc) sdesc.text = r.desc(src);
                var note = r.note?.Invoke(src);
                if (note != null) Text(detail, "note", note);
                if (rowE.ClassListContains("pending")) Text(detail, "note", "Waiting for Apply (Graphics > Apply).");
                if (r.cost != null) { Text(detail, "b", "COST"); Text(detail, "p", r.cost); }
                var pl = SettingsRows.PresetLine(r, src);
                if (pl != null) { Text(detail, "b", "PRESETS"); Text(detail, "p", pl); }
                if (Waiting.TryGetValue(r.id, out var card)) Text(detail, "note", $"Saved. The Unity version does not use it yet ({card}).");
                if (r.id == "keys" || r.id == "padkeys") Text(detail, "note", "The Unity ride uses steer, tuck, brake, jump, grab, the presses, skate and restart so far; the rest are saved for their cards.");
            }
            else if (f?.userData is string c && c.StartsWith("reset:"))
            {
                Text(detail, "h3", $"RESET {SettingsRows.CatLabel(c.Substring(6)).ToUpperInvariant()}");
                Text(detail, "p", "Puts every setting in this category back to its default. Press twice.");
            }
            else if (f?.userData is string cc)
            {
                Text(detail, "eyebrow", "CATEGORY");
                Text(detail, "h3", SettingsRows.CatLabel(cc).ToUpperInvariant());
                Text(detail, "p", string.Join(", ", SettingsRows.SECTIONS.Where(x => x.cat == cc).Select(x => x.title)) + ".");
            }
            else if (f?.name == "reset-all") { Text(detail, "h3", "RESET ALL"); Text(detail, "p", "Puts every setting back to its default, keys and controller buttons included. Press twice."); }
            else if (f == search) { Text(detail, "h3", "SEARCH"); Text(detail, "p", "Type to find a setting in any category by its name or description."); }
            detail.style.display = detail.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Peek(bool on)
        {
            if (on && o?.overGame != true) return;
            if (peeking == on) return;
            peeking = on;
            el.style.opacity = on ? 0 : 1;
            peeked?.Invoke(on);
        }

        bool Intent_(Intent i, bool down)
        {
            if (i == Intent.peek) { Peek(down); return true; }
            if (!down) return false;
            var f = screen.focused;
            var r = f?.userData as Row;
            switch (i)
            {
                case Intent.left: case Intent.right: return r != null && Adjust(r, i == Intent.left ? -1 : 1);
                case Intent.select:
                    if (r != null) { Activate(r, f); return true; }
                    if (f?.userData is string c && !c.StartsWith("reset:")) { OpenCat(c, true); return true; }
                    if (f == search) { var first = screen.Items().FirstOrDefault(e => e.GetFirstAncestorOfType<ScrollView>() == rowsEl); if (first != null) screen.Focus(first); return true; }
                    if (f is TextField) return true;
                    return false;
                case Intent.prevCat: case Intent.nextCat: Cycle(i == Intent.nextCat ? 1 : -1); return true;
                case Intent.reset: if (!NO_RESET.Contains(cat) && search.value == "") AskReset(cat); return true;
                default: return false;
            }
        }

        void Hints()
        {
            if (hintBar == null) return;
            var h = new List<(string, string)> { ("select", "Select"), ("adjust", "Change"), ("cat", "Category") };
            if (o?.overGame == true) h.Add(("peek", "Hold to peek"));
            if (search.value == "" && !NO_RESET.Contains(cat)) h.Add(("reset", armed?.what == cat ? "Press again to reset" : $"Reset {SettingsRows.CatLabel(cat).ToLowerInvariant()}"));
            h.Add(("back", search.value != "" ? "Clear search" : "Back"));
            MenuNav.Hints(hintBar, h.ToArray());
            cathint.Clear();
            bool pad = MenuNav.lastWasPad;
            foreach (var k in pad ? new[] { MenuNav.PadGlyph(MenuNav.padKind, 4), MenuNav.PadGlyph(MenuNav.padKind, 5) } : new[] { "Q", "E" }) Text(cathint, "kbd", k);
        }

        // ---------------------------------------------------------------- element helpers

        internal static VisualElement Add(VisualElement parent, string cls)
        {
            var e = new VisualElement();
            e.AddToClassList(cls);
            parent?.Add(e);
            return e;
        }

        internal static Label Text(VisualElement parent, string cls, string text)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            parent?.Add(l);
            return l;
        }

        internal static Button Btn(VisualElement parent, string cls, string text, Action click)
        {
            var b = new Button(click) { text = text, focusable = false };
            b.AddToClassList(cls);
            parent?.Add(b);
            return b;
        }
    }
}
