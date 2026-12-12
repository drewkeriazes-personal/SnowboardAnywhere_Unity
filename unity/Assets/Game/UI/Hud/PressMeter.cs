using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The press balance meter, a short vertical arc with a needle drawn just above the rider's head while a nose or tail
    /// press is held. Up is the heading's front end (W, the stick up), down the back end (S). Colourblind safe: the sweet
    /// spot is green between two ticks, and the ends carry shapes as well as red: a cross at the loaded end (you slam)
    /// and a flat bar at the other (the board drops flat). It fades in and out with the press (Hud.uss); after a press
    /// ends the needle stays where it was lost while the meter fades. Port of game/src/ui/PressMeter.ts, drawn with
    /// Painter2D in the SVG's units times <see cref="Scale"/>.
    /// </summary>
    public sealed class PressMeter
    {
        /// <summary>the arc's centre and radius, and the needle's swing at full balance (deg), in the drawing's units</summary>
        const float CX = 8, CY = 50, R = 38, Swing = 50;
        const float W = 60, H = 100;
        /// <summary>pixels per drawing unit</summary>
        const float Scale = 1.7f;
        /// <summary>where the end glyphs sit, past the arc's ends (in balance units)</summary>
        const float EndAt = 1.27f;
        static readonly (float from, float to, Color color)[] Zones =
        {
            (-1, -0.7f, Hex(0xef4444)), (-0.7f, -0.3f, Hex(0xf59e0b)), (-0.3f, 0.3f, Hex(0x22c55e)),
            (0.3f, 0.7f, Hex(0xf59e0b)), (0.7f, 1, Hex(0xef4444)),
        };

        public readonly VisualElement el = new VisualElement { name = "press-meter", pickingMode = PickingMode.Ignore };
        /// <summary>the loaded end: +1 the top, -1 the bottom</summary>
        double _dir;
        /// <summary>the needle's balance as drawn, and each end's growth toward 1 as the needle nears it (top, bottom)</summary>
        float _needle;
        readonly float[] _near = new float[2];

        public PressMeter()
        {
            el.style.width = W * Scale;
            el.style.height = H * Scale;
            el.generateVisualContent += Draw;
        }

        /// <summary>shown, or still fading out (the HUD keeps placing it over the head until then)</summary>
        public bool Visible { get; private set; }
        /// <summary>the needle's angle on screen, degrees anticlockwise from pointing right</summary>
        public float NeedleDegrees => _needle * Swing;
        /// <summary>the cross (the end that slams) is at the top</summary>
        public bool CrossAtTop => _dir > 0;
        /// <summary>the glyph at the top (0) or bottom (1): its scale, 0.8 to 1.3 as the needle nears it</summary>
        float EndScale(int end) => 0.8f + 0.5f * _near[end];
        /// <summary>the meter's top left in the HUD</summary>
        public Vector2 Position => new Vector2(el.style.left.value.value, el.style.top.value.value);

        /// <summary>
        /// Show the meter while <paramref name="pressing"/>, the needle at <paramref name="balance"/> (-1 .. 1, + up) and the
        /// loaded end <paramref name="dir"/> (+1 top, -1 bottom), its bottom centre at <paramref name="at"/> in HUD pixels
        /// (null: where it was, the head is off the view); or let it fade.
        /// </summary>
        public void Update(bool pressing, double balance, double dir, Vector2? at)
        {
            if (pressing)
            {
                _dir = dir;
                _needle = (float)Math.Max(-1.1, Math.Min(1.1, balance));
                // the end the needle is heading for grows as it gets close
                _near[0] = Math.Max(0, _needle - 0.5f) / 0.5f;
                _near[1] = Math.Max(0, -_needle - 0.5f) / 0.5f;
                el.MarkDirtyRepaint();
            }
            if ((pressing || Visible) && at is Vector2 p)
            {
                el.style.left = Mathf.Round(p.x - (CX + 0.8f * R) * Scale);
                el.style.top = Mathf.Round(p.y - H * Scale);
            }
            if (pressing != Visible)
            {
                Visible = pressing;
                el.EnableInClassList("show", pressing);
            }
        }

        /// <summary>off at once (the ride is over)</summary>
        public void Hide() => Update(false, 0, 0, null);

        // ---------------------------------------------------------------- drawing

        /// <summary>a point on the arc at balance b and radius r, in pixels</summary>
        static Vector2 Pt(float b, float r)
        {
            float a = b * Swing * Mathf.Deg2Rad;
            return new Vector2(CX + r * Mathf.Cos(a), CY - r * Mathf.Sin(a)) * Scale;
        }

        void Draw(MeshGenerationContext ctx)
        {
            var g = ctx.painter2D;
            Arc(g, -1, 1, new Color(0, 0, 0, 0.6f), 14, LineCap.Round);
            foreach (var (from, to, color) in Zones) Arc(g, from, to, color, 9, LineCap.Butt);
            // the sweet spot's edges
            foreach (var b in new[] { -0.3f, 0.3f }) Line(g, Pt(b, R - 8), Pt(b, R + 8), Color.white, 2.5f, LineCap.Butt);
            for (int i = 0; i < 2; i++) End(g, i);
            Vector2 n0 = Pt(_needle, R - 20), n1 = Pt(_needle, R + 10);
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
            float s = EndScale(i), alpha = 0.55f + 0.45f * _near[i];
            Vector2 P(float x, float y) => c + new Vector2(x, y) * (s * Scale);
            float Wd(float w) => w * s;
            if (CrossAtTop == top)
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
        static void Arc(Painter2D g, float b0, float b1, Color color, float width, LineCap cap)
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
