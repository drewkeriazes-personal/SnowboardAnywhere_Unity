using System;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// What one camera asks of built pieces: whether it needs a copy, and at which levels. A copy is needed in its view, or near
    /// enough beside it to throw a shadow in. The levels are <see cref="BuiltDetail.Drawn"/>'s, with their distances worked out once.
    /// </summary>
    public sealed class BuiltView
    {
        /// <summary>how far past the shadows a thing out of view is still drawn: a long shadow at a low sun reaches in (m)</summary>
        const double Throw = 100;

        readonly double[] _planes = new double[24];
        readonly double[] _from = new double[BuiltDetail.Levels], _to = new double[BuiltDetail.Levels];
        double _x, _y, _z, _beside;
        int _flat;

        public double TanHalf { get; private set; }
        /// <summary>a map's view has no near and far: one level for all of it, and no fade</summary>
        public bool Flat => _flat != 0;

        /// <param name="shadows">how far shadows are drawn (m), 0 for none</param>
        /// <param name="flatSize">half the height of a flat view (m), 0 for one with depth</param>
        public void Look(Float3 eye, double tanHalf, double shadows, double flatSize = 0)
        {
            (_x, _y, _z, _beside, TanHalf) = (eye.X, eye.Y, eye.Z, shadows > 0 ? shadows + Throw : 0, tanHalf);
            _flat = flatSize > 0 ? 1 << BuiltDetail.At(flatSize / tanHalf, tanHalf) : 0;
            for (int i = 0; i < _from.Length; i++) (_from[i], _to[i]) = BuiltDetail.Reach(i, tanHalf);
        }

        /// <summary>one of the view's six sides, its normal pointing in</summary>
        public void Side(int i, Float3 normal, double distance) =>
            (_planes[4 * i], _planes[4 * i + 1], _planes[4 * i + 2], _planes[4 * i + 3]) = (normal.X, normal.Y, normal.Z, distance);

        /// <summary>the levels to draw a copy at (x, y, z) reaching `reach` m at, a bit each; 0: the camera does not need it</summary>
        public int Levels(double x, double y, double z, double reach)
        {
            double d = Away(x, y, z);
            return Needs(x, y, z, d, reach) ? At(d) : 0;
        }

        /// <summary>
        /// the same for all the copies whose origins are in a ball: 0 for none of them, their levels where they are all alike, or
        /// -1 where each has to ask
        /// </summary>
        public int LevelsIn(double x, double y, double z, double radius, double reach)
        {
            double d = Away(x, y, z);
            if (!Needs(x, y, z, d, radius + reach)) return 0;
            for (int i = 0; i < _from.Length && _flat == 0; i++)
                if (Math.Abs(d - _from[i]) <= radius || Math.Abs(d - _to[i]) <= radius) return -1;
            return At(d);
        }

        double Away(double x, double y, double z)
        {
            double dx = x - _x, dy = y - _y, dz = z - _z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        bool Needs(double x, double y, double z, double away, double reach)
        {
            if (away < _beside + reach) return true;
            for (int i = 0; i < 24; i += 4)
                if (_planes[i] * x + _planes[i + 1] * y + _planes[i + 2] * z + _planes[i + 3] < -reach) return false;
            return true;
        }

        int At(double away)
        {
            if (_flat != 0) return _flat;
            int levels = 0;
            for (int i = 0; i < _from.Length; i++) if (away > _from[i] && away < _to[i]) levels |= 1 << i;
            return levels;
        }
    }
}
