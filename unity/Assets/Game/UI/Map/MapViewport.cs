using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// The 2D map's view: the base image fitted to the panel with a margin, zoomed (0.5x to 8x) and centred on a pack point.
    /// Screen = origin + pixel * scale. Panel sizes and screen points are floats, as UI Toolkit gives them, and the maths
    /// keeps the float steps where the view did them. Port of game/src/ui/ResortMap.ts (fullRect, zoomAt, the pad drive).
    /// </summary>
    public sealed class MapViewport
    {
        public const double MinZoom = 0.5, MaxZoom = 8;

        public MapGrid Grid { get; }
        /// <summary>zoom over fit-to-panel</summary>
        public double Zoom { get; set; } = 1;
        /// <summary>the pack point at the panel's centre</summary>
        public double CenterX { get; set; }
        public double CenterY { get; set; }

        public MapViewport(MapGrid grid) { Grid = grid; }

        /// <summary>zoom 1, centred on the bounds' middle</summary>
        public void Reset(Box b)
        {
            Zoom = 1; CenterX = (b.MinX + b.MaxX) / 2; CenterY = (b.MinY + b.MaxY) / 2;
        }

        /// <summary>the screen origin of pixel (0, 0) and the screen px per image px, on a panel width x height</summary>
        public (double ox, double oy, double s) View(float width, float height)
        {
            double fit = Math.Min(width / Grid.Width, height / Grid.Height) * 0.96, s = fit * Zoom;
            var (bx, by) = Grid.ToPixel(CenterX, CenterY);
            return (width / 2 - bx * s, height / 2 - by * s, s);
        }

        public (double x, double y) ToScreen(double x, double y, float width, float height)
        {
            var (ox, oy, s) = View(width, height);
            var (bx, by) = Grid.ToPixel(x, y);
            return (ox + bx * s, oy + by * s);
        }

        /// <summary>the pack point under a screen point, or null off the image</summary>
        public double[] ToPack(float atX, float atY, float width, float height)
        {
            var (ox, oy, s) = View(width, height);
            double px = (atX - ox) / s, py = (atY - oy) / s;
            if (px < 0 || py < 0 || px >= Grid.Width || py >= Grid.Height) return null;
            return new[] { Grid.MinX + px * Grid.Scale, Grid.MaxY - py * Grid.Scale };
        }

        /// <summary>zoom by <paramref name="factor"/>, clamped, keeping the pack point under the screen point fixed</summary>
        public void ZoomAt(float atX, float atY, double factor, float width, float height)
        {
            var (ox, oy, s0) = View(width, height);
            double bx = (atX - ox) / s0, by = (atY - oy) / s0;
            double fit = s0 / Zoom;
            Zoom = Math.Min(MaxZoom, Math.Max(MinZoom, Zoom * factor));
            double s = fit * Zoom;
            double cbx = (width / 2 - (atX - bx * s)) / s, cby = (height / 2 - (atY - by * s)) / s;
            CenterX = Grid.MinX + cbx * Grid.Scale; CenterY = Grid.MaxY - cby * Grid.Scale;
        }

        /// <summary>a drag that began with the centre at (x0, y0) and has moved (dx, dy) screen px: the map follows the pointer</summary>
        public void Drag(double x0, double y0, float dx, float dy, float width, float height)
        {
            double s = View(width, height).s;
            CenterX = x0 - dx / s * Grid.Scale; CenterY = y0 + dy / s * Grid.Scale;
        }

        /// <summary>
        /// The pad's left stick moves the crosshair at 700 screen px a second (sy positive is down), and the centre stays on
        /// the image so Cross always has a spot under it (TS lets it run off, where Cross does nothing).
        /// </summary>
        public void PadMove(float sx, float sy, float dt, float width, float height)
        {
            double s = View(width, height).s, speed = 700 * dt;
            var g = Grid;
            CenterX = Math.Max(g.MinX, Math.Min(g.MinX + (g.Width - 0.5) * g.Scale, CenterX + sx * speed / s * g.Scale));
            CenterY = Math.Max(g.MaxY - (g.Height - 0.5) * g.Scale, Math.Min(g.MaxY, CenterY - sy * speed / s * g.Scale));
        }
    }
}
