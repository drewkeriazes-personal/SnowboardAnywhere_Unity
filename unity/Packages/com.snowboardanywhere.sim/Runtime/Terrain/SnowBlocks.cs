using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Values a metre apart over the few places that have any, in blocks of <see cref="Side"/> m, straight between them. A block
    /// carries its far edges too, so a read takes one block.
    /// </summary>
    internal sealed class SnowBlocks
    {
        public const int Side = 32, Row = Side + 1;
        /// <summary>where the value 0, 0 lies (pack metres)</summary>
        public readonly double X0, Y0;
        readonly Dictionary<(int, int), float[]> _blocks = new Dictionary<(int, int), float[]>();
        /// <summary>works out a block that is not there yet; null: it reads as 0</summary>
        readonly Func<int, int, float[]> _make;

        public SnowBlocks(double x0, double y0, Func<int, int, float[]> make = null) { X0 = x0; Y0 = y0; _make = make; }

        public void Add(int bx, int by, float[] block) => _blocks.Add((bx, by), block);

        /// <summary>the block that holds a coordinate `at` m from the first value</summary>
        public static int Of(double at) => (int)Math.Floor(at / Side);

        public float[] Block(int bx, int by)
        {
            if (!_blocks.TryGetValue((bx, by), out var b) && _make != null) _blocks[(bx, by)] = b = _make(bx, by);
            return b;
        }

        public double At(double x, double y)
        {
            double fx = x - X0, fy = y - Y0;
            int bx = Of(fx), by = Of(fy);
            var b = Block(bx, by);
            if (b == null) return 0;
            fx -= bx * Side; fy -= by * Side;
            int i = Math.Min((int)fx, Side - 1), j = Math.Min((int)fy, Side - 1), k = j * Row + i;
            fx -= i; fy -= j;
            double south = b[k] + (b[k + 1] - b[k]) * fx, north = b[k + Row] + (b[k + Row + 1] - b[k + Row]) * fx;
            return south + (north - south) * fy;
        }
    }
}
