using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The mountains past the resort in finer detail than the ground drawn there: which way each cell faces and how much of
    /// it is steep rock. Only for drawing; the rock a rider grips is <see cref="Exposure"/>'s.
    /// </summary>
    public sealed class ReliefMap
    {
        /// <summary>values in a cell: the rise per metre east, the rise per metre north, the rock share, the known share</summary>
        public const int Channels = 4;
        /// <summary>m: the known share falls to 0 over this far inside the border, so the map ends without a line</summary>
        public const double EdgeM = 2000;
        /// <summary>cells a side of <see cref="Far"/>: 131 km at its 128 m</summary>
        public const int FarCells = 1024;

        /// <summary>radians a rib counts as steeper than it is, and a gully as gentler</summary>
        const double RibLean = 8 * Math.PI / 180;
        /// <summary>m from a spot to the ground it stands over or under: half the spacing of the ribs a 32 m cell can show</summary>
        const double RibReach = 48;
        /// <summary>height over that ground, per metre of reach, that makes a full rib</summary>
        const double RibFull = 0.1;

        /// <summary>pack metres: the south-west corner, and a cell's side</summary>
        public readonly double MinX, MinY, Res;
        public readonly int Width, Height;
        /// <summary>
        /// South row first. A cell's other values are already multiplied by its known share (0 over a hole), so an average of
        /// cells is right as it is, and a map lies over what is under it as over + (1 - known) * under.
        /// </summary>
        public readonly float[] Cells;

        ReliefMap(double minX, double minY, double res, int width, int height)
        {
            MinX = minX; MinY = minY; Res = res; Width = width; Height = height;
            Cells = new float[width * height * Channels];
        }

        /// <summary>The mid set at half its detail; null without one. Reads the tiles that are loaded, on any thread.</summary>
        public static ReliefMap Mid(HeightSet mid) => mid == null ? null : Bake(mid, 2, int.MaxValue);

        /// <summary>The middle of the far set, a cell per sample; null without one.</summary>
        public static ReliefMap Far(HeightSet far) => far == null ? null : Bake(far, 1, FarCells);

        static ReliefMap Bake(HeightSet set, int perCell, int maxCells)
        {
            var ground = new Ground(set);
            double res = set.Meta.Res;
            int width = Math.Min(maxCells, ground.Cols / perCell), height = Math.Min(maxCells, ground.Rows / perCell);
            int west = (ground.Cols - width * perCell) / 2, south = (ground.Rows - height * perCell) / 2;
            var map = new ReliefMap(set.Meta.MinX + west * res, set.Meta.MinY + south * res, res * perCell, width, height);
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                {
                    double east = 0, north = 0, rock = 0;
                    int known = 0;
                    for (int j = 0; j < perCell; j++)
                        for (int i = 0; i < perCell; i++)
                        {
                            if (!ground.Look(west + col * perCell + i, south + row * perCell + j, out double e, out double n, out double r))
                                continue;
                            east += e; north += n; rock += r;
                            known++;
                        }
                    int inside = Math.Min(Math.Min(col, width - 1 - col), Math.Min(row, height - 1 - row));
                    double weight = Math.Min(1, inside * map.Res / EdgeM) / (perCell * perCell);
                    int at = (row * width + col) * Channels;
                    map.Cells[at] = (float)(east * weight);
                    map.Cells[at + 1] = (float)(north * weight);
                    map.Cells[at + 2] = (float)(rock * weight);
                    map.Cells[at + 3] = (float)(known * weight);
                }
            return map;
        }

        /// <summary>A height set's samples in one grid, south row first; NaN where there is none.</summary>
        sealed class Ground
        {
            public readonly int Cols, Rows;
            readonly float[] _heights;
            readonly double _res;
            readonly int _reach;

            public Ground(HeightSet set)
            {
                var m = set.Meta;
                _res = m.Res;
                _reach = Math.Max(1, (int)Math.Round(RibReach / _res));
                Cols = m.TilesX * m.TileSize; Rows = m.TilesY * m.TileSize;
                _heights = new float[Cols * Rows];
                for (int row = 0; row < Rows; row++)
                    for (int col = 0; col < Cols; col++)
                        _heights[row * Cols + col] = (float)set.SampleNearest(m.MinX + (col + 0.5) * _res, m.MinY + (row + 0.5) * _res);
            }

            double At(int col, int row) =>
                (uint)col < (uint)Cols && (uint)row < (uint)Rows ? _heights[row * Cols + col] : double.NaN;

            /// <summary>one sample's rise per metre east and north and its rock weight; false when a height it needs is missing</summary>
            public bool Look(int col, int row, out double east, out double north, out double rock)
            {
                double h = At(col, row), reach = _reach * _res;
                east = (At(col + 1, row) - At(col - 1, row)) / (2 * _res);
                north = (At(col, row + 1) - At(col, row - 1)) / (2 * _res);
                double over = h - 0.25 * (At(col + _reach, row) + At(col - _reach, row) + At(col, row + _reach) + At(col, row - _reach));
                rock = 0;
                if (double.IsNaN(east + north + over)) return false;
                double lean = RibLean * Math.Clamp(over / reach / RibFull, -1, 1);
                double slope = Math.Atan(Geom2D.Length(east, north));
                rock = Exposure.Rock(0, Exposure.Steep(slope + lean, _res), Exposure.Scour(h, over, reach), 0);
                return true;
            }
        }
    }
}
