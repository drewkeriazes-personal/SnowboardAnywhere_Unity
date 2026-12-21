using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The eye camera's Shift+P with -debug: asks for the menu shot's name and labels, then hands them on. Port of TS
    /// ui/MenuShotForm.ts. A pop over the view whose fields take the keys while focused (MenuNav.typing), so typing reaches
    /// no eye camera keys; Enter in a field or Use as menu shot saves, Esc or Cancel closes. TS's Keep as a candidate is not
    /// ported (docs/port-decisions.md).
    /// </summary>
    public sealed class MenuShotForm
    {
        public readonly VisualElement el;
        public readonly NavScreen nav;
        readonly TextField _id, _place, _region;
        readonly Button _use;
        /// <summary>the name, place and region typed; false keeps the form open on the name (nothing left of it)</summary>
        Func<string, string, string, bool> _save;

        public bool IsOpen => el.style.display == DisplayStyle.Flex;

        public MenuShotForm()
        {
            el = new VisualElement { name = "menu-shot-form" };
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/MenuShot"));
            el.style.display = DisplayStyle.None;
            el.Add(new Label("Use this view as the main menu shot") { name = "title" });
            _id = Field("Name", "lower-case-with-dashes");
            _place = Field("Place", "the big title, e.g. Back Bowls");
            _region = Field("Region", "the line above it, e.g. Vail · Colorado");
            el.Add(new Label("Use as menu shot replaces the resort's shot and the riders made for the old one. "
                + "Enter uses it, Esc cancels.") { name = "note" });
            var buttons = new VisualElement { name = "buttons" };
            buttons.Add(Act("Cancel", Close));
            buttons.Add(_use = Act("Use as menu shot", Use));
            _use.AddToClassList("primary");
            el.Add(buttons);
            nav = new NavScreen(el)
            {
                primary = () => _id,
                onBack = Close,
                // Enter in a field uses the shot (TS: the form's submit)
                onIntent = (i, down) =>
                {
                    if (!down || i != Intent.select || !(nav.focused is TextField)) return false;
                    Use();
                    return true;
                },
                onFocus = FocusField,
            };
        }

        /// <summary>open with these defaults; <paramref name="save"/> gets what is typed when the shot is used</summary>
        public void Open(string id, string place, string region, Func<string, string, string, bool> save)
        {
            if (IsOpen) return;
            _save = save;
            _id.SetValueWithoutNotify(id ?? "");
            _place.SetValueWithoutNotify(place ?? "");
            _region.SetValueWithoutNotify(region ?? "");
            el.style.display = DisplayStyle.Flex;
            MenuNav.Push(nav);
        }

        public void Close()
        {
            if (!IsOpen) return;
            el.style.display = DisplayStyle.None;
            MenuNav.Pop(nav);
            FocusField(null);
        }

        void Use()
        {
            if (!IsOpen) return;
            if (!_save(_id.value, _place.value, _region.value))
            {
                nav.Focus(_id);
                return;
            }
            Close();
        }

        void FocusField(VisualElement e)
        {
            if (MenuNav.typing != null && MenuNav.typing != e) { MenuNav.typing.Blur(); MenuNav.typing = null; }
            if (e is TextField f) { MenuNav.typing = f; f.Focus(); }
        }

        TextField Field(string label, string hint)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            row.Add(new Label(label));
            var f = new TextField { maxLength = 200 };
            f.textEdition.placeholder = hint;
            f.AddToClassList("nav");
            row.Add(f);
            el.Add(row);
            return f;
        }

        static Button Act(string text, Action click)
        {
            var b = new Button(click) { text = text, focusable = false };
            b.AddToClassList("nav");
            return b;
        }
    }
}
