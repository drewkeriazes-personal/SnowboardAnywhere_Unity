using System;
using System.IO;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>FEAT-330: meta.canopy</summary>
    public sealed class CanopyMeta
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
    /// FEAT-330: the canopy score, canopy.png at the pack root (TS game/src/pack/CanopyGrid.ts): greyscale, byte / 255 = how
    /// closed and tall the canopy is overhead, on Res m cells, lower-left corner MinX, MinY, row 0 north, sampled at the
    /// pixel centres. Every sample is 0 until it loads.
    /// </summary>
    public sealed class CanopyGrid
    {
        public readonly CanopyMeta Meta;
        /// <summary>minX, minY, maxX, maxY in pack metres</summary>
        public readonly double[] Rect;
        readonly string packDir;
        byte[] px;

        public CanopyGrid(string packDir, CanopyMeta meta)
        {
            this.packDir = packDir;
            Meta = meta;
            Rect = new[] { meta.MinX, meta.MinY, meta.MinX + meta.W * meta.Res, meta.MinY + meta.H * meta.Res };
        }

        public bool Loaded => px != null;
        /// <summary>a byte a cell, row 0 north; null before it loads</summary>
        public byte[] Pixels => px;

        public void Load()
        {
            int w = Meta.W, h = Meta.H;
            if (!(w > 0 && h > 0)) throw new InvalidDataException($"canopy: bad size {w} x {h}");
            byte[] rgba = Png.DecodeRgba(File.ReadAllBytes(Path.Combine(packDir, Meta.File)), out int iw, out int ih);
            if (iw != w || ih != h) throw new InvalidDataException($"canopy image is {iw} x {ih}, meta says {w} x {h}");
            var p = new byte[w * h];
            for (int i = 0; i < p.Length; i++) p[i] = rgba[i * 4];
            System.Threading.Volatile.Write(ref px, p); // release: the tree workers read it as soon as it is there
        }

        /// <summary>bilinear canopy score 0..1 at pack (x, y); 0 outside the grid or before it loads</summary>
        public double Sample(double x, double y)
        {
            var p = px;
            var r = Rect;
            if (p == null || x < r[0] || x > r[2] || y < r[1] || y > r[3]) return 0;
            int w = Meta.W, h = Meta.H;
            double fx = Math.Min(w - 1, Math.Max(0, (x - r[0]) / Meta.Res - 0.5));
            double fy = Math.Min(h - 1, Math.Max(0, (r[3] - y) / Meta.Res - 0.5));
            double x0d = Math.Floor(fx), y0d = Math.Floor(fy);
            int x0 = (int)x0d, y0 = (int)y0d;
            int x1 = Math.Min(w - 1, x0 + 1), y1 = Math.Min(h - 1, y0 + 1);
            double tx = fx - x0d, ty = fy - y0d;
            int a = p[y0 * w + x0], b = p[y0 * w + x1], c = p[y1 * w + x0], d = p[y1 * w + x1];
            double top = a + (b - a) * tx, bot = c + (d - c) * tx;
            return (top + (bot - top) * ty) / 255;
        }
    }
}
