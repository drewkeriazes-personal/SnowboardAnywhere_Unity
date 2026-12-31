using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The What's new page: <see cref="FunList"/>'s releases, newest first, each with its cards and then its small changes, one
    /// focus stop each (the pad scrolls by focus alone). The newest releases and any with a NEW card stand open; an older one
    /// is a row that opens on a press. What a card says is <see cref="FunState"/>'s; what its button does is the opener's.
    /// </summary>
    public sealed class FunSheet : SideSheet
    {
        sealed class CardView
        {
            public FunEntry Entry;
            public VisualElement El, Foot;
            public Label Tag, Status, Key;
            public Button Go;
            public FunCard Now;
        }

        sealed class ReleaseView
        {
            public FunRelease Release;
            public Label Heading;
            /// <summary>stands for the release while it is shut</summary>
            public Button Row;
            /// <summary>empty until the release is first opened</summary>
            public VisualElement Body;
            public bool Open;
        }

        /// <summary>two, so a release of small changes alone does not leave the page with no button</summary>
        const int OpenAtFirst = 2;
        /// <summary>the most changes a shut release names</summary>
        const int NamesShown = 3;

        /// <summary>every card as it stands, in <see cref="FunList.Cards"/>' order; asked once a <see cref="Fill"/></summary>
        public Func<IReadOnlyList<FunCard>> Cards;
        /// <summary>a card with a button was pressed</summary>
        public Action<FunEntry> Pressed;
        public Action FlagsPressed;

        readonly ScrollView _list = new ScrollView(ScrollViewMode.Vertical)
        {
            verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden,
        };
        readonly FunList _news;
        readonly List<ReleaseView> _releases = new List<ReleaseView>();
        readonly Dictionary<FunEntry, CardView> _cards = new Dictionary<FunEntry, CardView>();
        readonly Button _flags;
        /// <summary>the focus to come back to, null for the first card</summary>
        VisualElement _at;
        Action _closed;

        public FunSheet(FunList news) : base("fun-stuff")
        {
            _news = news;
            _list.AddToClassList("list");
            panel.Add(_list);
            _flags = SettingsScreen.Btn(_list, "flags", "Feature flags ›", () => FlagsPressed());
            _flags.name = "fun-flags";
            _flags.AddToClassList("nav");
            foreach (var r in news.Releases) _releases.Add(Build(r));
            SettingsScreen.Text(_list, "day", "COMING SOON");
            foreach (string soon in FunList.ComingSoon) SettingsScreen.Text(_list, "soon", soon);
            SettingsScreen.Add(panel, "spacer");
            Finish();

            nav.primary = () => _at ?? First();
            nav.onInputKind = Fill; // the keys named are the pad's or the keyboard's
            nav.onIntent = (i, down) =>
            {
                if (!down || i != Intent.select || !(nav.focused?.userData is CardView c)) return false;
                Press(c);
                return true;
            };
            nav.onFocus = e =>
            {
                _at = e;
                if (e == First()) _list.scrollOffset = Vector2.zero; // the link and the day over the first card show with it
                Hints(); // they say what this one's button does
            };
        }

        /// <summary>the first thing under the link, or the link on a page with nothing out</summary>
        VisualElement First() => nav.Items().FirstOrDefault(e => e != _flags) ?? _flags;

        ReleaseView Build(FunRelease r)
        {
            var v = new ReleaseView { Release = r, Heading = SettingsScreen.Text(_list, "day", r.Heading) };
            v.Row = SettingsScreen.Btn(_list, "older", "", () =>
            {
                Unfold(v, true);
                Fill();
                var first = v.Body.Children().FirstOrDefault(NavScreen.Shown) ?? First();
                nav.Focus(first, false);
                first.schedule.Execute(() => _list.ScrollTo(first)); // it has no place to scroll to before its first layout
            });
            v.Row.name = "release-" + r.Version;
            v.Row.AddToClassList("nav");
            SettingsScreen.Text(v.Row, "day", r.Heading + "  ›");
            SettingsScreen.Text(v.Row, "names", string.Join("  ·  ", r.Cards.Concat(r.Small).Take(NamesShown).Select(e => e.Title)));
            v.Body = SettingsScreen.Add(_list, "release");
            return v;
        }

        void Unfold(ReleaseView v, bool open)
        {
            v.Open = open;
            v.Heading.style.display = v.Body.style.display = Shown(open);
            v.Row.style.display = Shown(!open);
            if (!open || v.Body.childCount > 0) return;
            foreach (var e in v.Release.Cards) _cards.Add(e, Build(e, v.Body));
            foreach (var e in v.Release.Small) BuildSmall(e, v.Body);
        }

        void BuildSmall(FunEntry e, VisualElement body)
        {
            var el = SettingsScreen.Add(body, "small");
            el.name = "fun-" + e.Id;
            el.AddToClassList("nav");
            SettingsScreen.Text(el, "name", e.Title);
            SettingsScreen.Text(el, "what", e.Line);
            el.RegisterCallback<ClickEvent>(_ => nav.Focus(el, false));
        }

        CardView Build(FunEntry e, VisualElement body)
        {
            var el = SettingsScreen.Add(body, "fun");
            el.name = "fun-" + e.Id;
            el.AddToClassList("nav");
            var head = SettingsScreen.Add(el, "head");
            SettingsScreen.Text(head, "name", e.Title);
            var tag = SettingsScreen.Text(head, "tag", "NEW");
            SettingsScreen.Text(el, "what", e.Line);
            var key = SettingsScreen.Text(el, "keyline", "");
            var foot = SettingsScreen.Add(el, "foot");
            var status = SettingsScreen.Text(foot, "status", "");
            var c = new CardView { Entry = e, El = el, Foot = foot, Tag = tag, Status = status, Key = key };
            c.Go = SettingsScreen.Btn(foot, "try", "", () => Press(c));
            el.userData = c;
            el.RegisterCallback<ClickEvent>(_ => nav.Focus(el, false));
            return c;
        }

        void Press(CardView c)
        {
            if (c.Now.Press != FunPress.None) Pressed(c.Entry);
        }

        /// <param name="over">the menu it lies over</param>
        /// <param name="back">come back to the card or link last on, not to the top</param>
        public void Open(VisualElement over, string resort, bool back, Action closed)
        {
            if (IsOpen) return;
            _closed = closed;
            if (!back)
            {
                _at = null;
                for (int i = 0; i < _releases.Count; i++) Unfold(_releases[i], i < OpenAtFirst);
            }
            Fill();
            Show(over, true, resort, "What's new");
        }

        /// <summary>
        /// every card as it stands now, and the hints that name the focused one's button. A release with a NEW card opens, and
        /// none shuts, so nothing goes away under the player.
        /// </summary>
        public void Fill()
        {
            var now = Cards();
            var asDrawn = _news.Cards.Zip(now, (e, c) => (e, c)).ToDictionary(x => x.e, x => x.c);
            foreach (var v in _releases.Where(v => !v.Open && v.Release.Cards.Any(e => asDrawn[e].New))) Unfold(v, true);
            foreach (var c in _cards.Values) Draw(c, asDrawn[c.Entry]);
            Hints();
        }

        static void Draw(CardView c, FunCard now)
        {
            c.Now = now;
            c.El.style.display = Shown(now.Shown);
            c.Tag.style.display = Shown(now.New);
            c.Foot.style.display = Shown(now.Status != "" || now.Press != FunPress.None);
            c.Status.text = now.Status;
            c.Status.EnableInClassList("on", now.Status == "On");
            c.Go.text = now.Button;
            c.Go.style.display = Shown(now.Press != FunPress.None);
            c.Key.text = now.Key;
            c.Key.style.display = Shown(now.Key != "");
        }

        static DisplayStyle Shown(bool on) => on ? DisplayStyle.Flex : DisplayStyle.None;

        protected override void Back() => Close();

        public void Close()
        {
            if (!IsOpen) return;
            Hide();
            _closed();
        }

        protected override (string what, string label)[] HintList => new[]
        {
            (what: "move", label: "Move"),
            (what: "select", label: nav.focused is Button ? "Open" : (nav.focused?.userData as CardView)?.Now.Button),
            (what: "back", label: "Back"),
        }.Where(h => !string.IsNullOrEmpty(h.label)).ToArray();
    }
}
