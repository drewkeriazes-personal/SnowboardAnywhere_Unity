using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Picker
{
    // Game.UI has a Row of its own (the settings rows): this one is the picker's
    using Row = SnowboardAnywhere.Game.Packs.Row;

    /// <summary>
    /// FEAT-457 (U-74): the TS "Change resort" panel (ui/ResortPicker.ts, FEAT-222/246/302) in UI Toolkit, over the card row.
    /// A Find a resort field, then the rows of <see cref="ResortRows"/>: the packs on disk (Ride; "needs rebuild"; Update)
    /// and the catalog's resorts to download, favorites first under their own heading with a star beside each row.
    /// A Download or Update row shows its download's progress (it runs off the main thread in <see cref="PackLibrary"/>)
    /// and, done, goes to the resort; picked again while it runs, it cancels. The panel shows the packs on disk at once
    /// and adds the catalog when it answers (offline: the packs on disk only). For a signed-in maintainer
    /// (<see cref="ResortBuilds"/>) typing in Find a resort also searches OpenSkiData and lists the ski areas to build,
    /// each with Build it, and a row whose resort has a build says how it is going, with a link to its run or publish PR.
    /// Open, it is the top MenuNav screen (<see cref="nav"/>), so the keys and the pad move through its rows and Esc / B
    /// closes it, never reaching the menu behind it.
    /// </summary>
    public sealed class ResortPicker
    {
        public readonly VisualElement el;
        /// <summary>the picker's MenuNav screen: Find a resort, the rows and their stars</summary>
        public readonly NavScreen nav;
        readonly PackLibrary lib;
        readonly ISaveStore store;
        readonly string current;
        readonly Action<string> go;
        readonly bool pinned;
        /// <summary>get the current resort's newer release and reload into it, panel open or not; null on the first-run screen</summary>
        readonly Action update;
        /// <summary>the maintainer's search and builds; null where there is none (a still, the tests)</summary>
        readonly ResortBuilds builds;
        readonly TextField find;
        readonly Label findNote;
        readonly IVisualElementScheduledItem search;
        readonly ScrollView list;
        /// <summary>the rows drawn now, by slug: the button and its note</summary>
        readonly Dictionary<string, (Button b, Label note, Row row)> shown = new Dictionary<string, (Button, Label, Row)>();
        /// <summary>downloads started from this panel: it goes to the resort when one is done</summary>
        readonly HashSet<string> started = new HashSet<string>();
        /// <summary>the line of the current resort's update button; null when it has no update</summary>
        Label updateLine;
        IVisualElementScheduledItem tick;

        public bool open => el.style.display == DisplayStyle.Flex;

        /// <summary>`go(slug)`: ride that resort (App reloads into it). `pinned`: Esc leaves it open (the first-run screen, FEAT-487)</summary>
        public ResortPicker(PackLibrary lib, ISaveStore store, string current, Action<string> go, bool pinned = false,
            ResortBuilds builds = null, Action update = null)
        {
            this.update = update;
            this.lib = lib; this.store = store; this.current = current; this.go = go; this.pinned = pinned; this.builds = builds;
            el = new VisualElement { name = "resort-picker" };
            el.AddToClassList("pop");
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Picker"));
            el.Add(new Label("CHANGE RESORT") { name = "ph" });
            find = new TextField { name = "find", maxLength = 100 };
            find.AddToClassList("nav");
            find.textEdition.placeholder = "Find a resort";
            find.RegisterValueChangedCallback(_ => QueryEdited());
            el.Add(find);
            findNote = new Label { name = "find-note" };
            el.Add(findNote);
            search = el.schedule.Execute(() => _ = builds.Search(find.value, Listed));
            search.Pause();
            list = new ScrollView(ScrollViewMode.Vertical) { name = "courses", horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            el.Add(list);
            nav = new NavScreen(el)
            {
                primary = () => shown.Values.FirstOrDefault(s => s.row.on).b ?? shown.Values.FirstOrDefault().b ?? (VisualElement)find,
                onBack = () => { if (!pinned) Close(); }, // pinned (first run): nothing to go back to
                // Enter in Find a resort goes to the first row; the field takes the keys while it has the focus
                onIntent = (i, down) => { if (!down || i != Intent.select || nav.focused != find) return false; nav.Focus(shown.Values.FirstOrDefault().b ?? (VisualElement)find); return true; },
                onFocus = e => { if (e == find) find.Focus(); else find.Blur(); },
            };
            el.style.display = DisplayStyle.None;
        }

        public void Toggle() { if (open) Close(); else Open(); }

        /// <summary>show the panel; the task ends when the catalog answers, with it (null offline)</summary>
        public async Task<Catalog> Open()
        {
            el.style.display = DisplayStyle.Flex;
            started.Clear();
            // each opening starts with an empty field, as TS makes the field anew
            find.SetValueWithoutNotify("");
            Follow(true);
            Draw();
            tick ??= el.schedule.Execute(Tick).Every(200);
            tick.Resume();
            MenuNav.typing = find;
            MenuNav.Push(nav);
            var cat = await lib.ReadCatalog();
            if (open) Draw();
            return cat;
        }

        /// <summary>a pack was installed or published: ask for the catalog again and list what is there now</summary>
        public async void Reload()
        {
            if (!open) return;
            await lib.ReadCatalog();
            if (open) Draw();
        }

        /// <summary>while open the list follows the search, the builds and the account</summary>
        void Follow(bool on)
        {
            if (builds == null) return;
            search.Pause();
            builds.Reset();
            builds.Changed -= Draw;
            builds.Watch.Changed -= BuildsChanged;
            builds.Account.Changed -= AccountChanged;
            if (!on) return;
            builds.Changed += Draw;
            builds.Watch.Changed += BuildsChanged;
            builds.Account.Changed += AccountChanged;
            _ = builds.Watch.Refresh();
        }

        void QueryEdited()
        {
            search.Pause();
            if (builds != null && builds.QueryChanged(find.value)) search.ExecuteLater(ResortBuilds.SearchPauseMs);
            Draw();
        }

        void AccountChanged(AccountState state) => builds.AccountChanged(find.value, Listed);

        void BuildsChanged(IReadOnlyList<BuildInfo> all, IReadOnlyList<BuildChange> changes)
        {
            Draw();
            // a build just published is in the catalog, or soon (its CDN can lag)
            if (changes.Any(c => c.Build.State == BuildState.Published && c.Prev != null && c.Prev.State != BuildState.Published)) Reload();
        }

        /// <summary>the slugs listed without the search</summary>
        IEnumerable<string> Listed() => ResortRows.Rows(current, lib.Local(), lib.catalog, lib.formats).Select(r => r.slug);

        /// <summary>focus the row of `slug` if it is listed (the first-run screen's suggestion)</summary>
        public void Focus(string slug)
        {
            if (!shown.TryGetValue(slug, out var s)) return;
            list.schedule.Execute(() => list.ScrollTo(s.b)); // after the rows are laid out
            nav.Focus(s.b, false);
        }

        public void Close()
        {
            if (!open) return;
            el.style.display = DisplayStyle.None;
            Follow(false);
            tick?.Pause();
            MenuNav.Pop(nav);
            if (MenuNav.typing == find) MenuNav.typing = null;
            find.Blur();
        }

        void Draw()
        {
            var focused = nav.focused;
            string focusSlug = focused?.userData as string, focusName = focused?.name;
            list.Clear();
            shown.Clear();
            updateLine = null;
            string q = find.value?.Trim() ?? "";
            var listed = ResortRows.Rows(current, lib.Local(), lib.catalog, lib.formats);
            var all = ResortRows.FavoritesFirst(listed, ResortRows.Favorites(store));
            var rows = builds != null ? builds.Shown(all, q)
                : all.Where(r => q == "" || ResortRows.NameMatches(q, r.name, r.slug)).ToList();
            bool tiers = rows.Any(r => r.fav);
            for (int i = 0; i < rows.Count; i++)
            {
                if (tiers && (i == 0 || rows[i - 1].fav != rows[i].fav)) Tier(rows[i].fav ? "FAVORITES" : "ALL RESORTS", i == 0);
                AddRow(rows[i]);
            }
            if (rows.Count == 0) Tier(q == "" ? "NO RESORTS YET: CONNECT TO DOWNLOAD ONE" : "NO RESORT BY THAT NAME", true);
            string skipped = builds?.SkippedLine(q) ?? "";
            if (skipped != "") list.Add(Note("skipped-note", skipped));
            findNote.text = builds?.Note ?? "";
            findNote.style.display = findNote.text == "" ? DisplayStyle.None : DisplayStyle.Flex;
            Tick();
            var again = focusSlug == null ? null
                : list.Query<Button>().Where(b => (string)b.userData == focusSlug && b.name == focusName).First();
            if (again != null) nav.Focus(again, false);
            else nav.Refresh();
        }

        void Tier(string text, bool first)
        {
            var t = new Label(text);
            t.AddToClassList("tier");
            if (first) t.AddToClassList("first");
            list.Add(t);
        }

        static Label Note(string cls, string text)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            return l;
        }

        void AddRow(Row r)
        {
            var line = new VisualElement();
            line.AddToClassList("rrow");
            var b = new Button(() => Pick(r)) { userData = r.slug, focusable = false, tooltip = builds?.WhyFailed(r.slug) ?? "" };
            b.AddToClassList("course");
            if (r.act != RowAct.none) b.AddToClassList("nav");
            b.EnableInClassList("on", r.on);
            b.EnableInClassList("get", r.act == RowAct.get);
            b.EnableInClassList("build", r.act == RowAct.build);
            if (r.build != null) b.AddToClassList("build-" + r.build.Kind.ToString().ToLowerInvariant());
            b.SetEnabled(r.act != RowAct.none);
            var name = new VisualElement();
            name.AddToClassList("cn");
            name.Add(new Label(r.name));
            if (r.preview) { var p = new Label("PREVIEW") { tooltip = "Did not pass the resort quality gate yet" }; p.AddToClassList("badge-preview"); name.Add(p); }
            b.Add(name);
            line.Add(b);
            list.Add(line);
            if (r.detail != null)
            {
                // a resort to build: its place and size, then Build it or how the build is going; no star
                b.Add(Note("cl", r.detail));
                var doing = Note("cb", r.note);
                b.Add(doing);
                shown[r.slug] = (b, doing, r);
                AddBuildLink(r);
                return;
            }
            var note = Note("cl", r.note);
            b.Add(note);
            if (r.build != null) b.Add(Note("cb", r.build.Label));
            string what = r.fav ? $"Remove {r.name} from favorites" : $"Add {r.name} to favorites";
            var star = new Button(() => { ResortRows.ToggleFavorite(store, r.slug); Draw(); }) { name = "star", text = r.fav ? "★" : "☆", tooltip = what, userData = r.slug, focusable = false };
            star.AddToClassList("star");
            star.AddToClassList("nav");
            star.EnableInClassList("on", r.fav);
            line.Add(star);
            shown[r.slug] = (b, note, r);
            if (r.update != null && update != null) AddUpdate(r);
            AddBuildLink(r);
        }

        /// <summary>the current resort's update, a button under its row: Enter on the row itself still means stay here</summary>
        void AddUpdate(Row r)
        {
            var line = new VisualElement();
            line.AddToClassList("rrow");
            var b = new Button(() =>
            {
                if (lib.Job(r.slug)?.running == true) lib.Cancel(r.slug);
                else update();
                Tick();
            }) { name = "update", userData = r.slug, focusable = false };
            foreach (string cls in new[] { "course", "nav", "get" }) b.AddToClassList(cls);
            b.Add(updateLine = Note("cl", r.update));
            line.Add(b);
            list.Add(line);
        }

        /// <summary>the build's run or publish PR on GitHub, on its own line under the row</summary>
        void AddBuildLink(Row r)
        {
            if (r.build == null) return;
            var link = new Button(() => Application.OpenURL(r.build.Href))
            {
                name = "build-link", text = r.build.Link, userData = r.slug, focusable = false,
            };
            link.AddToClassList("nav");
            list.Add(link);
        }

        /// <summary>pick the row of `slug` as a click on it does; false when it is not listed or its row does nothing</summary>
        public bool Pick(string slug)
        {
            if (!shown.TryGetValue(slug, out var s) || s.row.act == RowAct.none) return false;
            Pick(s.row);
            return true;
        }

        void Pick(Row r)
        {
            if (r.act == RowAct.build)
            {
                _ = builds.Build(r.slug);
                return;
            }
            if (r.act == RowAct.get)
            {
                var j = lib.Job(r.slug);
                if (j != null && j.running) { lib.Cancel(r.slug); started.Remove(r.slug); Draw(); return; }
                lib.Download(r.slug);
                started.Add(r.slug);
                Tick();
                return;
            }
            if (r.slug == current) Close();
            else go(r.slug);
        }

        /// <summary>each Download / Update row's line from its download, as TS polls the job</summary>
        void Tick()
        {
            foreach (var (slug, (b, note, row)) in shown)
            {
                if (row.on && updateLine != null)
                {
                    var u = lib.Job(slug);
                    updateLine.text = u?.running == true ? $"{u.Line()} (pick again to cancel)"
                        : u?.phase == "error" ? "Download failed. Try again" : row.update;
                }
                if (row.act != RowAct.get) continue;
                var j = lib.Job(slug);
                if (j == null) { note.text = row.note; b.tooltip = ""; continue; }
                if (j.running) { note.text = j.Line(); b.tooltip = "Pick again to cancel"; }
                else if (j.phase == "error") { note.text = "Download failed"; b.tooltip = j.error; }
                else if (j.phase == "done" && started.Remove(slug)) { note.text = "Ready"; go(slug); }
                else note.text = row.note;
            }
        }
    }
}
