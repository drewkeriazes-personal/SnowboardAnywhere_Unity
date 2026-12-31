using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// One height set of a pack and its mask, each tile read when it is first asked for and kept, whatever the game has loaded of
    /// them: what is worked out on it is the same every time. One thread's own; slow, so for a worker.
    /// </summary>
    public sealed class WholeGround : IPropGround
    {
        readonly HeightSet _pack, _own;
        readonly MaskSet _mask;
        readonly Box _bounds;
        readonly bool[,] _asked, _maskAsked;

        /// <param name="mask">null: there is none</param>
        /// <param name="bounds">the map's edge; null: none</param>
        public WholeGround(HeightSet heights, MaskSet mask = null, Box bounds = null)
        {
            (_pack, _own, _bounds) = (heights, new HeightSet("", heights.Meta), bounds);
            _asked = new bool[heights.Meta.TilesX, heights.Meta.TilesY];
            if (mask == null) return;
            _mask = new MaskSet(mask.Dir, mask.Meta, mask.Single);
            _maskAsked = new bool[mask.Meta.TilesX, mask.Meta.TilesY];
        }

        /// <summary>a pack's, on its 4 m ground, or 16 m where it has none; null with neither</summary>
        public static WholeGround Of(PackReader pack)
        {
            var heights = pack.Coarse ?? pack.Mid;
            return heights == null ? null : new WholeGround(heights, pack.Mask, pack.Meta.Bounds);
        }

        public double Height(double x, double y)
        {
            Read(_pack.Meta, _pack.Size, _asked, x, y, (tx, ty) =>
            {
                if (_pack.ReadTile(tx, ty) is float[] heights) _own.SetTile(tx, ty, heights);
            });
            return _own.Sample(x, y);
        }

        public bool OnMap(double x, double y) => _bounds == null || _bounds.Contains(x, y);
        public double FinestRes(double x, double y) => _pack.Meta.Res;
        public bool HasMask => _mask != null;

        public bool MaskHas(double x, double y)
        {
            if (_mask == null) return false;
            Read(_mask.Meta, _mask.Size, _maskAsked, x, y, (tx, ty) => _mask.LoadTile(tx, ty));
            return _mask.Has(x, y);
        }

        public double[] MaskSample(double x, double y, double[] o)
        {
            MaskHas(x, y);
            return _mask.SampleBilinear(x, y, o);
        }

        /// <summary>the tiles a sample at (x, y) is made of: it reaches half a cell round it, which may be in the next one</summary>
        static void Read(GridMeta grid, double size, bool[,] asked, double x, double y, Action<int, int> read)
        {
            double round = grid.Res / 2, east = x - grid.MinX, north = y - grid.MinY;
            int Tile(double at) => (int)Math.Floor(at / size);
            for (int tx = Tile(east - round); tx <= Tile(east + round); tx++)
                for (int ty = Tile(north - round); ty <= Tile(north + round); ty++)
                {
                    if (tx < 0 || ty < 0 || tx >= grid.TilesX || ty >= grid.TilesY || asked[tx, ty]) continue;
                    asked[tx, ty] = true;
                    read(tx, ty);
                }
        }
    }
}
