using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>a feature's groomed lane as its record in the shader's park table has it (<see cref="IParkFeature.Pack"/>)</summary>
    internal readonly struct ParkLane
    {
        readonly double _x, _y, _ux, _uy, _half, _from, _to;

        public ParkLane(IParkFeature feature)
        {
            const int row = JumpShape.LaneRow;
            var record = new double[JumpShape.PackedLength];
            feature.Pack(record, 0);
            _x = record[0]; _y = record[1]; _ux = record[2]; _uy = record[3];
            _half = record[row + 1]; _from = record[row + 2]; _to = record[row + 3];
        }

        /// <summary>how far a point lies inside its edges (m), negative outside</summary>
        public double Inside(double x, double y)
        {
            double dx = x - _x, dy = y - _y, s = dx * _ux + dy * _uy, t = dx * _uy - dy * _ux;
            return Math.Min(Math.Min(s - _from, _to - s), _half - Math.Abs(t));
        }

        /// <summary>grows the box to hold the lane</summary>
        public void Grow(ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            foreach (double s in new[] { _from, _to })
                foreach (double t in new[] { -_half, _half })
                {
                    double x = _x + _ux * s + _uy * t, y = _y + _uy * s - _ux * t;
                    minX = Math.Min(minX, x); minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
                }
        }
    }
}
