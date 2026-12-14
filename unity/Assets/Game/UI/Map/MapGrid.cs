using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>The 2D map's base image grid: pack metres to pixels, row 0 north. Port of game/src/ui/ResortMap.ts's canvas size.</summary>
    public sealed class MapGrid
    {
        /// <summary>pixels on the image's long side</summary>
        public const int LongSide = 1024;

        public int Width { get; }
        public int Height { get; }
        /// <summary>metres per pixel</summary>
        public double Scale { get; }
        /// <summary>the pack x of column 0's left edge and the pack y of row 0's top edge</summary>
        public double MinX { get; }
        public double MaxY { get; }

        public MapGrid(int width, int height, double scale, double minX, double maxY)
        {
            Width = width; Height = height; Scale = scale; MinX = minX; MaxY = maxY;
        }

        /// <summary>the grid over a pack's bounds, <see cref="LongSide"/> pixels on the long side</summary>
        public static MapGrid Over(Box b)
        {
            double w = b.MaxX - b.MinX, h = b.MaxY - b.MinY;
            double scale = Math.Max(w, h) / LongSide;
            return new MapGrid((int)Math.Ceiling(w / scale), (int)Math.Ceiling(h / scale), scale, b.MinX, b.MaxY);
        }

        public (double x, double y) ToPixel(double x, double y) => ((x - MinX) / Scale, (MaxY - y) / Scale);
    }
}
