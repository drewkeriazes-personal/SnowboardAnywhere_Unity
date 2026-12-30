using System;
using System.IO;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// One tiled height set (fine, coarse, mid, far): Terrarium PNG tiles decoded to float grids (row 0 = north). Bilinear
    /// sampling crosses tile edges; a missing or unloaded tile reads NaN so the pack falls back to a coarser set. A port of
    /// the TS game/src/pack/HeightSet.ts, operation for operation, so the doubles come out the same.
    /// Decode (<see cref="Decode"/>) is pure and runs on any thread, and any thread may read while tiles come and go.
    /// </summary>
    public sealed class HeightSet
    {
        public readonly GridMeta Meta;
        /// <summary>tile size in metres</summary>
        public readonly double Size;
        readonly string dir;
        readonly TileGrid<float[]> tiles;

        public HeightSet(string dir, GridMeta meta)
        {
            this.dir = dir;
            Meta = meta;
            tiles = new TileGrid<float[]>(meta);
            Size = meta.Res * meta.TileSize;
        }

        public bool Contains(double x, double y) => x >= Meta.MinX && x < Meta.MaxX && y >= Meta.MinY && y < Meta.MaxY;

        public bool IsLoaded(int tx, int ty) => tiles.Get(tx, ty) != null;
        public int LoadedCount => tiles.Count;

        /// <summary>Terrarium RGB to metres (r * 256 + g + b / 256 - 32768), NaN for the no-data floor; as float, like the TS Float32Array.</summary>
        public static float[] Decode(byte[] png, int n)
        {
            byte[] px = Png.DecodeRgba(png, out int w, out int h);
            if (w != n || h != n) throw new InvalidDataException($"height tile is {w} x {h}, the set says {n}");
            var o = new float[n * n];
            for (int i = 0, j = 0; i < o.Length; i++, j += 4)
            {
                double v = px[j] * 256 + px[j + 1] + px[j + 2] / 256.0 - 32768;
                o[i] = v <= -32767.5 ? float.NaN : (float)v;
            }
            return o;
        }

        /// <summary>a decoded tile in, or null to drop it (as the TS eviction does)</summary>
        public void SetTile(int tx, int ty, float[] data) => tiles.Set(tx, ty, data);

        public string TilePath(int tx, int ty) => Path.Combine(dir, $"{tx}_{ty}.png");

        /// <summary>one tile's heights: as loaded or set aside, else from its file; null when the pack has no file for it. Any thread.</summary>
        public float[] ReadTile(int tx, int ty)
        {
            if ((tiles.Get(tx, ty) ?? tiles.Aside(tx, ty)) is float[] kept) return kept;
            string p = TilePath(tx, ty);
            return File.Exists(p) ? Decode(File.ReadAllBytes(p), Meta.TileSize) : null;
        }

        /// <summary>one tile in; false when the pack has no file for it (the TS "missing")</summary>
        public bool LoadTile(int tx, int ty)
        {
            if (!(ReadTile(tx, ty) is float[] data)) return false;
            SetTile(tx, ty, data);
            return true;
        }

        /// <summary>every tile out, kept decoded so that loading it again reads no file</summary>
        public void SetTilesAside() => tiles.SetAside();

        public void LoadAll()
        {
            for (int ty = 0; ty < Meta.TilesY; ty++)
                for (int tx = 0; tx < Meta.TilesX; tx++) LoadTile(tx, ty);
        }

        static int FloorDiv(int a, int n) => (int)Math.Floor((double)a / n);

        /// <summary>Nearest-sample height, NaN if the tile is not loaded.</summary>
        public double SampleNearest(double x, double y)
        {
            double fx = (x - Meta.MinX) / Meta.Res, fy = (y - Meta.MinY) / Meta.Res;
            int n = Meta.TileSize;
            int tx = (int)Math.Floor(fx / n), ty = (int)Math.Floor(fy / n);
            var t = tiles.Get(tx, ty);
            if (t == null) return double.NaN;
            int col = Math.Min(n - 1, Math.Max(0, (int)Math.Floor(fx - tx * n)));
            int rowFromSouth = Math.Min(n - 1, Math.Max(0, (int)Math.Floor(fy - ty * n)));
            return t[(n - 1 - rowFromSouth) * n + col];
        }

        /// <summary>gx, gy: integer sample indices from the set origin (gy counts north from MinY)</summary>
        double SampleGrid(int gx, int gy)
        {
            int n = Meta.TileSize;
            int tx = FloorDiv(gx, n), ty = FloorDiv(gy, n);
            var t = tiles.Get(tx, ty);
            if (t == null) return double.NaN;
            int col = gx - tx * n, rowFromSouth = gy - ty * n;
            return t[(n - 1 - rowFromSouth) * n + col];
        }

        /// <summary>Bilinear height. Sample centres sit at MinX + (i + 0.5) * Res. NaN if no data; at the edge of the data, the mean of the samples there are.</summary>
        public double Sample(double x, double y)
        {
            double fx = (x - Meta.MinX) / Meta.Res - 0.5, fy = (y - Meta.MinY) / Meta.Res - 0.5;
            double fx0 = Math.Floor(fx), fy0 = Math.Floor(fy);
            double ax = fx - fx0, ay = fy - fy0;
            int x0 = (int)fx0, y0 = (int)fy0;
            double h00 = SampleGrid(x0, y0), h10 = SampleGrid(x0 + 1, y0);
            double h01 = SampleGrid(x0, y0 + 1), h11 = SampleGrid(x0 + 1, y0 + 1);
            if (double.IsNaN(h00) || double.IsNaN(h10) || double.IsNaN(h01) || double.IsNaN(h11))
            {
                double sum = 0; int count = 0;
                if (!double.IsNaN(h00)) { sum += h00; count++; }
                if (!double.IsNaN(h10)) { sum += h10; count++; }
                if (!double.IsNaN(h01)) { sum += h01; count++; }
                if (!double.IsNaN(h11)) { sum += h11; count++; }
                return count == 0 ? double.NaN : sum / count;
            }
            return (h00 * (1 - ax) + h10 * ax) * (1 - ay) + (h01 * (1 - ax) + h11 * ax) * ay;
        }
    }
}
