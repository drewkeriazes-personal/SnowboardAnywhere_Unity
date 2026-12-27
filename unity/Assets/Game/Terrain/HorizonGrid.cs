using System;
using System.IO;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>One value per square cell over the resort and the mountains round it, in pack metres; row 0 is the south row.</summary>
    public sealed class HorizonGrid
    {
        public readonly double MinX, MinY, Res;
        public readonly int Width, Height;
        public readonly float[] Cells;
        /// <summary>a horizon's cells as the texture holds them, 0 level to 65535 straight up; null for heights</summary>
        public readonly ushort[] Texels;

        public HorizonGrid(double minX, double minY, double res, int width, int height, float[] cells, ushort[] texels = null)
        {
            MinX = minX; MinY = minY; Res = res; Width = width; Height = height; Cells = cells; Texels = texels;
        }

        /// <summary>the same ground's horizon, in radians, with its texels written into <paramref name="texels"/></summary>
        public HorizonGrid Horizon(float[] cells, ushort[] texels)
        {
            const float scale = (float)(65535 / (Math.PI / 2));
            for (int i = 0; i < cells.Length; i++) texels[i] = (ushort)(cells[i] * scale + 0.5f);
            return new HorizonGrid(MinX, MinY, Res, Width, Height, cells, texels);
        }

        /// <summary>
        /// The pack's ground, from its own copies of the tiles: the pack's sets hold only what was streamed, which the rider's
        /// height reads go by.
        /// </summary>
        public static HorizonGrid Read(PackReader pack)
        {
            HeightSet Whole(HeightSet set, string name)
            {
                if (set == null) return null;
                var copy = new HeightSet(Path.Combine(pack.Dir, name), set.Meta);
                copy.LoadAll();
                return copy;
            }
            return pack.Mid == null ? null : Ground(Whole(pack.Mid, "mid"), Whole(pack.Far, "far"));
        }

        /// <summary>
        /// The ground at half the mid set's detail, its holes filled from the far set; NaN where neither has data. Null without
        /// a mid set. The sets' tiles must be loaded.
        /// </summary>
        public static HorizonGrid Ground(HeightSet mid, HeightSet far)
        {
            if (mid == null) return null;
            var m = mid.Meta;
            double res = m.Res * 2;
            int width = m.TilesX * m.TileSize / 2, height = m.TilesY * m.TileSize / 2;
            var heights = new float[width * height];
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                {
                    // a cell's centre is the corner of four mid samples, so the bilinear height is their mean
                    double x = m.MinX + (col + 0.5) * res, y = m.MinY + (row + 0.5) * res, z = mid.Sample(x, y);
                    heights[row * width + col] = (float)(double.IsNaN(z) && far != null ? far.Sample(x, y) : z);
                }
            return new HorizonGrid(m.MinX, m.MinY, res, width, height, heights);
        }

        /// <summary>The value at (x, y), bilinear, as a clamped texture reads it: past the border, the border's own.</summary>
        public double Sample(double x, double y)
        {
            double fx = Math.Max(0, Math.Min(Width - 1, (x - MinX) / Res - 0.5));
            double fy = Math.Max(0, Math.Min(Height - 1, (y - MinY) / Res - 0.5));
            int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
            double ax = fx - x0, ay = fy - y0;
            double south = Cells[y0 * Width + x0] * (1 - ax) + Cells[y0 * Width + x1] * ax;
            double north = Cells[y1 * Width + x0] * (1 - ax) + Cells[y1 * Width + x1] * ax;
            return south * (1 - ay) + north * ay;
        }
    }
}
