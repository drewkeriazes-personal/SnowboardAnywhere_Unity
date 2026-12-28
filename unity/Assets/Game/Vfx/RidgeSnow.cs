using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// Where the wind lifts snow off the ridges round the camera, without UnityEngine. A grid of cells moves with the
    /// camera; each holds the crest the wind crosses in it, if the ground falls away behind that crest and no trees stand
    /// on it. A cell is looked at again every sweep, so a crest follows the drawn ground as it streams in.
    /// </summary>
    public sealed class RidgeSnow
    {
        /// <summary>cells a side, and their width (m): crests are found out to half the grid</summary>
        public const int Side = 48;
        public const double Cell = 20;
        /// <summary>how far up and down the wind from its middle a cell looks for its crest, and in what steps (m)</summary>
        const double Walk = 12, Stride = 2;
        /// <summary>the ground this far before and behind a crest says how sharp it is (m)</summary>
        const double Beside = 40;
        /// <summary>
        /// wind on an open ridge (m/s) that starts to lift settled dry snow (7.7 on average, Li and Pomeroy 1997), and that has all
        /// of it going
        /// </summary>
        const double LiftFrom = 8, LiftFull = 15;

        /// <summary>one crest as the shader reads it (pack metres: x east, y north, z up)</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Crest
        {
            public float X, Y, Z;
            /// <summary>0..1: how much snow it gives</summary>
            public float Power;
            /// <summary>where the crest is half a cell to the wind's left and right: metres down the wind from here, and up</summary>
            public float LeftAlong, LeftUp, RightAlong, RightUp;
            /// <summary>its fall per metre behind it</summary>
            public float Lee;
            /// <summary>0..1, the cell's own</summary>
            public float Seed;
        }

        readonly Func<double, double, double> _ground, _stand;
        readonly Crest[] _cells = new Crest[Side * Side];
        int _next;

        /// <param name="ground">the ground's height at pack x, y; NaN where nothing is loaded</param>
        /// <param name="stand">the trees over it, 0 open to 1 closed</param>
        public RidgeSnow(Func<double, double, double> ground, Func<double, double, double> stand)
        {
            _ground = ground;
            _stand = stand;
        }

        /// <summary>the crests that give snow</summary>
        public List<Crest> Live { get; } = new List<Crest>();

        /// <summary>0..1: how much snow a wind of <paramref name="speed"/> m/s on an open ridge (WindClock.RidgeSpeed) lifts</summary>
        public static double Lift(double speed) => Geom2D.SmoothStep(speed, LiftFrom, LiftFull);

        /// <summary>the next <paramref name="cells"/> cells looked at, round (x, y), for a wind toward (east, north)</summary>
        public void Look(double x, double y, double east, double north, int cells)
        {
            double w = Math.Sqrt(east * east + north * north);
            if (!(w > 0)) return;
            for (; cells > 0; cells--)
            {
                int i = _next % Side, j = _next / Side;
                _cells[_next] = Find(CellGrid.Near(x, i, Side, Cell), CellGrid.Near(y, j, Side, Cell), east / w, north / w);
                _next = (_next + 1) % _cells.Length;
                if (_next == 0) Gather();
            }
        }

        void Gather()
        {
            Live.Clear();
            foreach (var c in _cells)
                if (c.Power > 0) Live.Add(c);
        }

        Crest Find(long ci, long cj, double e, double n)
        {
            double x = (ci + 0.5) * Cell, y = (cj + 0.5) * Cell;
            var (at, top) = Top(x, y, e, n);
            if (Math.Abs(at) >= Walk) return default; // still climbing at the end of the walk: another cell's crest
            x += e * at;
            y += n * at;
            double before = top - _ground(x - e * Beside, y - n * Beside), behind = top - _ground(x + e * Beside, y + n * Beside);
            double power = Geom2D.SmoothStep(before + behind, 8, 20) * Geom2D.SmoothStep(behind, 3, 10);
            if (!(power > 0)) return default;
            power *= 1 - Geom2D.SmoothStep(_stand(x, y), 0.1, 0.4);
            var (left, leftTop) = Top(x - n * Cell / 2, y + e * Cell / 2, e, n);
            var (right, rightTop) = Top(x + n * Cell / 2, y - e * Cell / 2, e, n);
            return new Crest
            {
                X = (float)x, Y = (float)y, Z = (float)top, Power = (float)power,
                LeftAlong = (float)left, LeftUp = Up(leftTop, top), RightAlong = (float)right, RightUp = Up(rightTop, top),
                Lee = (float)(behind / Beside), Seed = CellGrid.Hash(ci, cj),
            };
        }

        /// <summary>the highest ground within a walk up and down the wind from (x, y): how far down it, and how high</summary>
        (double at, double top) Top(double x, double y, double e, double n)
        {
            double at = 0, top = double.NegativeInfinity;
            for (double s = -Walk; s <= Walk; s += Stride)
            {
                double h = _ground(x + e * s, y + n * s);
                if (h > top) (at, top) = (s, h); // never NaN
            }
            return (at, top);
        }

        static float Up(double there, double here) => double.IsInfinity(there) ? 0 : (float)(there - here);
    }
}
