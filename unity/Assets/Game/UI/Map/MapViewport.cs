using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// The 2D map's view: the base image fitted to the panel with a margin, zoomed (0.5x to 8x, deeper on a big resort:
    /// <see cref="MaxZoomFor"/>) and centred on a pack point.
    /// Screen = origin + pixel * scale. Panel sizes and screen points are floats, as UI Toolkit gives them, and the maths
    /// keeps the float steps where the view did them. Port of game/src/ui/ResortMap.ts (fullRect, zoomAt, the pad drive).
    /// </summary>
    public sealed class MapViewport
    {
        public const double MinZoom = 0.5, MaxZoom = 8;
        /// <summary>a big resort zooms past <see cref="MaxZoom"/> until a metre is this many screen px, so a park's features part</summary>
        public const double DeepPxPerMetre = 2;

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
            double s = Fit(width, height) * Zoom;
            var (bx, by) = Grid.ToPixel(CenterX, CenterY);
            return (width / 2 - bx * s, height / 2 - by * s, s);
        }

        /// <summary>the deepest zoom on a width x height panel: 8x, or deeper where a metre is still under 2 px there</summary>
        public double MaxZoomFor(float width, float height) => Math.Max(MaxZoom, DeepPxPerMetre * Grid.Scale / Fit(width, height));

        /// <summary>screen px per image px at zoom 1: the image fitted to the panel, less 4%</summary>
        double Fit(float width, float height) => Math.Min(width / Grid.Width, height / Grid.Height) * 0.96;

        /// <summary>screen px per pack metre at the current zoom</summary>
        public double PxPerMetre(float width, float height) => View(width, height).s / Grid.Scale;

        /// <summary>
        /// Centre on the box and zoom so it fills the panel less a 10% margin, clamped as <see cref="ZoomAt"/> clamps, the
        /// centre kept on the image as <see cref="PadMove"/> keeps it.
        /// </summary>
        public void Frame(Box b, float width, float height)
        {
            double w = Math.Max(b.MaxX - b.MinX, 1e-9), h = Math.Max(b.MaxY - b.MinY, 1e-9);
            double pxPerMetre = Math.Min(width / w, height / h) * 0.9;
            Zoom = Clamp(pxPerMetre * Grid.Scale / Fit(width, height), width, height);
            CenterX = (b.MinX + b.MaxX) / 2; CenterY = (b.MinY + b.MaxY) / 2;
            KeepCentreOnImage();
        }

        double Clamp(double zoom, float width, float height) => Math.Min(MaxZoomFor(width, height), Math.Max(MinZoom, zoom));

        void KeepCentreOnImage()
        {
            var g = Grid;
            CenterX = Math.Max(g.MinX, Math.Min(g.MinX + (g.Width - 0.5) * g.Scale, CenterX));
            CenterY = Math.Max(g.MaxY - (g.Height - 0.5) * g.Scale, Math.Min(g.MaxY, CenterY));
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
            Zoom = Clamp(Zoom * factor, width, height);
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
            CenterX += sx * speed / s * Grid.Scale;
            CenterY -= sy * speed / s * Grid.Scale;
            KeepCentreOnImage();
        }
    }
}
