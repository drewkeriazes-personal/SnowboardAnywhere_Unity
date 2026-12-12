using System;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The speed lines over the ride (TS .speed-lines canvas), drawn with Painter2D from <see cref="SpeedLines"/>: each
    /// streak a white core over a thin dark edge. The element covers the HUD and is redrawn only while lines show.
    /// </summary>
    public sealed class SpeedLinesView
    {
        static readonly Color Edge = new Color32(40, 52, 70, 255), Core = Color.white;

        public readonly VisualElement el = new VisualElement { name = "speed-lines", pickingMode = PickingMode.Ignore };
        public readonly SpeedLines lines = new SpeedLines(Rng.freshSeed());
        bool _shown;

        public SpeedLinesView()
        {
            el.style.position = Position.Absolute;
            el.style.left = 0; el.style.top = 0; el.style.right = 0; el.style.bottom = 0;
            el.generateVisualContent += Draw;
        }

        /// <summary><paramref name="speed"/> in m/s; <paramref name="active"/> false hides them</summary>
        public void Frame(double speed, double dt, bool active)
        {
            lines.Update(speed, dt, active);
            bool on = lines.Strength > 0;
            if (on || _shown) el.MarkDirtyRepaint();
            _shown = on;
        }

        public void Hide() => Frame(0, 0, false);

        void Draw(MeshGenerationContext mgc)
        {
            if (lines.Strength <= 0) return;
            var size = el.contentRect.size;
            float cx = size.x / 2, cy = size.y / 2;
            double radius = Math.Sqrt(cx * cx + cy * cy);
            var p = mgc.painter2D;
            p.lineCap = LineCap.Round;
            for (int i = 0; i < SpeedLines.Count; i++)
            {
                var s = lines.StrokeOf(i, radius);
                if (s.Alpha <= 0) continue;
                var a = new Vector2(cx + (float)(s.Cos * s.R0), cy + (float)(s.Sin * s.R0));
                var b = new Vector2(cx + (float)(s.Cos * s.R1), cy + (float)(s.Sin * s.R1));
                Stroke(p, a, b, Edge, (float)(SpeedLines.EdgeAlpha * s.Alpha), (float)(s.Width + SpeedLines.EdgeWidth));
                Stroke(p, a, b, Core, (float)s.Alpha, (float)s.Width);
            }
        }

        static void Stroke(Painter2D p, Vector2 a, Vector2 b, Color c, float alpha, float width)
        {
            c.a = alpha;
            p.strokeColor = c;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }
    }
}
