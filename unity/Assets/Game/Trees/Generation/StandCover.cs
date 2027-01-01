using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>The share of the ground under crowns round each place in a cell, from its trees' record crowns in bins (FEAT-303)</summary>
    sealed class StandCover
    {
        /// <summary>a bin's side (m); a place reads its own bin and the eight round it</summary>
        const double Bin = 8;

        readonly double minX, minY;
        readonly int side;
        readonly float[] area;

        public StandCover(TreeCell c)
        {
            (minX, minY) = (c.MinX, c.MinY);
            side = (int)Math.Ceiling(c.Size / Bin);
            area = new float[side * side];
            for (int i = 0; i < c.Count; i++)
            {
                int o = i * PackReader.RecordFloats, at = Of(c.Records[o + 1], minY) * side + Of(c.Records[o], minX);
                area[at] = (float)(area[at] + Math.PI * c.Crown[i] * c.Crown[i]);
            }
        }

        int Of(double v, double min) => (int)Math.Max(0, Math.Min(side - 1, Math.Floor((v - min) / Bin)));

        public double At(double x, double y)
        {
            int bx = Of(x, minX), by = Of(y, minY), bins = 0;
            double sum = 0;
            for (int q = Math.Max(0, by - 1); q <= Math.Min(side - 1, by + 1); q++)
                for (int j = Math.Max(0, bx - 1); j <= Math.Min(side - 1, bx + 1); j++, bins++) sum += area[q * side + j];
            return sum / (bins * Bin * Bin);
        }
    }
}
