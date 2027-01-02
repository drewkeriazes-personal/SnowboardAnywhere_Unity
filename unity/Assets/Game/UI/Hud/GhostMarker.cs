using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What the HUD draws for the time trial ghost: the race (null: none), the point over its head and its style's
    /// colour.
    /// </summary>
    public struct GhostHud
    {
        public GhostRace Race;
        public Vector3 Head;
        public Color Color;
    }

    /// <summary>
    /// The marker over the time trial ghost: a small downward triangle in the ghost's colour with the distance gap and
    /// its speed, pinned to the screen's edge (pointing at it) while the ghost is off screen or behind you, and a flash
    /// when one of you passes the other.
    /// </summary>
    public sealed class GhostMarker
    {
        /// <summary>the flash's length (s) and how much it grows the marker at its start</summary>
        const float FlashTime = 0.5f, FlashGrow = 0.6f;

        public readonly VisualElement el = new VisualElement { name = "ghost-marker", pickingMode = PickingMode.Ignore };
        readonly VisualElement _tri = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly Label _text = new Label { pickingMode = PickingMode.Ignore };
        Color _color = Color.white;
        float _flash;

        public GhostMarker()
        {
            _tri.AddToClassList("tri");
            _tri.generateVisualContent += Draw;
            el.Add(_text);
            el.Add(_tri);
            el.style.display = DisplayStyle.None;
        }

        public bool Shown => el.style.display == DisplayStyle.Flex;
        /// <summary>the marker sits at the screen's edge</summary>
        public bool Pinned { get; private set; }
        /// <summary>where it is now (panel px, the triangle's tip)</summary>
        public Vector2 At { get; private set; }
        public string Text => _text.text;
        public bool Flashing => _flash > 0;

        /// <summary>this frame's marker for <paramref name="ghost"/> (a null race hides it)</summary>
        public void Update(double dt, GhostHud ghost, bool metric, Camera cam, Vector2 size)
        {
            var race = ghost.Race;
            bool on = race != null && race.Live && cam != null;
            el.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) { _flash = 0; return; }
            if (race.Pass != GhostPass.None) _flash = FlashTime;
            else if (_flash > 0) _flash = Mathf.Max(0, _flash - (float)dt);
            var v = LensView.Viewport(cam, ghost.Head);
            float angle = 0;
            Pinned = !EdgePin.OnScreen(v);
            At = Pinned ? EdgePin.Pin(v, size, out angle) : new Vector2(v.x * size.x, (1 - v.y) * size.y);
            el.style.left = At.x;
            el.style.top = At.y;
            // the triangle points down at the ghost over its head; pinned, it points out toward it
            _tri.style.rotate = new Rotate(Angle.Radians(Pinned ? angle + Mathf.PI : 0));
            float k = _flash / FlashTime;
            el.style.scale = new Scale(Vector2.one * (1 + FlashGrow * k));
            var c = Color.Lerp(ghost.Color, Color.white, k);
            if (c != _color) { _color = c; _tri.MarkDirtyRepaint(); }
            _text.text = HudText.GhostMarker(race, metric);
        }

        void Draw(MeshGenerationContext ctx)
        {
            var r = ctx.visualElement.contentRect;
            var g = ctx.painter2D;
            g.fillColor = _color;
            g.strokeColor = new Color(0.05f, 0.07f, 0.1f, 0.85f);
            g.lineWidth = 1.5f;
            g.lineJoin = LineJoin.Round;
            g.BeginPath();
            g.MoveTo(new Vector2(0, 0)); g.LineTo(new Vector2(r.width, 0)); g.LineTo(new Vector2(r.width / 2, r.height)); g.ClosePath();
            g.Fill();
            g.Stroke();
        }
    }
}
