using System.Collections.Generic;
using SnowboardAnywhere.Game.Packs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Picker
{
    /// <summary>
    /// FEAT-457 (U-74): TS ReleaseToast.ts ToastStack, the release toasts' view: a stack on the right over the menu and
    /// the ride. Its buttons never take the focus (not tab stops, not focusable), so the keys and a pad keep steering.
    /// A toast stays until closed or acted on; one the player closed comes back only as another kind.
    /// </summary>
    public sealed class ToastStack : IToastView
    {
        public readonly VisualElement el;
        readonly Dictionary<string, VisualElement> toasts = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, ToastKind> closed = new Dictionary<string, ToastKind>();

        public ToastStack()
        {
            el = new VisualElement { name = "release-toasts", pickingMode = PickingMode.Ignore };
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Picker"));
        }

        public void Put(ToastModel m)
        {
            if (closed.TryGetValue(m.id, out var k) && k == m.kind) return;
            closed.Remove(m.id);
            if (!toasts.TryGetValue(m.id, out var t)) { t = new VisualElement(); t.AddToClassList("rt"); el.Add(t); toasts[m.id] = t; }
            t.Clear();
            foreach (var kind in new[] { "failed", "blocked", "noChange" }) t.EnableInClassList(kind, m.kind.ToString() == kind);
            var text = new VisualElement();
            text.AddToClassList("rt-text");
            var title = new VisualElement();
            title.AddToClassList("rt-title-row");
            title.Add(Text("rt-title", m.title));
            if (m.preview) title.Add(Text("badge-preview", "PREVIEW"));
            text.Add(title);
            if (!string.IsNullOrEmpty(m.detail)) text.Add(Text("rt-detail", m.detail));
            if (m.linkHref != null) { var a = Button("rt-link", m.linkText, () => Application.OpenURL(m.linkHref)); text.Add(a); }
            t.Add(text);
            var go = m.action == null ? null : Button("rt-go", m.actionLabel.ToUpperInvariant(), () => { Drop(m.id); m.action(); });
            if (m.alt != null)
            {
                // two choices (Replace / Keep mine) go under the text, side by side
                var acts = new VisualElement();
                acts.AddToClassList("rt-acts");
                acts.Add(go);
                acts.Add(Button("rt-alt", m.altLabel.ToUpperInvariant(), () => { closed[m.id] = m.kind; Drop(m.id); m.alt(); }));
                text.Add(acts);
            }
            else if (go != null) t.Add(go);
            t.Add(Button("rt-x", "×", () => { closed[m.id] = m.kind; Drop(m.id); }));
        }

        public void Drop(string id)
        {
            if (toasts.Remove(id, out var t)) t.RemoveFromHierarchy();
        }

        static Label Text(string cls, string s)
        {
            var l = new Label(s);
            l.AddToClassList(cls);
            return l;
        }

        static Button Button(string cls, string s, System.Action click)
        {
            var b = new Button(click) { text = s, focusable = false };
            b.AddToClassList(cls);
            return b;
        }
    }
}
