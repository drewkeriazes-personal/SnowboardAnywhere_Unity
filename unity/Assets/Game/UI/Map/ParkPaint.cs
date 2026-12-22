using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// Paints a <see cref="ParkLayer"/> on the 2D map in Painter2D. Zoomed out, each park is the orange oval of the North
    /// American freestyle terrain sign; zoomed in, its ground is tinted, each jump is that oval with a chevron down its
    /// heading, each rail a dark bar and each box a wider grey one as long as it is, and each pipe a band as wide as it is.
    /// Every glyph keeps a minimum screen size so it reads at a glance. The letters on the ovals are labels
    /// (<see cref="ResortMap"/>), since Painter2D draws no text.
    /// </summary>
    static class ParkPaint
    {
        public static readonly Color Orange = MapRaster.Hex(0xf97316), Ink = MapRaster.Hex(0x111111);
        static readonly Color GroundTint = MapRaster.Hex(0xf97316, 0.16f), Edge = MapRaster.Hex(0xc2410c, 0.9f);
        static readonly Color Rail = MapRaster.Hex(0x1f2937), BoxFill = MapRaster.Hex(0xd1d5db);
        static readonly Color PipeEdge = MapRaster.Hex(0x1e3a8a), PipeFill = MapRaster.Hex(0xe0f2fe);

        /// <summary>a jump's oval and a park's badge, panel px across and high</summary>
        public static readonly Vector2 JumpOval = new Vector2(22, 14), Badge = new Vector2(28, 18);
        const float MinJibPx = 10, MinPipePx = 8;

        public static void Paint(Painter2D p, ParkLayer layer, Func<double, double, Vector2> toScreen, bool detail, double pxPerMetre)
        {
            if (!detail)
            {
                foreach (var s in layer.Spots) Oval(p, toScreen(s.BadgeX, s.BadgeY), Badge, Orange);
                return;
            }
            foreach (var s in layer.Spots) Ground(p, s.Outline, toScreen);
            foreach (var m in layer.Marks)
                if (m.Kind == ParkMarkKind.Pipe) Pipe(p, m, toScreen, pxPerMetre);
            foreach (var m in layer.Marks)
            {
                if (m.Kind == ParkMarkKind.Rail || m.Kind == ParkMarkKind.Box) Jib(p, m, toScreen);
                else if (m.Kind == ParkMarkKind.Jump) Jump(p, m, toScreen);
            }
        }

        /// <summary>the screen way down a heading (degrees clockwise from north) at x, y: the map may not be north up forever</summary>
        static Vector2 Down(double x, double y, double heading, Func<double, double, Vector2> toScreen)
        {
            double h = heading * Math.PI / 180;
            return (toScreen(x + Math.Sin(h), y + Math.Cos(h)) - toScreen(x, y)).normalized;
        }

        static void Ground(Painter2D p, double[][] ring, Func<double, double, Vector2> toScreen)
        {
            if (ring.Length < 3) return;
            p.BeginPath();
            p.MoveTo(toScreen(ring[0][0], ring[0][1]));
            for (int i = 1; i < ring.Length; i++) p.LineTo(toScreen(ring[i][0], ring[i][1]));
            p.ClosePath();
            p.fillColor = GroundTint; p.Fill();
            p.strokeColor = Edge; p.lineWidth = 1.5f; p.Stroke();
        }

        static void Pipe(Painter2D p, ParkMark m, Func<double, double, Vector2> toScreen, double pxPerMetre)
        {
            float w = Math.Max(MinPipePx, (float)(m.Width * pxPerMetre));
            Polyline(p, m.Line, toScreen, PipeEdge, w + 3);
            Polyline(p, m.Line, toScreen, PipeFill, w);
        }

        static void Polyline(Painter2D p, double[][] line, Func<double, double, Vector2> toScreen, Color c, float width)
        {
            p.BeginPath();
            p.MoveTo(toScreen(line[0][0], line[0][1]));
            for (int i = 1; i < line.Length; i++) p.LineTo(toScreen(line[i][0], line[i][1]));
            p.strokeColor = c; p.lineWidth = width; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            p.Stroke();
        }

        /// <summary>a rail or a box: a bar from its start down its heading, at least <see cref="MinJibPx"/> long about its middle</summary>
        static void Jib(Painter2D p, ParkMark m, Func<double, double, Vector2> toScreen)
        {
            Vector2 a = toScreen(m.X, m.Y), b = toScreen(m.EndX, m.EndY);
            if ((b - a).magnitude < MinJibPx)
            {
                Vector2 mid = (a + b) / 2, dir = Down(m.X, m.Y, m.Heading, toScreen) * (MinJibPx / 2);
                a = mid - dir; b = mid + dir;
            }
            if (m.Kind == ParkMarkKind.Box)
            {
                MapDraw.Line(p, a, b, Rail, 8);
                MapDraw.Line(p, a, b, BoxFill, 5);
            }
            else MapDraw.Line(p, a, b, Rail, 3);
        }

        /// <summary>a jump: a chevron pointing down its heading past the oval, then the oval on its point</summary>
        static void Jump(Painter2D p, ParkMark m, Func<double, double, Vector2> toScreen)
        {
            Vector2 c = toScreen(m.X, m.Y), d = Down(m.X, m.Y, m.Heading, toScreen), side = new Vector2(-d.y, d.x);
            Vector2 tip = c + d * 15, back = c + d * 6;
            p.BeginPath();
            p.MoveTo(back + side * 6); p.LineTo(tip); p.LineTo(back - side * 6); p.ClosePath();
            p.fillColor = Ink; p.Fill();
            Oval(p, c, JumpOval, Orange);
        }

        /// <summary>the sign's oval (a stadium) <paramref name="size"/> px about <paramref name="at"/>, outlined in white</summary>
        static void Oval(Painter2D p, Vector2 at, Vector2 size, Color fill)
        {
            float r = size.y / 2, half = Math.Max(0, size.x / 2 - r);
            p.BeginPath();
            p.Arc(at + new Vector2(-half, 0), r, Angle.Degrees(90), Angle.Degrees(270));
            p.Arc(at + new Vector2(half, 0), r, Angle.Degrees(270), Angle.Degrees(450));
            p.ClosePath();
            p.fillColor = fill; p.Fill();
            p.strokeColor = Color.white; p.lineWidth = 1.5f; p.Stroke();
        }
    }
}
