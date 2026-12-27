using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>the box round a line of points (pack metres): the quick no before a real distance is asked for</summary>
    readonly struct LineBox
    {
        readonly double _west, _east, _south, _north;

        public LineBox(IEnumerable<double[]> points)
        {
            _west = _south = double.PositiveInfinity;
            _east = _north = double.NegativeInfinity;
            foreach (var p in points)
            {
                (_west, _east) = (Math.Min(_west, p[0]), Math.Max(_east, p[0]));
                (_south, _north) = (Math.Min(_south, p[1]), Math.Max(_north, p[1]));
            }
        }

        /// <summary>could (x, y) be within `reach` metres of it?</summary>
        public bool Near(double x, double y, double reach) =>
            x >= _west - reach && x <= _east + reach && y >= _south - reach && y <= _north + reach;

        /// <summary>could any of it be within `reach` metres of what `other` is round?</summary>
        public bool Near(LineBox other, double reach) => _west - reach < other._east && other._west - reach < _east
            && _south - reach < other._north && other._south - reach < _north;
    }
}
