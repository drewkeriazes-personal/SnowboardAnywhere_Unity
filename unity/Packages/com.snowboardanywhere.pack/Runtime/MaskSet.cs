using System;
using System.Collections.Generic;
using System.IO;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// A mask tile set (TS game/src/pack/MaskSet.ts): the surface class mask (R rock, G scree, B groomed, A canopy, RGBA
    /// bytes exactly as stored), and the sets on the same grid: single-channel ao, dir, moguls and afternoonBumps (one byte per
    /// pixel, the first channel) and RGB traffic. Values read 0..1 (byte / 255); zeros where the tile is not loaded.
    /// </summary>
    public sealed class MaskSet
    {
        public readonly GridMeta Meta;
        public readonly double Size;
        /// <summary>one byte per pixel (ao, dir, moguls, afternoonBumps); else four (mask, traffic)</summary>
        public readonly bool Single;
        /// <summary>the tile folder, &lt;pack&gt;/&lt;set&gt;</summary>
        public readonly string Dir;
        readonly Dictionary<int, byte[]> tiles = new Dictionary<int, byte[]>();

        public MaskSet(string dir, GridMeta meta, bool single)
        {
            Dir = dir;
            Meta = meta;
            Single = single;
            Size = meta.Res * meta.TileSize;
        }

        static int Key(int tx, int ty) => ty * 4096 + tx;

        public bool Contains(double x, double y) =>
            x >= Meta.MinX && x < Meta.MinX + Meta.TilesX * Size && y >= Meta.MinY && y < Meta.MinY + Meta.TilesY * Size;

        /// <summary>RGBA bytes, or the first channel only for a single-channel set. Pure, any thread.</summary>
        public static byte[] Decode(byte[] png, int n, bool single)
        {
            byte[] px = Png.DecodeRgba(png, out int w, out int h);
            if (w != n || h != n) throw new InvalidDataException($"mask tile is {w} x {h}, the set says {n}");
            if (!single) return px;
            var o = new byte[n * n];
            for (int i = 0; i < o.Length; i++) o[i] = px[i * 4];
            return o;
        }

        public void SetTile(int tx, int ty, byte[] data)
        {
            if (data == null) tiles.Remove(Key(tx, ty)); else tiles[Key(tx, ty)] = data;
        }

        public bool LoadTile(int tx, int ty)
        {
            string p = Path.Combine(Dir, $"{tx}_{ty}.png");
            if (!File.Exists(p)) return false;
            SetTile(tx, ty, Decode(File.ReadAllBytes(p), Meta.TileSize, Single));
            return true;
        }

        public void LoadAll()
        {
            for (int ty = 0; ty < Meta.TilesY; ty++)
                for (int tx = 0; tx < Meta.TilesX; tx++) LoadTile(tx, ty);
        }

        /// <summary>True when the tile under (x, y) is loaded.</summary>
        public bool Has(double x, double y)
        {
            int n = Meta.TileSize;
            int tx = (int)Math.Floor((x - Meta.MinX) / Meta.Res / n), ty = (int)Math.Floor((y - Meta.MinY) / Meta.Res / n);
            return tiles.ContainsKey(Key(tx, ty));
        }

        /// <summary>out = the cell's channels 0..1 (a single-channel set fills out[0] only); zeros when not loaded</summary>
        public double[] Sample(double x, double y, double[] o)
        {
            o[0] = o[1] = o[2] = o[3] = 0;
            double fx = (x - Meta.MinX) / Meta.Res, fy = (y - Meta.MinY) / Meta.Res;
            int n = Meta.TileSize;
            int tx = (int)Math.Floor(fx / n), ty = (int)Math.Floor(fy / n);
            if (!tiles.TryGetValue(Key(tx, ty), out var t)) return o;
            int col = Math.Min(n - 1, Math.Max(0, (int)Math.Floor(fx - tx * n)));
            int rowFromSouth = Math.Min(n - 1, Math.Max(0, (int)Math.Floor(fy - ty * n)));
            int p = (n - 1 - rowFromSouth) * n + col;
            if (Single) { o[0] = t[p] / 255.0; return o; }
            int i = p * 4;
            o[0] = t[i] / 255.0; o[1] = t[i + 1] / 255.0; o[2] = t[i + 2] / 255.0; o[3] = t[i + 3] / 255.0;
            return o;
        }

        [ThreadStatic] static double[] corner; // per thread: the terrain's workers read the moguls set while the sim does (U-43)

        /// <summary>Bilinear Sample between the four nearest cell centres (across tile edges); safe off the main thread</summary>
        public double[] SampleBilinear(double x, double y, double[] o)
        {
            corner ??= new double[4];
            double fx = (x - Meta.MinX) / Meta.Res - 0.5, fy = (y - Meta.MinY) / Meta.Res - 0.5;
            double x0 = Math.Floor(fx), y0 = Math.Floor(fy);
            double tx = fx - x0, ty = fy - y0;
            o[0] = o[1] = o[2] = o[3] = 0;
            for (int k = 0; k < 4; k++)
            {
                double cx = x0 + (k & 1), cy = y0 + (k >> 1);
                double w = ((k & 1) != 0 ? tx : 1 - tx) * ((k >> 1) != 0 ? ty : 1 - ty);
                if (w == 0) continue;
                var c = Sample(Meta.MinX + (cx + 0.5) * Meta.Res, Meta.MinY + (cy + 0.5) * Meta.Res, corner);
                o[0] += c[0] * w; o[1] += c[1] * w; o[2] += c[2] * w; o[3] += c[3] * w;
            }
            return o;
        }
    }
}
