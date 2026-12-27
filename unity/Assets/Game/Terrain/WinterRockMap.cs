using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>Where the far mountains' rock comes from in a pack with a winter rock layer; a debug switch.</summary>
    public enum FarRock
    {
        /// <summary>the relief map's rule alone, as in a pack without the layer</summary>
        Steepness,
        /// <summary>the layer alone: ground it does not know draws no rock</summary>
        Winter,
        /// <summary>the layer, and steepness where it does not know</summary>
        Both,
    }

    /// <summary>
    /// The pack's winter rock on the cells of its <see cref="ReliefMap.Mid"/>, as what to add to that map's rock. Every value
    /// is a plain sum over ground, so filtering and mips keep the mix right, and 0 everywhere is a pack without the layer.
    /// </summary>
    public sealed class WinterRockMap
    {
        /// <summary>
        /// values in a cell: the layer's rock, its known share, the steepness rock where it knows, and the steepness rock
        /// anywhere inside it
        /// </summary>
        public const int Channels = 4;

        /// <summary>The relief map's cells, south row first, all multiplied by its known share as its own values are.</summary>
        public readonly float[] Cells;

        WinterRockMap(int cells) => Cells = new float[cells * Channels];

        /// <summary>
        /// What each value of a cell counts for: the rock is the relief map's plus Rock, Steep and Inside times theirs, and
        /// the cover levels' summer rock is multiplied by 1 + Known times the known share.
        /// </summary>
        public static (float Rock, float Known, float Steep, float Inside) Weights(FarRock from) => from switch
        {
            FarRock.Winter => (1, -1, 0, -1),
            FarRock.Both => (1, -1, -1, 0),
            _ => (0, 0, 0, 0),
        };

        /// <summary>the switch's word in any case; Both for none or one it does not know</summary>
        public static FarRock Parse(string word) =>
            Enum.TryParse(word, true, out FarRock from) && Enum.IsDefined(typeof(FarRock), from) ? from : FarRock.Both;

        /// <summary>
        /// Reads the layer and lays it on the pack's mid relief map, on any thread. Null, which draws steepness alone, without
        /// a map or a layer, and for a layer that can't be read, which <paramref name="warn"/> hears about.
        /// </summary>
        public static WinterRockMap Load(string packDir, WinterRockMeta meta, ReliefMap mid, Action<string> warn)
        {
            if (meta == null || mid == null) return null;
            try { return Bake(WinterRock.Load(packDir, meta), mid); }
            catch (Exception e) // an optional layer never costs the resort its mountains
            {
                warn($"winter rock left out, the far mountains go by steepness alone: {e.Message}");
                return null;
            }
        }

        static WinterRockMap Bake(WinterRock layer, ReliefMap mid)
        {
            var map = new WinterRockMap(mid.Width * mid.Height);
            var frame = layer.Meta;
            double maxX = frame.MinX + frame.W * frame.Res, maxY = frame.MinY + frame.H * frame.Res;
            for (int row = 0; row < mid.Height; row++)
                for (int col = 0; col < mid.Width; col++)
                {
                    int at = (row * mid.Width + col) * Channels;
                    // the relief map's rock carries its known share already; the layer's own shares do not
                    double steep = mid.Cells[at + 2], reliefKnown = mid.Cells[at + 3];
                    double x = mid.MinX + col * mid.Res, y = mid.MinY + row * mid.Res;
                    double midX = x + mid.Res / 2, midY = y + mid.Res / 2;
                    double inside = Math.Min(Math.Min(midX - frame.MinX, maxX - midX), Math.Min(midY - frame.MinY, maxY - midY));
                    if (inside <= 0 || reliefKnown == 0) continue;
                    double ease = Math.Min(1, inside / ReliefMap.EdgeM); // the layer ends without a line
                    layer.Average(x, y, mid.Res, out double rock, out double known);
                    map.Cells[at] = (float)(rock * ease * reliefKnown);
                    map.Cells[at + 1] = (float)(known * ease * reliefKnown);
                    // mixed per cell, not per height sample: off by a quarter at most, where shade and steepness split a cell
                    map.Cells[at + 2] = (float)(known * ease * steep);
                    map.Cells[at + 3] = (float)(ease * steep);
                }
            return map;
        }
    }
}
