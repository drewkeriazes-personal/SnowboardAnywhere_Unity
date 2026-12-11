using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The menus' stand-in for TS theme.css's two media queries: <c>narrow</c> on the UI root while the panel is at most
    /// 820 px wide, <c>short</c> while it is at most 480 px high, so the stylesheets reflow with <c>.narrow #menu ...</c>
    /// rules (USS has no <c>@media</c>). The sizes are panel px, after the display's DPI and Settings > UI scale, which TS
    /// measures before its <c>--ui-scale</c>: that way a large UI scale on a small window reflows instead of colliding.
    /// A window resize and a UI scale change both change the panel's size, so both re-run it.
    /// </summary>
    public static class Viewport
    {
        public const float NarrowWidth = 820, ShortHeight = 480;

        public static void Track(VisualElement root)
        {
            root.RegisterCallback<GeometryChangedEvent>(_ => Classify(root));
            Classify(root);
        }

        static void Classify(VisualElement root)
        {
            var r = root.layout;
            if (float.IsNaN(r.width) || float.IsNaN(r.height)) return;
            root.EnableInClassList("narrow", r.width <= NarrowWidth);
            root.EnableInClassList("short", r.height <= ShortHeight);
        }
    }
}
