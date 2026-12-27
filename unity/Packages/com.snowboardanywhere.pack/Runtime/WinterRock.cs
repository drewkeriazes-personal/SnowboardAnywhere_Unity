using System;
using System.IO;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>meta.winterRock: the frame of <see cref="WinterRock"/>'s image, lower-left corner in pack metres</summary>
    public sealed class WinterRockMeta
    {
        /// <summary>cell size (m)</summary>
        [JsonProperty("res")] public double Res;
        [JsonProperty("minX")] public double MinX;
        [JsonProperty("minY")] public double MinY;
        /// <summary>image size in pixels</summary>
        [JsonProperty("w")] public int W;
        [JsonProperty("h")] public int H;
        [JsonProperty("file")] public string File;
    }

    /// <summary>
    /// The ground that stays dark in late winter round the resort, seen from satellites (MapPacker's docs/pack-format.md,
    /// Winter rock). Data, not colour: the bytes are linear shares and must never go through an sRGB decode.
    /// </summary>
    public sealed class WinterRock
    {
        public readonly WinterRockMeta Meta;
        /// <summary>two bytes a cell, north row first: the rock share (already multiplied by the known share), the known share</summary>
        readonly byte[] _cells;

        WinterRock(WinterRockMeta meta, byte[] cells) { Meta = meta; _cells = cells; }

        /// <summary>Reads and decodes the image, on any thread. Throws when the file or its frame is no good.</summary>
        public static WinterRock Load(string packDir, WinterRockMeta meta)
        {
            if (!(meta.Res > 0) || !double.IsFinite(meta.Res) || !double.IsFinite(meta.MinX) || !double.IsFinite(meta.MinY))
                throw new InvalidDataException($"cells of {meta.Res} m from {meta.MinX}, {meta.MinY}");
            byte[] rgba = Png.DecodeRgba(File.ReadAllBytes(Path.Combine(packDir, meta.File)), out int w, out int h);
            if (w != meta.W || h != meta.H) throw new InvalidDataException($"{meta.File} is {w} x {h}, meta says {meta.W} x {meta.H}");
            var cells = new byte[w * h * 2];
            for (int i = 0; i < w * h; i++)
            {
                byte known = rgba[i * 4 + 1];
                cells[i * 2] = Math.Min(rgba[i * 4], known);
                cells[i * 2 + 1] = known;
            }
            return new WinterRock(meta, cells);
        }

        /// <summary>
        /// The mean rock and known shares, 0..1, of the square of <paramref name="size"/> m whose south-west corner is pack
        /// (<paramref name="x"/>, <paramref name="y"/>). Ground outside the image is unknown.
        /// </summary>
        public void Average(double x, double y, double size, out double rock, out double known)
        {
            double span = size / Meta.Res, west = (x - Meta.MinX) / Meta.Res;
            double north = Meta.H - (y - Meta.MinY) / Meta.Res - span; // rows down from the image's top edge
            int lastCol = (int)Math.Min(Meta.W, Math.Ceiling(west + span)), lastRow = (int)Math.Min(Meta.H, Math.Ceiling(north + span));
            rock = known = 0;
            for (int row = (int)Math.Max(0, Math.Floor(north)); row < lastRow; row++)
            {
                double high = Math.Min(row + 1, north + span) - Math.Max(row, north);
                for (int col = (int)Math.Max(0, Math.Floor(west)); col < lastCol; col++)
                {
                    double share = high * (Math.Min(col + 1, west + span) - Math.Max(col, west));
                    int at = (row * Meta.W + col) * 2;
                    rock += share * _cells[at];
                    known += share * _cells[at + 1];
                }
            }
            rock /= 255 * span * span;
            known /= 255 * span * span;
        }
    }
}
