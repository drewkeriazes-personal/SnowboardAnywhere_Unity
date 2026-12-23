using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The press balance meter, a short vertical arc with a needle drawn just above the rider's head while a nose or tail
    /// press is held. Up is the heading's front end (W, the stick up), down the back end (S). Colourblind safe: the sweet
    /// spot is green between two ticks, and the ends carry shapes as well as red: a cross at the loaded end (you slam)
    /// and a flat bar at the other (the board drops flat). It fades in and out with the press (Hud.uss); after a press
    /// ends the needle stays where it was lost while the meter fades. What it shows is <see cref="PressMeterState"/>; this
    /// places and paints it. Lying flat it is a rail's balance: up is then right, and both ends are bars. A press held on the
    /// rail narrows the green, and in a slide the loaded end's side carries the cross.
    /// Port of game/src/ui/PressMeter.ts, drawn with Painter2D in the SVG's units times <see cref="Scale"/>.
    /// </summary>
    public sealed class PressMeter
    {
        /// <summary>the arc's centre and radius, and the needle's swing at full balance (deg), in the drawing's units</summary>
        const float CX = 8, CY = 50, R = 38, Swing = 50;
        /// <summary>the drawing's width and height upright; lying flat they swap</summary>
        const float W = 60, H = 100;
        /// <summary>pixels per drawing unit</summary>
        const float Scale = 1.7f;
        /// <summary>where the end glyphs sit, past the arc's ends (in balance units)</summary>
        const float EndAt = 1.27f;
        static readonly Color Red = Hex(0xef4444), Amber = Hex(0xf59e0b), GreenZone = Hex(0x22c55e);

        public readonly VisualElement el = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly PressMeterState _state = new PressMeterState();
        readonly bool _flat;

        public PressMeter(string name = "press-meter", bool flat = false)
        {
            el.name = name;
            el.AddToClassList("balance-meter");
            _flat = flat;
            el.style.width = (flat ? H : W) * Scale;
            el.style.height = Height;
            el.generateVisualContent += Draw;
        }

        /// <summary>shown, or still fading out (the HUD keeps placing it over the head until then)</summary>
        public bool Visible => _state.Visible;
        /// <summary>the meter's height in the HUD (px)</summary>
        public float Height => (_flat ? W : H) * Scale;
        /// <summary>an end's growth as the needle nears it, the top (0) or bottom (1)</summary>
        float Near(int end) => (float)_state.Near(end);
        /// <summary>the glyph at the top (0) or bottom (1): its scale, 0.8 to 1.3 as the needle nears it</summary>
        float EndScale(int end) => 0.8f + 0.5f * Near(end);
        /// <summary>the meter's top left in the HUD</summary>
        public Vector2 Position => new Vector2(el.style.left.value.value, el.style.top.value.value);

        /// <summary>
        /// Show the meter while <paramref name="pressing"/>, the needle at <paramref name="balance"/> (-1 .. 1, + up) and the
        /// loaded end <paramref name="dir"/> (+1 top, -1 bottom), its bottom centre at <paramref name="at"/> in HUD pixels
        /// (null: where it was, the head is off the view), the green narrower for a <paramref name="haste"/> over 1; or let it
        /// fade.
        /// </summary>
        public void Update(bool pressing, double balance, double dir, Vector2? at, double haste = 1)
        {
            bool wasVisible = _state.Visible;
            _state.Update(pressing, balance, dir, haste);
            if (pressing) el.MarkDirtyRepaint();
            if ((pressing || wasVisible) && at is Vector2 p)
            {
                el.style.left = Mathf.Round(p.x - (_flat ? CY : CX + 0.8f * R) * Scale);
                el.style.top = Mathf.Round(p.y - Height);
            }
            if (pressing != wasVisible) el.EnableInClassList("show", pressing);
        }

        /// <summary>off at once (the ride is over)</summary>
        public void Hide() => Update(false, 0, 0, null);

        // ---------------------------------------------------------------- drawing

        /// <summary>a point on the arc at balance b and radius r, in pixels</summary>
        Vector2 Pt(float b, float r)
        {
            float a = b * Swing * Mathf.Deg2Rad, out_ = CX + r * Mathf.Cos(a), up = r * Mathf.Sin(a);
            return (_flat ? new Vector2(CY + up, W - out_) : new Vector2(out_, CY - up)) * Scale;
        }

        void Draw(MeshGenerationContext ctx)
        {
            var g = ctx.painter2D;
            Arc(g, -1, 1, new Color(0, 0, 0, 0.6f), 14, LineCap.Round);
            float green = (float)_state.Green, amber = (float)PressMeterState.AmberTo;
            Arc(g, -1, -amber, Red, 9, LineCap.Butt);
            Arc(g, -amber, -green, Amber, 9, LineCap.Butt);
            Arc(g, -green, green, GreenZone, 9, LineCap.Butt);
            Arc(g, green, amber, Amber, 9, LineCap.Butt);
            Arc(g, amber, 1, Red, 9, LineCap.Butt);
            // the sweet spot's edges
            foreach (var b in new[] { -green, green }) Line(g, Pt(b, R - 8), Pt(b, R + 8), Color.white, 2.5f, LineCap.Butt);
            for (int i = 0; i < 2; i++) End(g, i);
            float needle = (float)_state.Needle;
            Vector2 n0 = Pt(needle, R - 20), n1 = Pt(needle, R + 10);
            Line(g, n0, n1, new Color(0, 0, 0, 0.85f), 7, LineCap.Round);
            Line(g, n0, n1, Color.white, 4, LineCap.Round);
            g.fillColor = Color.white;
            g.strokeColor = new Color(0, 0, 0, 0.85f);
            g.lineWidth = 2 * Scale;
            g.BeginPath();
            g.Arc(n1, 4.5f * Scale, 0, 360);
            g.Fill();
            g.Stroke();
        }

        /// <summary>the top (0) or bottom (1) glyph: a cross at the loaded end, a flat bar at the other</summary>
        void End(Painter2D g, int i)
        {
            bool top = i == 0;
            var c = Pt(top ? EndAt : -EndAt, R);
            float s = EndScale(i), alpha = 0.55f + 0.45f * Near(i);
            Vector2 P(float x, float y) => c + new Vector2(x, y) * (s * Scale);
            float Wd(float w) => w * s;
            if (_state.Cross(i))
            {
                foreach (var (w, col) in new[] { (5f, new Color(0, 0, 0, 0.7f)), (2.6f, Hex(0xef4444)) })
                {
                    Line(g, P(-5, -5), P(5, 5), Fade(col, alpha), Wd(w), LineCap.Round);
                    Line(g, P(5, -5), P(-5, 5), Fade(col, alpha), Wd(w), LineCap.Round);
                }
            }
            else
            {
                Line(g, P(-6, 0), P(6, 0), Fade(new Color(0, 0, 0, 0.7f), alpha), Wd(6), LineCap.Round);
                Line(g, P(-6, 0), P(6, 0), Fade(Hex(0xe5e7eb), alpha), Wd(3), LineCap.Round);
            }
        }

        /// <summary>the arc from balance b0 to b1 at radius R, as a polyline fine enough to read as a curve</summary>
        void Arc(Painter2D g, float b0, float b1, Color color, float width, LineCap cap)
        {
            const int Steps = 24;
            Begin(g, color, width, cap);
            g.MoveTo(Pt(b0, R));
            for (int k = 1; k <= Steps; k++) g.LineTo(Pt(b0 + (b1 - b0) * k / Steps, R));
            g.Stroke();
        }

        static void Line(Painter2D g, Vector2 a, Vector2 b, Color color, float width, LineCap cap)
        {
            Begin(g, color, width, cap);
            g.MoveTo(a);
            g.LineTo(b);
            g.Stroke();
        }

        static void Begin(Painter2D g, Color color, float width, LineCap cap)
        {
            g.strokeColor = color;
            g.lineWidth = width * Scale;
            g.lineCap = cap;
            g.lineJoin = LineJoin.Round;
            g.BeginPath();
        }

        static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
