using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The What's new page: <see cref="FunList"/>'s cards, newest first under the day they came out, one focus stop each.
    /// What a card says is <see cref="FunState"/>'s; what its button does is the opener's.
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

        /// <summary>every card as it stands, in <see cref="FunList.All"/>'s order; asked once a <see cref="Fill"/></summary>
        public Func<IReadOnlyList<FunCard>> Cards;
        /// <summary>a card with a button was pressed</summary>
        public Action<FunEntry> Pressed;
        public Action FlagsPressed;

        readonly ScrollView _list = new ScrollView(ScrollViewMode.Vertical)
        {
            verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden,
        };
        readonly List<CardView> _cards = new List<CardView>();
        readonly Button _flags;
        /// <summary>the focus to come back to, null for the first card</summary>
        VisualElement _at;
        Action _closed;

        public FunSheet() : base("fun-stuff")
        {
            _list.AddToClassList("list");
            panel.Add(_list);
            _flags = SettingsScreen.Btn(_list, "flags", "Feature flags ›", () => FlagsPressed());
            _flags.name = "fun-flags";
            _flags.AddToClassList("nav");
            foreach (var day in FunList.All.GroupBy(FunList.Heading))
            {
                SettingsScreen.Text(_list, "day", day.Key);
                foreach (var e in day) _cards.Add(Build(e));
            }
            SettingsScreen.Text(_list, "day", "COMING SOON");
            foreach (string soon in FunList.ComingSoon) SettingsScreen.Text(_list, "soon", soon);
            SettingsScreen.Add(panel, "spacer");
            Finish();

            nav.primary = () => _at ?? _cards[0].El;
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
                if (e == _cards[0].El) _list.scrollOffset = Vector2.zero; // the link and the day over the first card show with it
                Hints(); // they say what this one's button does
            };
        }

        CardView Build(FunEntry e)
        {
            var el = SettingsScreen.Add(_list, "fun");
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
            if (!back) _at = null;
            Fill();
            Show(over, true, resort, "What's new");
        }

        /// <summary>every card as it stands now, and the hints that name the focused one's button</summary>
        public void Fill()
        {
            var now = Cards();
            for (int i = 0; i < _cards.Count; i++) Draw(_cards[i], now[i]);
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
            (what: "select", label: nav.focused == _flags ? "Open" : (nav.focused?.userData as CardView)?.Now.Button),
            (what: "back", label: "Back"),
        }.Where(h => !string.IsNullOrEmpty(h.label)).ToArray();
    }
}
