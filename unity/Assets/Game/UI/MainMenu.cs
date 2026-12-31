using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): the TS FEAT-128 main menu (ui/MainMenu.ts, layout B) in UI Toolkit, built from code and styled by
    /// Theme.uss (TS theme.css): the place as the title over the live resort, one big RIDE naming the mode, the card row
    /// (the resort with Snowboard / Skis, Free ride, Time trial, Outrun, Change resort), Settings, Controls, Credits and Quit in
    /// the corner, the hint bar and a slim load bar. RIDE pressed while loading waits for <see cref="SetReady"/>.
    /// "or drop in from the map" (U-70) rides with the map open first. What is not ported yet says so on the line under RIDE
    /// (<see cref="Note"/>): the course list and Outrun options panels (the pause menu's Mode has them). FEAT-455 (U-72):
    /// Settings, Controls and Credits open the settings screen (<see cref="OpenSettings"/>), and <see cref="nav"/> moves the
    /// focus with the keys and the pad (MenuNav; B or Square / X switches Snowboard / Skis). Change resort fires
    /// <see cref="ChangeResort"/> (U-74's picker). The corner's <see cref="account"/> slot holds the account line, which
    /// the app fills (Game.Accounts AccountLine).
    /// </summary>
    public sealed class MainMenu
    {
        public readonly VisualElement el;
        /// <summary>RIDE with the mode on the cards, once the resort is ready</summary>
        public event Action<Mode> Ride;
        /// <summary>U-70: "or drop in from the map", with the mode on the cards, once the resort is ready</summary>
        public event Action<Mode> Map;
        /// <summary>U-70: "reset to resort start" (forget the map drop-in)</summary>
        public event Action ResetStart;
        /// <summary>the Change resort card (the app opens the resort picker over the cards)</summary>
        public event Action ChangeResort;
        /// <summary>FEAT-455: Settings (null: the last category), Controls or Credits</summary>
        public event Action<string> OpenSettings;
        /// <summary>Gear, in the corner: the gear room (the app says so on the note line while the resort still loads)</summary>
        public event Action OpenGear;
        /// <summary>What's new, under RIDE: the page of what came out lately</summary>
        public event Action OpenFun;
        /// <summary>how many of them are new and the names to show, asked each time the link is drawn</summary>
        public Func<(int count, string names)> FunNews { get; set; }
        /// <summary>Quit, in the corner: close the game</summary>
        public event Action QuitGame;
        /// <summary>FEAT-455: Snowboard / Skis changed here (the settings keep it)</summary>
        public event Action<string> DisciplineChanged;
        public readonly NavScreen nav;
        /// <summary>the corner's account line slot, before Settings (empty until the app mounts the line)</summary>
        public readonly VisualElement account;
        public Mode mode { get; private set; } = Mode.free;
        public string discipline { get; private set; } = "board";
        public bool ready { get; private set; }
        public string note => noteEl.text;

        readonly Button ride;
        readonly Label rideMode, noteEl, loadLabel, newsCount, newsNames;
        readonly VisualElement loadFill, seg;
        /// <summary>RIDE or the map pressed while loading (TS waiting)</summary>
        Action<Mode> waiting;
        readonly Label whereEl, metaEl;
        readonly string resortMeta;
        readonly VisualElement resetEl;
        readonly List<Texture2D> textures = new List<Texture2D>();

        static readonly string[] ModeLabel = { "Free ride", "Time trial", "Outrun" };

        public MainMenu(MenuInfo o)
        {
            el = new VisualElement { name = "menu" };
            el.Add(Shade("shade-left", true, textures));
            el.Add(Shade("shade-bottom", false, textures));

            var top = Add(el, "top");
            var title = Add(top, "title");
            if (!string.IsNullOrEmpty(o.region)) Text(title, "region", o.region.ToUpperInvariant());
            Text(title, "h1", o.place.ToUpperInvariant());
            if (!string.IsNullOrEmpty(o.facts)) Text(title, "facts", o.facts);
            var corner = Add(top, "corner");
            account = Add(corner, "account");
            Link(corner, "GEAR", PressGear).name = "gear-link";
            foreach (var (label, cat) in new[] { ("Settings", null), ("Controls", "controls"), ("Credits", "credits") })
                Link(corner, label.ToUpperInvariant(), () => OpenSettingsFor(cat));
            Link(corner, "QUIT", () => QuitGame?.Invoke()).name = "quit-link";

            var go = Add(el, "go");
            var row = Add(go, "ride-row");
            ride = new Button(PressRide) { name = "ride" };
            ride.AddToClassList("ride");
            ride.Add(new Label("RIDE") { name = "ride-label" });
            rideMode = new Label { name = "ride-mode" };
            ride.Add(rideMode);
            row.Add(ride);
            Link(row, "or drop in from the map", PressMap);
            var start = Add(go, "start");
            whereEl = Text(start, "where", o.start);
            resetEl = Link(start, "reset to resort start", () => ResetStart?.Invoke());
            resetEl.style.display = DisplayStyle.None;
            noteEl = Text(go, "note", "");
            var news = new Button(() => OpenFun?.Invoke()) { name = "fun-link" };
            news.AddToClassList("news");
            go.Add(news);
            var newsHead = Add(news, "news-head");
            Text(newsHead, "news-title", "WHAT'S NEW ›");
            newsCount = Text(newsHead, "news-count", "");
            newsNames = Text(news, "news-names", "");

            Add(el, "spacer");
            // the card row scrolls sideways where it does not fit (TS #menu .cards overflow-x: auto, narrow)
            var cards = new ScrollView(ScrollViewMode.Horizontal)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Auto,
            };
            cards.AddToClassList("cards");
            el.Add(cards);
            var resort = Add(cards, "card");
            resort.AddToClassList("resort");
            var cname = Add(resort, "cname-row");
            Text(cname, "cname", o.resortName.ToUpperInvariant());
            if (o.preview) Text(cname, "badge-preview", "PREVIEW").tooltip = "Did not pass the resort quality gate yet";
            resortMeta = o.resortMeta;
            metaEl = Text(resort, "cmeta", resortMeta);
            seg = Add(resort, "seg");
            foreach (var (d, label) in new[] { ("board", "SNOWBOARD"), ("ski", "SKIS") })
                seg.Add(new Button(() => { SetDiscipline(d); DisciplineChanged?.Invoke(d); }) { text = label, name = d });
            Add(cards, "gap");
            Card(cards, Mode.free, "Ride anywhere on the mountain.");
            Card(cards, Mode.trial, "Race a real run against your best.");
            Card(cards, Mode.outrun, "A snow monster chases you down.");
            var change = Card(cards, null, $"{o.built} built", "Change resort", () => ChangeResort?.Invoke());
            change.AddToClassList("change");

            var foot = Add(el, "foot");
            var hints = Add(foot, "hintbar");
            foreach (var (k, what) in new[] { ("Enter / Space", "Select"), ("↑↓", "Move"), ("B", "Snowboard / Skis") })
            {
                var h = Add(hints, "hint");
                Text(h, "kbd", k);
                Text(h, "hint-text", what);
            }
            Text(foot, "version", "dev build");

            var load = Add(el, "loadbar");
            loadFill = Add(Add(load, "track"), "fill");
            loadLabel = Text(load, "label", "Loading");

            // the menu's focus is MenuNav's (TS MenuNav), so UI Toolkit never submits a button a second time
            // a list first: FocusRing adds to the tree the query walks
            foreach (var b in el.Query<Button>().ToList())
            {
                b.focusable = false;
                b.AddToClassList("nav");
                FocusRing.Add(b, b == ride ? FocusLook.Gap : b.ClassListContains("card") ? FocusLook.Card : FocusLook.Bar);
            }
            nav = new NavScreen(el)
            {
                primary = () => ride,
                onIntent = (i, down) =>
                {
                    if (!down || i != Intent.discipline) return false;
                    SetDiscipline(discipline == "board" ? "ski" : "board");
                    DisciplineChanged?.Invoke(discipline);
                    return true;
                },
            };
            SetDiscipline("board");
            DrawModes();
        }

        /// <summary>the load behind the menu, 0..1</summary>
        public void SetProgress(float f, string label)
        {
            loadFill.style.width = Length.Percent(Mathf.Clamp01(f) * 100);
            loadLabel.text = label;
        }

        /// <summary>the resort is ready: the live view shows through and a RIDE pressed early goes now</summary>
        public void SetReady()
        {
            ready = true;
            el.AddToClassList("live");
            ride.Q<Label>("ride-label").text = "RIDE";
            var w = waiting; waiting = null;
            w?.Invoke(mode);
        }

        /// <summary>
        /// The still shown until the live view is ready, under the shades (TS #menu .still): it fades out over the 0.6 s the
        /// menu's background does when the menu goes live. The menu owns the texture from here. It stays on while the
        /// settings are open over the menu, as TS's does.
        /// </summary>
        public void SetStill(Texture2D tex)
        {
            if (tex == null) return;
            textures.Add(tex);
            Picture = tex;
            var e = new VisualElement { name = "still", pickingMode = PickingMode.Ignore };
            e.AddToClassList("still");
            e.style.backgroundImage = tex;
            e.style.visibility = Visibility.Visible;
            el.Insert(0, e);
        }

        /// <summary>the still's element, or null when there is none</summary>
        public VisualElement still => el.Q("still");

        /// <summary>the still's picture, or null when there is none (the menu frees it)</summary>
        public Texture2D Picture { get; private set; }

        /// <summary>a line under RIDE (what is not ported yet); "" clears it</summary>
        public void Note(string text) => noteEl.text = text;

        public bool shown => el.style.display != DisplayStyle.None;

        public void Show()
        {
            el.style.display = DisplayStyle.Flex;
            Note("");
            ShowNews();
            nav.Focus(ride);
        }

        public void Hide() => el.style.display = DisplayStyle.None;

        /// <summary>RIDE: says Loading and waits while the resort loads (TS choose)</summary>
        public void PressRide()
        {
            if (!ready) { waiting = m => Ride?.Invoke(m); ride.Q<Label>("ride-label").text = "LOADING..."; return; }
            Ride?.Invoke(mode);
        }

        /// <summary>"or drop in from the map": waits while the resort loads, as RIDE does</summary>
        public void PressMap()
        {
            if (!ready) { waiting = m => Map?.Invoke(m); ride.Q<Label>("ride-label").text = "LOADING..."; return; }
            Map?.Invoke(mode);
        }

        /// <summary>the What's new link with how many and which, asked again after one may have been tried</summary>
        public void ShowNews()
        {
            var (count, names) = FunNews?.Invoke() ?? (0, "");
            newsCount.text = FunState.CountText(count).ToUpperInvariant();
            newsCount.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            newsNames.text = names;
        }

        public void PressGear() => OpenGear?.Invoke();

        /// <summary>where RIDE starts (BUG-037): the resort start, or a map drop-in with "reset to resort start"</summary>
        public void SetStart(string label, bool custom)
        {
            whereEl.text = custom ? "Continues at your map drop-in" : label;
            resetEl.style.display = custom ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>the pack's version, first on the line under the resort's name ("" for none)</summary>
        public void SetVersion(string version) => metaEl.text = MenuInfo.CardLine(version, resortMeta);

        /// <summary>a mode card (TS pickMode; the course list and the Outrun options are U-72's panels)</summary>
        public void Pick(Mode m)
        {
            mode = m;
            Note("");
            DrawModes();
        }

        /// <summary>the corner's Settings, Controls or Credits, by category (null: the last one)</summary>
        public void OpenSettingsFor(string cat) => OpenSettings?.Invoke(cat);

        /// <summary>Snowboard / Skis on the resort card (the settings' Ride)</summary>
        public void SetDiscipline(string d)
        {
            discipline = d;
            foreach (var b in seg.Children()) b.EnableInClassList("on", b.name == d);
        }

        void DrawModes()
        {
            el.Query(className: "mode").ForEach(c => c.EnableInClassList("on", c.name == mode.ToString()));
            rideMode.text = ModeLabel[(int)mode].ToUpperInvariant();
        }

        VisualElement Card(VisualElement parent, Mode? m, string meta, string name = null, Action click = null)
        {
            var b = new Button(click ?? (() => Pick(m.Value))) { name = m?.ToString() ?? "change" };
            b.AddToClassList("card");
            if (m != null) b.AddToClassList("mode");
            Text(b, "cname", (name ?? ModeLabel[(int)m.Value]).ToUpperInvariant());
            Text(b, "cmeta", meta);
            parent.Add(b);
            return b;
        }

        static VisualElement Add(VisualElement parent, string cls)
        {
            var e = new VisualElement();
            e.AddToClassList(cls);
            parent.Add(e);
            return e;
        }

        static Label Text(VisualElement parent, string cls, string text)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            parent.Add(l);
            return l;
        }

        static Button Link(VisualElement parent, string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("link");
            parent.Add(b);
            return b;
        }

        /// <summary>
        /// TS #menu .shade: a dark wash from the left (to clear at 68% of the width) and from the bottom (to clear at
        /// half the height) behind the text. USS has no gradients, so each is a 1-pixel-wide ramp stretched over the menu.
        /// </summary>
        static VisualElement Shade(string cls, bool fromLeft, List<Texture2D> made)
        {
            // TS stops: left .72 at 0, .3 at 42%, 0 at 68%; bottom .88 at 0, .35 at 28%, 0 at 50%
            float[] at = fromLeft ? new[] { 0f, 0.42f, 0.68f } : new[] { 0f, 0.28f, 0.5f };
            float[] a = fromLeft ? new[] { 0.72f, 0.3f, 0f } : new[] { 0.88f, 0.35f, 0f };
            const int n = 256;
            var tex = new Texture2D(fromLeft ? n : 1, fromLeft ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = cls };
            var px = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                // the distance from the dark edge, 0..1 (a texture's row 0 is its bottom)
                float d = (i + 0.5f) / n, v = 0;
                for (int k = 1; k < at.Length; k++)
                    if (d <= at[k]) { v = Mathf.Lerp(a[k - 1], a[k], (d - at[k - 1]) / (at[k] - at[k - 1])); break; }
                px[i] = new Color(6 / 255f, 10 / 255f, 20 / 255f, v);
            }
            tex.SetPixels32(px);
            tex.Apply();
            made.Add(tex);
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("shade");
            e.AddToClassList(cls);
            e.style.backgroundImage = tex;
            return e;
        }

        /// <summary>frees the shade and still textures (the menu's owner calls it when it goes)</summary>
        public void Dispose()
        {
            foreach (var tex in textures) UnityEngine.Object.Destroy(tex);
            textures.Clear();
        }
    }
}
