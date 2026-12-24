using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// A panel down the left over the screen that opened it, the rider in view beside it: a title, what the sheet adds,
    /// and the hint bar. It takes the keys while it is up and gives them back to the screen under it.
    /// </summary>
    public abstract class SideSheet
    {
        public readonly VisualElement el = new VisualElement();
        public readonly NavScreen nav;
        public bool IsOpen => el.parent != null;

        protected readonly VisualElement panel;
        readonly VisualElement _hints;
        readonly Label _eyebrow, _title;

        protected SideSheet(string name)
        {
            el.name = name;
            el.AddToClassList("sheet");
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Sheet"));
            panel = SettingsScreen.Add(el, "panel");
            _eyebrow = SettingsScreen.Text(panel, "eyebrow", "");
            _title = SettingsScreen.Text(panel, "title", "");
            _hints = new VisualElement();
            _hints.AddToClassList("hintbar");
            nav = new NavScreen(panel) { onBack = Back, onInputKind = Hints };
        }

        /// <summary>the hint bar last, once the sheet has added its own</summary>
        protected void Finish() => panel.Add(_hints);

        protected abstract (string what, string label)[] HintList { get; }
        protected abstract void Back();

        protected void Hints() => MenuNav.Hints(_hints, HintList);

        /// <param name="over">the screen it lies over</param>
        /// <param name="covers">clicks beside the panel stop here; else they reach the screen (a drag turning the rider)</param>
        protected void Show(VisualElement over, bool covers, string eyebrow, string title)
        {
            _eyebrow.text = eyebrow.ToUpperInvariant();
            _title.text = title.ToUpperInvariant();
            el.pickingMode = covers ? PickingMode.Position : PickingMode.Ignore;
            over.parent.Insert(over.parent.IndexOf(over) + 1, el);
            MenuNav.Push(nav);
            Hints();
        }

        protected void Hide()
        {
            Type(null);
            nav.Focus(null);
            MenuNav.Pop(nav);
            el.RemoveFromHierarchy();
        }

        /// <summary>a text field takes the keys while it has the focus, so the menu's letters type</summary>
        protected static void Type(VisualElement e)
        {
            if (MenuNav.typing != null && MenuNav.typing != e)
            {
                MenuNav.typing.Blur();
                MenuNav.typing = null;
            }
            if (!(e is TextField f)) return;
            MenuNav.typing = f;
            f.Focus();
        }

        /// <summary>a text box the keyboard walks to and the pad walks past</summary>
        protected TextField Box(VisualElement parent, string name, int most)
        {
            var f = new TextField { name = name, maxLength = most };
            f.AddToClassList("box");
            f.AddToClassList("nav");
            f.AddToClassList(NavScreen.PadSkip);
            f.RegisterCallback<FocusInEvent>(_ => nav.Focus(f, false));
            parent.Add(f);
            return f;
        }

        protected static Button Act(VisualElement parent, string name, string text, Action click)
        {
            var b = SettingsScreen.Btn(parent, "act", text, click);
            b.name = name;
            b.AddToClassList("nav");
            return b;
        }

        internal static Color Colour(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;
    }
}
