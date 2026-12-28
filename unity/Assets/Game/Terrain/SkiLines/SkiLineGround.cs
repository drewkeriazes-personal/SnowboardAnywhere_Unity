using System;
using System.IO;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The snow the day's ski lines may cross, a cell every <see cref="Res"/> m: open and ridden, with no rock or tree on it or
    /// beside it. Groomed snow is crossed. The fall line comes from the pack's mid heights, which are smooth
    /// at the scale of a rider's line.
    /// </summary>
    public sealed class SkiLineGround
    {
        /// <summary>m, a cell's side</summary>
        public const double Res = 4;
        /// <summary>mask values (0..255) from which a cell is groomed, or is rock, scree or canopy to keep clear of</summary>
        const int Groomed = 64, Rock = 64, Scree = 128, Canopy = 64;
        /// <summary>the canopy to keep clear of where the drawn trees are known one by one: glades are for riding</summary>
        const int CanopyWithCrowns = 160;
        /// <summary>a cell of groomed snow</summary>
        const byte Corduroy = 1;
        /// <summary>a cell in or beside a wood, where a rider is gone from sight; one tree on a bowl is only in his way (0)</summary>
        const byte Wood = 2;
        /// <summary>cells out from a tree that a wood is looked for in, and the share of them with trees that makes one</summary>
        const int WoodReach = 4;
        const double WoodShare = 0.35;
        /// <summary>the share of a cover cell (0..255) under a drawn tree's crown from which it has a tree to ride round</summary>
        const int Crown = 6;
        /// <summary>
        /// what open snow off the runs' own ways counts as ridden: the traffic map follows the runs, and a bowl is skied from
        /// side to side
        /// </summary>
        const byte Between = 40;
        /// <summary>cells a side of a block, and how many blocks (256 m) off any traffic a bowl still goes on</summary>
        const int Block = 16, BlocksOut = 4;

        public readonly double MinX, MinY;
        public readonly int Width, Height;
        readonly HeightSet _heights;
        /// <summary>how much each cell is ridden, south row first; 0 where no one may go</summary>
        readonly byte[] _ridden;

        /// <param name="ridden">width x height cells, south row first: 0 where no one may go, 1 groomed, 2 a wood</param>
        public SkiLineGround(HeightSet heights, double minX, double minY, int width, int height, byte[] ridden)
        {
            _heights = heights;
            MinX = minX; MinY = minY; Width = width; Height = height;
            _ridden = ridden;
        }

        /// <summary>how busy the ground is, up to 1; 0 where no line may be</summary>
        public double Ridden(double x, double y) => At(x, y) is var r && r > Wood ? r / 255.0 : 0;

        /// <summary>open snow no groomer goes over</summary>
        public bool Open(double x, double y) => At(x, y) > Wood;

        public bool InWood(double x, double y) => At(x, y) == Wood;

        /// <summary>open, or groomed: a rider may go here</summary>
        public bool Rideable(double x, double y) => At(x, y) is var r && (r == Corduroy || r > Wood);

        byte At(double x, double y)
        {
            double col = Math.Floor((x - MinX) / Res), row = Math.Floor((y - MinY) / Res);
            return col >= 0 && row >= 0 && col < Width && row < Height ? _ridden[(int)row * Width + (int)col] : (byte)0;
        }

        /// <summary>downhill, its length the slope (rise over run); false where a height is missing</summary>
        public bool Fall(double x, double y, out double east, out double north)
        {
            double d = _heights.Meta.Res;
            east = (_heights.Sample(x - d, y) - _heights.Sample(x + d, y)) / (2 * d);
            north = (_heights.Sample(x, y - d) - _heights.Sample(x, y + d)) / (2 * d);
            return !double.IsNaN(east + north);
        }

        /// <summary>
        /// The pack's ground, on any thread; null for a pack without mid heights or a surface mask. The drawn trees come from
        /// the cover's finest level where it is loaded.
        /// </summary>
        public static SkiLineGround Read(PackReader pack)
        {
            if (pack.Mid == null || pack.Mask == null) return null;
            var m = pack.Mask.Meta;
            int perTile = (int)Math.Round(m.TileSize * m.Res / Res);
            int width = m.TilesX * perTile, height = m.TilesY * perTile;
            var ridden = new byte[width * height];
            bool[] rock = new bool[width * height], trees = new bool[width * height];
            bool crowns = Crowns(pack.Cover) != null;
            for (int ty = 0; ty < m.TilesY; ty++)
                for (int tx = 0; tx < m.TilesX; tx++)
                    ReadTile(pack, tx, ty, perTile, width, crowns ? CanopyWithCrowns : Canopy, ridden, rock, trees);
            if (pack.Traffic != null) KeepInBounds(ridden, width, height);
            AddTrees(pack.Cover, m.MinX, m.MinY, width, height, trees);
            KeepClear(trees, ridden, width, height, Woods(trees, width, height));
            KeepClear(rock, ridden, width, height, null);
            return new SkiLineGround(ReliefMap.Whole(pack.Mid), m.MinX, m.MinY, width, height, ridden);
        }

        /// <summary>a tile at a time: the whole mask decoded is over 100 MB</summary>
        static void ReadTile(PackReader pack, int tx, int ty, int perTile, int width, int dense, byte[] ridden,
            bool[] rock, bool[] trees)
        {
            var mask = new MaskSet(pack.Mask.Dir, pack.Mask.Meta, false);
            if (!mask.LoadTile(tx, ty)) return;
            var traffic = pack.Traffic == null ? null : new MaskSet(pack.Traffic.Dir, pack.Traffic.Meta, false);
            double west = mask.Meta.MinX + tx * mask.Size, south = mask.Meta.MinY + ty * mask.Size;
            traffic?.LoadTile((int)Math.Floor((west - traffic.Meta.MinX) / traffic.Size + 0.5),
                (int)Math.Floor((south - traffic.Meta.MinY) / traffic.Size + 0.5));
            double[] s = new double[4], t = new double[4];
            double quarter = Res / 4;
            for (int row = 0; row < perTile; row++)
                for (int col = 0; col < perTile; col++)
                {
                    double x = west + (col + 0.5) * Res, y = south + (row + 0.5) * Res;
                    double stone = 0, scree = 0, groomed = 0, canopy = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        mask.Sample(x + (k % 2 * 2 - 1) * quarter, y + (k / 2 * 2 - 1) * quarter, s);
                        stone = Math.Max(stone, s[0]); scree = Math.Max(scree, s[1]);
                        groomed = Math.Max(groomed, s[2]); canopy = Math.Max(canopy, s[3]);
                    }
                    int at = (ty * perTile + row) * width + tx * perTile + col;
                    rock[at] = stone * 255 >= Rock || scree * 255 >= Scree;
                    trees[at] = canopy * 255 >= dense;
                    double riders = traffic == null ? 0 : Math.Round(traffic.Sample(x, y, t)[2] * 255);
                    ridden[at] = groomed * 255 >= Groomed ? Corduroy : (byte)Math.Max(Between, riders);
                }
        }

        /// <summary>nobody rides far from where the traffic map has anybody: over the back of the resort, out of bounds</summary>
        static void KeepInBounds(byte[] ridden, int width, int height)
        {
            int across = width / Block + 1, along = height / Block + 1;
            var near = new bool[across * along];
            for (int at = 0; at < ridden.Length; at++)
            {
                if (ridden[at] <= Between) continue;
                near[at / width / Block * across + at % width / Block] = true;
            }
            var inside = new bool[near.Length];
            for (int at = 0; at < near.Length; at++)
            {
                if (!near[at]) continue;
                int row = at / across, col = at % across;
                for (int r = Math.Max(0, row - BlocksOut); r <= Math.Min(along - 1, row + BlocksOut); r++)
                    for (int c = Math.Max(0, col - BlocksOut); c <= Math.Min(across - 1, col + BlocksOut); c++)
                        inside[r * across + c] = true;
            }
            for (int at = 0; at < ridden.Length; at++)
                if (!inside[at / width / Block * across + at % width / Block]) ridden[at] = 0;
        }

        /// <summary>the finest cover level's share under drawn crowns (green), null where it is not known or not loaded</summary>
        static byte[] Crowns(CoverSet cover)
        {
            var finest = cover?.Levels[cover.Levels.Length - 1]; // they go coarsest first
            return finest?.Meta.Crowns == true ? finest.StandsPixels : null;
        }

        /// <summary>single trees out on a bowl, which the mask's canopy leaves out</summary>
        static void AddTrees(CoverSet cover, double minX, double minY, int width, int height, bool[] trees)
        {
            var px = Crowns(cover);
            if (px == null) return;
            var c = cover.Levels[cover.Levels.Length - 1].Meta;
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                {
                    int i = (int)Math.Floor((minX + (col + 0.5) * Res - c.MinX) / c.Res);
                    int north = c.H - 1 - (int)Math.Floor((minY + (row + 0.5) * Res - c.MinY) / c.Res);
                    if ((uint)i < (uint)c.W && (uint)north < (uint)c.H && px[(north * c.W + i) * 4 + 1] >= Crown)
                        trees[row * width + col] = true;
                }
        }

        /// <summary>the trees that stand in a wood, by how many cells round each have trees too</summary>
        static bool[] Woods(bool[] trees, int width, int height)
        {
            // how many there are south and west of each corner
            var sum = new int[(width + 1) * (height + 1)];
            for (int row = 0; row < height; row++)
                for (int col = 0, along = 0; col < width; col++)
                {
                    if (trees[row * width + col]) along++;
                    sum[(row + 1) * (width + 1) + col + 1] = sum[row * (width + 1) + col + 1] + along;
                }
            var woods = new bool[trees.Length];
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                {
                    if (!trees[row * width + col]) continue;
                    int south = Math.Max(0, row - WoodReach) * (width + 1), north = Math.Min(height, row + WoodReach + 1) * (width + 1);
                    int west = Math.Max(0, col - WoodReach), east = Math.Min(width, col + WoodReach + 1);
                    int near = sum[north + east] - sum[north + west] - sum[south + east] + sum[south + west];
                    woods[row * width + col] = near >= WoodShare * (2 * WoodReach + 1) * (2 * WoodReach + 1);
                }
            return woods;
        }

        /// <summary>
        /// no riding on a blocked cell or the ones round it: a line takes a crown's width past a trunk. Those of
        /// <paramref name="woods"/> are a wood.
        /// </summary>
        static void KeepClear(bool[] blocked, byte[] ridden, int width, int height, bool[] woods)
        {
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                {
                    if (!blocked[row * width + col]) continue;
                    bool wood = woods != null && woods[row * width + col];
                    for (int r = Math.Max(0, row - 1); r <= Math.Min(height - 1, row + 1); r++)
                        for (int c = Math.Max(0, col - 1); c <= Math.Min(width - 1, col + 1); c++)
                            if (wood || woods == null || ridden[r * width + c] != Wood) ridden[r * width + c] = wood ? Wood : (byte)0;
                }
        }
    }
}
