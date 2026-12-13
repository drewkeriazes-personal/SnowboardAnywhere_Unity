using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The ring in the middle of the screen that fills while restart is held: gold clockwise from the top over a faint
    /// white ring, 46 px across with a 15 px hole. TS draws it with a CSS conic gradient under a radial mask (ui/hud.css
    /// #restart-ring); UI Toolkit has no conic gradient, so it is two Painter2D arcs. Port of game/src/ui/RestartRing.ts.
    /// </summary>
    public sealed class RestartRing
    {
        const float Size = 46, Hole = 15.5f;
        static readonly Color Fill = new Color32(0xff, 0xd1, 0x66, 0xff), Rest = new Color(1, 1, 1, 0.18f);

        public readonly VisualElement el = new VisualElement { name = "restart-ring", pickingMode = PickingMode.Ignore };
        float _fill = -1;

        public RestartRing()
        {
            var s = el.style;
            s.position = Position.Absolute;
            s.left = new Length(50, LengthUnit.Percent);
            s.top = new Length(50, LengthUnit.Percent);
            s.width = Size;
            s.height = Size;
            s.marginLeft = -Size / 2;
            s.marginTop = -Size / 2;
            el.generateVisualContent += Draw;
            Update(null);
        }

        /// <summary>the ring's fill: 0 to 1, or null hidden</summary>
        public float? Shown => _fill < 0 ? (float?)null : _fill;

        /// <summary>how far the hold has got, 0 to 1; null hides the ring</summary>
        public void Update(double? fill)
        {
            float f = fill.HasValue ? Mathf.Clamp01((float)fill.Value) : -1;
            if (f == _fill) return;
            _fill = f;
            el.style.display = f < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            el.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext ctx)
        {
            if (_fill < 0) return;
            var g = ctx.painter2D;
            var c = new Vector2(Size / 2, Size / 2);
            float r = (Size / 2 + Hole) / 2;
            g.lineWidth = Size / 2 - Hole;
            g.lineCap = LineCap.Butt;
            // Painter2D measures angles clockwise from +x on screen (y down); -90 is the top
            float end = -90 + 360 * _fill;
            if (_fill < 1) Arc(g, c, r, end, 270, Rest);
            if (_fill > 0) Arc(g, c, r, -90, end, Fill);
        }

        static void Arc(Painter2D g, Vector2 c, float r, float from, float to, Color color)
        {
            g.strokeColor = color;
            g.BeginPath();
            g.Arc(c, r, from, to);
            g.Stroke();
        }
    }
}
