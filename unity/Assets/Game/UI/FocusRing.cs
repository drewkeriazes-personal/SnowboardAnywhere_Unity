using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>How a focused menu item shows its focus (TS theme.css's `.nav-focus` box-shadows).</summary>
    public enum FocusLook
    {
        /// <summary>a 3 px accent bar inside on the left, a 2 px gold ring outside and a wash from the left</summary>
        Bar,
        /// <summary>a 2 px gold ring outside and a wash from the top (a menu card)</summary>
        Card,
        /// <summary>a 3 px dark gap round the item, then a 2 px gold ring (a primary button)</summary>
        Gap,
    }

    /// <summary>
    /// The pad's focus look on the menus. TS draws it with box-shadows and a gradient, which USS has neither of, so each
    /// item gets a `.focus-ring` child laid outside its box with the gold border, holding a `.focus-in` that covers the
    /// item's box with the inner part (the bar or the dark gap) and the wash ramp. Theme.uss shows it on `.nav-focus`.
    /// Being absolute children, they never move the item's own layout; they take no clicks. An absolute child is placed
    /// from its parent's padding box, so the offsets add the item's border widths, kept current as its layout changes.
    /// </summary>
    public static class FocusRing
    {
        /// <summary>how far the ring's outer edge is outside the item, px (TS's box-shadow spread)</summary>
        const float RingSpread = 2, GapSpread = 5;

        static Texture2D washRight, washDown;

        public static void Add(VisualElement item, FocusLook look)
        {
            var ring = new VisualElement { pickingMode = PickingMode.Ignore };
            ring.AddToClassList("focus-ring");
            ring.AddToClassList(look == FocusLook.Gap ? "focus-gap" : look == FocusLook.Card ? "focus-card" : "focus-bar");
            float spread = look == FocusLook.Gap ? GapSpread : RingSpread;
            item.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                var st = item.resolvedStyle;
                ring.style.left = -(spread + st.borderLeftWidth);
                ring.style.top = -(spread + st.borderTopWidth);
                ring.style.right = -(spread + st.borderRightWidth);
                ring.style.bottom = -(spread + st.borderBottomWidth);
            });
            var inner = new VisualElement { pickingMode = PickingMode.Ignore };
            inner.AddToClassList("focus-in");
            if (look != FocusLook.Gap) inner.style.backgroundImage = Wash(look == FocusLook.Card);
            ring.Add(inner);
            // first, so an item's own children (a card's labels) draw over the wash
            item.Insert(0, ring);
            if (item is TextElement te) KeepTextSize(te);
        }

        /// <summary>
        /// A TextElement with a child loses its text measure, so a button sized by its own text (a corner link, "reset
        /// to resort start") would shrink to its padding and wrap at every letter. Its text's size comes back as a
        /// minimum. A text change repaints the element, so the repaint refits it, once per new text (hover and focus
        /// repaint too, and cost a string compare).
        /// </summary>
        static void KeepTextSize(TextElement te) => te.generateVisualContent += new TextFit(te).Repainted;

        sealed class TextFit
        {
            readonly TextElement te;
            readonly Action fit;
            string fitted;

            public TextFit(TextElement te) { this.te = te; fit = Fit; }

            public void Repainted(MeshGenerationContext _)
            {
                if (te.text != fitted) te.schedule.Execute(fit);
            }

            void Fit()
            {
                if (te.panel == null || te.text == fitted) return;
                fitted = te.text;
                if (string.IsNullOrEmpty(fitted)) return;
                var size = te.MeasureTextSize(fitted, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                var st = te.resolvedStyle;
                te.style.minWidth = Mathf.Ceil(size.x) + st.paddingLeft + st.paddingRight + st.borderLeftWidth + st.borderRightWidth;
                te.style.minHeight = Mathf.Ceil(size.y) + st.paddingTop + st.paddingBottom + st.borderTopWidth + st.borderBottomWidth;
            }
        }

        /// <summary>TS `linear-gradient(90deg or 180deg, var(--accent-wash), transparent)` as a 1-pixel ramp</summary>
        static Texture2D Wash(bool down)
        {
            var made = down ? washDown : washRight;
            if (made != null) return made;
            const int n = 64;
            var tex = new Texture2D(down ? 1 : n, down ? n : 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, name = down ? "focus-wash-down" : "focus-wash-right",
                hideFlags = HideFlags.HideAndDontSave, // shared by every menu for the app's life, never unloaded
            };
            var px = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                // the distance from the washed edge, 0..1 (a texture's row 0 is its bottom, so the top fades down)
                float d = ((down ? n - 1 - i : i) + 0.5f) / n;
                px[i] = new Color(1f, 209 / 255f, 102 / 255f, 0.16f * (1 - d)); // --accent-wash
            }
            tex.SetPixels32(px);
            tex.Apply();
            if (down) washDown = tex; else washRight = tex;
            return tex;
        }
    }
}
