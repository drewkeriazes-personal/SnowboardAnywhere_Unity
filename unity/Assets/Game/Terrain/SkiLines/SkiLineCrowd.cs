using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// How many stretches of line each cell of the <see cref="SkiLineGrid"/> will have to name, kept while the lines are ridden:
    /// a line the grid had to leave out of a full cell would have a hole there.
    /// </summary>
    sealed class SkiLineCrowd
    {
        readonly double _minX, _minY;
        readonly int _width, _height;
        readonly byte[] _stretches;
        /// <summary>per cell the line in hand comes near: the point its last stretch starts at, and how many it has there</summary>
        readonly Dictionary<int, (int First, int Count)> _own = new Dictionary<int, (int, int)>();

        public SkiLineCrowd(SkiLineGround ground)
        {
            const double cell = SkiLineGrid.Cell;
            _minX = Math.Floor(ground.MinX / cell) * cell;
            _minY = Math.Floor(ground.MinY / cell) * cell;
            _width = (int)(ground.Width * SkiLineGround.Res / cell) + 2;
            _height = (int)(ground.Height * SkiLineGround.Res / cell) + 2;
            _stretches = new byte[_width * _height];
        }

        /// <summary>the first point of a line that has no room in some cell near it, or its last if all of it has</summary>
        public int RoomTo(SkiLine line)
        {
            _own.Clear();
            for (int k = 0; k + 1 < line.Points.Count; k++)
            {
                var (west, east, south, north) = SkiLineGrid.Near(line.Points[k], line.Points[k + 1], _minX, _minY);
                for (int row = Math.Max(0, south); row <= Math.Min(_height - 1, north); row++)
                    for (int col = Math.Max(0, west); col <= Math.Min(_width - 1, east); col++)
                    {
                        int cell = row * _width + col;
                        _own.TryGetValue(cell, out var own);
                        if (own.Count > 0 && k - own.First < SkiLineGrid.MaxArcs) continue;
                        if (_stretches[cell] + own.Count >= SkiLineGrid.Runs) return k;
                        _own[cell] = (k, own.Count + 1);
                    }
            }
            return line.Points.Count - 1;
        }

        /// <summary>takes the line in, if all of it has room</summary>
        public bool Add(SkiLine line)
        {
            if (RoomTo(line) < line.Points.Count - 1) return false;
            foreach (var own in _own) _stretches[own.Key] += (byte)own.Value.Count;
            return true;
        }
    }
}
