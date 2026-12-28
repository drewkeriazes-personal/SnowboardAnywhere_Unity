using System;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>the cells of a grid that moves with the camera: a table of side x side slots that wraps, so a cell keeps its slot</summary>
    static class CellGrid
    {
        /// <summary>the cell of column (or row) i nearest the camera</summary>
        public static long Near(double at, int i, int side, double cell)
        {
            long low = (long)Math.Floor(at / cell) - side / 2;
            return low + ((i - low) % side + side) % side;
        }

        /// <summary>0..1, a cell's own</summary>
        public static float Hash(long i, long j)
        {
            uint h = unchecked((uint)(i * 73856093) ^ (uint)(j * 19349663));
            h = unchecked((h ^ (h >> 13)) * 1274126177u);
            return (h >> 8) / 16777216f;
        }
    }
}
