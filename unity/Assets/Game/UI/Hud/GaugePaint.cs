using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the look the gauge round the speed and the balance meter share: the dark edge, the marks and their tones:
    /// green is good, amber near the limit, red what has failed or is about to</summary>
    static class GaugePaint
    {
        public static readonly Color Edging = new Color32(20, 24, 34, 242);
        public static readonly Color Good = Hex(0x22c55e), Caution = Hex(0xfbbf24), Failed = Hex(0xff4d4d);

        public static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        /// <summary>`c` let through, 0 all the way to 1 as it is</summary>
        public static Color Clear(Color c, float alpha) { c.a *= alpha; return c; }

        /// <summary>the point `deg` off straight up from `c` (+ clockwise) at radius `r`</summary>
        public static Vector2 On(Vector2 c, float deg, float r)
        {
            float a = deg * Mathf.Deg2Rad;
            return c + new Vector2(r * Mathf.Sin(a), -r * Mathf.Cos(a));
        }

        /// <summary>a stretch of the circle round `c`, in degrees off straight up</summary>
        public static void Arc(Painter2D g, Vector2 c, float r, float from, float to, Color color, float width, LineCap cap = LineCap.Butt)
        {
            Stroke(g, color, width, cap);
            g.Arc(c, r, from - 90, to - 90); // Painter2D's 0 is to the right, clockwise on screen
            g.Stroke();
        }

        public static void Disc(Painter2D g, Vector2 c, float r, Color color)
        {
            g.fillColor = color;
            g.BeginPath();
            g.Arc(c, r, 0, 360);
            g.Fill();
        }

        public static void Line(Painter2D g, Vector2 a, Vector2 b, Color color, float width, LineCap cap)
        {
            Stroke(g, color, width, cap);
            g.MoveTo(a);
            g.LineTo(b);
            g.Stroke();
        }

        /// <summary>a mark across the track, dark round its edge so it reads on snow and on the track</summary>
        public static void Tick(Painter2D g, Vector2 c, float at, float width, float from, float to, Color color, float alpha = 1)
        {
            Line(g, On(c, at, from), On(c, at, to), Clear(Edging, alpha), width + 4, LineCap.Butt);
            Line(g, On(c, at, from + 1), On(c, at, to - 1), Clear(color, alpha), width, LineCap.Butt);
        }

        /// <summary>a cross on `c`, turned by `deg`, its arms `arm` long</summary>
        public static void Cross(Painter2D g, Vector2 c, float deg, float arm, float width, Color color)
        {
            for (int under = 1; under >= 0; under--)
                for (int turn = -45; turn <= 45; turn += 90)
                {
                    float a = arm + 2 * under;
                    Line(g, On(c, deg + turn, a), On(c, deg + turn, -a), under == 1 ? Edging : color, width + 4 * under, LineCap.Butt);
                }
        }

        static void Stroke(Painter2D g, Color color, float width, LineCap cap)
        {
            g.lineCap = cap;
            g.strokeColor = color;
            g.lineWidth = width;
            g.BeginPath();
        }
    }
}
