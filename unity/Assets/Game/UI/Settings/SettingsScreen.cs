using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Options;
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
        /// <summary>the music tracks of the loaded playlists, read when Credits opens</summary>
        public Func<IEnumerable<Credit>> credits;
        public Action onClose;
    }

    /// <summary>
    /// FEAT-455 (U-72): the TS FEAT-128 settings screen (ui/SettingsOverlay.ts, layout B) in UI Toolkit: categories on
    /// the left, rows of label and control in the middle, the focused row's detail on the right, the search box, Peek over
    /// the game, the per-category and Reset all double press, the key and controller slots (SettingsSlots.cs), and the
    /// FEAT-285 draft: the held graphics rows edit a copy until Apply, and leaving with changes waiting asks Apply, Discard
    /// or Keep editing. Every row says its default and can be put back (SettingsScreen.Defaults.cs), and Feature flags lists
    /// again the rows marked as one. Every row comes from SettingsRows; rows whose system the Unity version does not have
    /// yet say so in the detail panel (`Waiting`, `NotNeeded`: SettingsNotes.cs). One instance, reused; `Tick` runs it each frame while open.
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

        SettingsOpen o;
        string cat = "gameplay";
        readonly SettingsEditor editor;
        readonly DoublePress resetArm = new DoublePress();
        readonly TextField search;
        readonly VisualElement detail, hintBar, leave, cathint, peekB;
        readonly Button changedB;
        readonly ScrollView rowsEl, catsEl;
        readonly Label fpsEl, nomatch;
        readonly NavScreen leaveScreen;
        readonly Dictionary<string, VisualElement> pages = new Dictionary<string, VisualElement>();
        readonly List<(Row r, VisualElement e)> rowEls = new List<(Row, VisualElement)>();
        readonly Dictionary<string, string> status = new Dictionary<string, string>();
        float fpsTimer, rumbleLeft;
        Gamepad rumbling;
        bool peeking;

        public bool isOpen => o != null;
        public string category => cat;

        public SettingsScreen(Settings s)
        {
            this.s = s;
            editor = new SettingsEditor(s);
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
            changedB = Btn(top, "filter", "Changed", ToggleChanged);
            changedB.AddToClassList("nav");
            changedB.name = "changed";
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
                onFocus = e => { ShowDetail(e); Hints(); },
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
            changedOnly = false;
            editor.ResetDraft();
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

        /// <summary>Esc / B and the close button alike: a search typed or the Changed list clears first, then the screen closes</summary>
        public void Back()
        {
            if (changedOnly) { ToggleChanged(); return; }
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
            editor.ResetDraft();
            CancelListen();
            Peek(false);
            resetArm.Clear();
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
            if (resetArm.Expire(Time.realtimeSinceStartup)) { ArmLabels(); Hints(); }
            TickListen();
            TickMusic(dt);
            if (rumbling != null && (rumbleLeft -= dt) <= 0) { rumbling.SetMotorSpeeds(0, 0); rumbling = null; }
        }

        // ---------------------------------------------------------------- building

        VisualElement Page(string c, string label)
        {
            var page = Add(null, "page");
            page.name = "page-" + c;
            Text(page, "pagetitle", label.ToUpperInvariant());
            bool first = true;
            foreach (var sec in SettingsRows.SectionsOf(c))
            {
                var sect = Add(page, "sect");
                var sh = Add(sect, "sh");
                Text(sh, "sh-title", sec.title.ToUpperInvariant());
                if (first && SettingsEditor.CanReset(c))
                {
                    var b = Btn(sh, "reset-cat", SettingsEditor.ResetLabel(c, false), () => AskReset(c));
                    b.AddToClassList("nav");
                    b.userData = "reset:" + c;
                }
                first = false;
                foreach (var r in sec.rows) sect.Add(RowEl(r, c == SettingsRows.Flags ? "flag-" : "row-"));
            }
            return page;
        }

        /// <summary>a row's element: "row-" and its id where it lives, "flag-" and its id for its copy on Feature flags</summary>
        VisualElement RowEl(Row r, string prefix)
        {
            var e = new VisualElement { name = prefix + r.id, userData = r };
            e.AddToClassList("srow");
            rowEls.Add((r, e));
            if (r.kind == RowKind.info) { e.AddToClassList("info"); Text(e, "txt", r.desc(s)); return e; }
            if (r.kind == RowKind.custom) { e.AddToClassList("block"); Add(e, "mount").name = "mount-" + r.mount; return e; }
            e.AddToClassList("nav");
            e.RegisterCallback<ClickEvent>(ev => { screen.Focus(e, false); if (!OnControl(ev.target as VisualElement, e)) Activate(r, e); });
            var names = Add(e, "names");
            Text(names, "lbl", r.label);
            if (SettingsEditor.HasDefault(r)) DefaultBtn(names, () => { screen.Focus(e, false); PutBack(r); });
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
                        double q = RowStep.Snap(r, ev.newValue);
                        if (SettingsRows.Str(q) != SettingsRows.Str(r.get(editor.Source(r)))) Change(r, q);
                    });
                    ctl.Add(sl);
                    Text(ctl, "val", "");
                    break;
                case RowKind.color:
                    e.AddToClassList(NavScreen.PadSkip); // its hex field needs a keyboard; the pad picks the outfit preset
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

        /// <summary>the held fields changed in the draft and not applied yet</summary>
        public List<string> Pending() => editor.Pending();

        void FillAll()
        {
            int pending = Pending().Count;
            foreach (var (r, e) in rowEls)
            {
                var src = editor.Source(r);
                e.EnableInClassList("gone", r.hidden?.Invoke() == true);
                e.EnableInClassList("overridden", editor.Overridden(r, RunOptions.Current) != null);
                e.EnableInClassList("waiting", Waiting.ContainsKey(r.id) || NotNeeded.ContainsKey(r.id));
                if (r.kind == RowKind.action)
                {
                    var b = e.Q<Button>("act");
                    string st = status.TryGetValue(r.id, out var m) ? m : "";
                    if (r.id == MusicRow && musicStatus != null) st = musicStatus();
                    if (r.id == "gfx-apply")
                    {
                        st = SettingsEditor.ApplyStatus(pending);
                        b.SetEnabled(pending > 0);
                        b.EnableInClassList("primary", pending > 0);
                    }
                    e.Q<Label>(className: "status").text = st;
                    continue;
                }
                if (!r.valued) continue;
                object v = r.get(src);
                if (SettingsEditor.HasDefault(r)) FillDefault(e, editor.IsChanged(r), editor.DefaultLine(r));
                e.EnableInClassList("pending", editor.IsPending(r));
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
            ShowDetail(screen.focused);
            Hints();
        }

        void Change(Row r, object v) => Took(r, editor.Change(r, v));

        void Took(Row r, EditResult did)
        {
            switch (did)
            {
                case EditResult.Outside: case EditResult.Held: FillAll(); break; // a held row waits for Apply
                case EditResult.Saved: Commit(r.What); break;
            }
        }

        /// <summary>the held graphics options go live; the settings screen stays open</summary>
        void Apply()
        {
            if (!editor.ApplyDraft()) return;
            o?.onChange?.Invoke("save");
            if (o?.onApply != null) o.onApply(); else o?.onChange?.Invoke("quality");
            editor.ResetDraft();
            FillAll();
        }

        void Discard() { editor.ResetDraft(); FillAll(); }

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
            bool takes = r.kind == RowKind.toggle || r.kind == RowKind.seg || r.kind == RowKind.pick || r.kind == RowKind.slider;
            if (takes && RowStep.TryStep(r, editor.Source(r), d, StepRule.Adjust, out var next)) Change(r, next);
            return takes;
        }

        /// <summary>
        /// the click landed on one of the row's own controls (a button, slider or text field), which handle it; anywhere
        /// else in the row, the on / off pill included, activates the row
        /// </summary>
        static bool OnControl(VisualElement t, VisualElement row)
        {
            for (; t != null && t != row; t = t.parent)
                if (t is Button || t is Slider || t is TextField) return true;
            return false;
        }

        /// <summary>A / Enter / click on a row</summary>
        void Activate(Row r, VisualElement e)
        {
            bool steps = r.kind == RowKind.toggle || r.kind == RowKind.seg || r.kind == RowKind.pick;
            if (steps) { if (RowStep.TryStep(r, editor.Source(r), 1, StepRule.Cycle, out var next)) Change(r, next); }
            else if (r.kind == RowKind.color) e.Q<TextField>("hex").Focus();
            else if (r.kind == RowKind.action) RunAction(r.action);
        }

        void RunAction(string a)
        {
            if (a == "keys-reset") { Commit(editor.ResetKeys()); DrawSlots(); }
            else if (a == "pad-reset") { Commit(editor.ResetPadKeys()); DrawSlots(); }
            else if (a == "gfx-apply") Apply();
            else if (a == "rumble-test") status["rumble-test"] = TestRumble();
            else if (a == "built-clear") status["built-clear"] = "Nothing saved";
            else if (a == "saves-export") status["saves-export"] = exportSaves?.Invoke() ?? "";
            else if (a == MusicRow) status[MusicRow] = musicDownload?.Invoke() ?? "";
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

        // ---------------------------------------------------------------- categories, search, detail, peek

        public void OpenCat(string c, bool focusFirst)
        {
            cat = c;
            if (Filtering) { search.SetValueWithoutNotify(""); changedOnly = false; ApplySearch(); }
            catsEl.Query<Button>(className: "cat").ForEach(b => b.EnableInClassList("on", (string)b.userData == c));
            foreach (var kv in pages) kv.Value.style.display = kv.Key == c ? DisplayStyle.Flex : DisplayStyle.None;
            rowsEl.scrollOffset = Vector2.zero;
            resetArm.Clear(); ArmLabels();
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
            string next = SettingsEditor.NextCategory(cat, d);
            bool inCats = screen.focused != null && catsEl.Contains(screen.focused);
            OpenCat(next, !inCats);
            if (inCats) screen.Focus(el.Q("cat-" + next));
        }

        void ApplySearch()
        {
            var q = SettingsEditor.SearchWords(search.value);
            bool on = q.Length > 0 || changedOnly;
            el.EnableInClassList("searching", on);
            el.EnableInClassList("changed-only", changedOnly);
            changedB.EnableInClassList("on", changedOnly);
            nomatch.text = changedOnly && q.Length == 0 ? "Every setting is at its default." : "No settings match.";
            foreach (var (r, e) in rowEls)
                e.EnableInClassList("miss", !SettingsEditor.Matches(SettingsEditor.SearchText(r, s), q) || changedOnly && !editor.IsChanged(r));
            el.Query(className: "keyrow").ForEach(k =>
                k.EnableInClassList("miss", !SettingsEditor.Matches((string)k.userData, q) || changedOnly && !k.ClassListContains("changed")));
            // a key block shows when one of its keys matched
            foreach (var (r, e) in rowEls) if (on && r.kind == RowKind.custom && e.Query(className: "keyrow").Where(k => !k.ClassListContains("miss")).ToList().Count > 0) e.RemoveFromClassList("miss");
            bool any = false;
            foreach (var kv in pages)
            {
                var page = kv.Value;
                page.Query(className: "sect").ForEach(sec => sec.EnableInClassList("miss", on && sec.Query(className: "srow").Where(x => !x.ClassListContains("miss") && !x.ClassListContains("gone") && !x.ClassListContains("keyrow")).ToList().Count == 0));
                bool vis = page.Query(className: "sect").Where(x => !x.ClassListContains("miss") && !x.ClassListContains("gone")).ToList().Count > 0;
                vis &= !SettingsRows.CatHidden(kv.Key) && kv.Key != SettingsRows.Flags; // a flag shows once, where it lives
                if (on) { page.style.display = vis ? DisplayStyle.Flex : DisplayStyle.None; any |= vis; }
                else page.style.display = kv.Key == cat ? DisplayStyle.Flex : DisplayStyle.None;
            }
            catsEl.Query<Button>(className: "cat").ForEach(b => b.EnableInClassList("on", !on && (string)b.userData == cat));
            nomatch.style.display = on && !any ? DisplayStyle.Flex : DisplayStyle.None;
            Hints();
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
                case Intent.reset: if (SettingsEditor.CanReset(cat) && !Filtering) AskReset(cat); return true;
                case Intent.putBack: PutBackFocused(); return true;
                default: return false;
            }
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
