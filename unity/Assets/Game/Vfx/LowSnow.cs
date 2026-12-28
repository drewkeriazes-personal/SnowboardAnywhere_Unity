using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// Low drifting snow round the camera, without UnityEngine: where a gust drags loose snow along open ground. A grid of
    /// cells moves with the camera; each holds one wisp, a strip down the wind laid on the drawn ground, if the wind reaches
    /// it and no trees or rock are under it. A cell is looked at again every sweep.
    /// </summary>
    public sealed class LowSnow
    {
        /// <summary>cells a side, and their width (m)</summary>
        public const int Side = 28;
        public const double Cell = 5;
        /// <summary>a wisp's length (m), in this many steps of ground</summary>
        public const int Steps = 5;
        public const double Length = 10;

        // how it looks: SnowParticles.shader's Low pass reads these from Ridges
        /// <summary>the most a ribbon hides of what is behind it, 0..1</summary>
        public const float Opacity = 0.5f;
        /// <summary>how high a ribbon's middle runs over the snow at most, and how wide it is at most (m)</summary>
        public const float Height = 0.18f, Width = 0.8f;
        /// <summary>how far it winds to either side (m)</summary>
        public const float Sway = 1.1f;
        /// <summary>its share of the ridge wind: air this close to the snow is slowed by it</summary>
        public const float Pace = 0.5f;
        /// <summary>it comes in over these distances from the camera, and goes out over these (m)</summary>
        public const float NearFrom = 2.5f, NearFull = 7, FarFrom = 30, FarGone = 65;

        /// <summary>the ground this far up the wind says how sheltered a place is (m), by the steepest rise to any of it</summary>
        static readonly double[] Upwind = { 15, 40, 100 };
        const double ShelterFrom = 0.06, ShelterFull = 0.25;
        /// <summary>it stands this much over the mean of the ground this far round it (m): from none of it to all of it</summary>
        const double Round = 120, ProudFrom = -3, ProudFull = 10;
        const double StandFrom = 0.05, StandFull = 0.25, RockFrom = 0.1, RockFull = 0.4;

        /// <summary>one wisp as the shader reads it (pack metres: x east, y north, z up)</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Wisp
        {
            public float X, Y, Z;
            /// <summary>0..1: how much the wind drags along here</summary>
            public float Power;
            /// <summary>the ground at each step from its upwind end, over Z</summary>
            public float Up0, Up1, Up2, Up3, Up4, Up5;
            /// <summary>the ground's rise per metre to the wind's left</summary>
            public float Tilt;
            /// <summary>0..1, the cell's own</summary>
            public float Seed;
        }

        readonly Func<double, double, double> _ground, _stand, _rock;
        readonly Wisp[] _cells = new Wisp[Side * Side];
        int _next;

        /// <param name="ground">the drawn ground's height at pack x, y; NaN where nothing is loaded</param>
        /// <param name="stand">the trees over it, 0 open to 1 closed</param>
        /// <param name="rock">how much of it is rock, 0..1</param>
        public LowSnow(Func<double, double, double> ground, Func<double, double, double> stand, Func<double, double, double> rock)
        {
            _ground = ground;
            _stand = stand;
            _rock = rock;
        }

        /// <summary>the wisps there are</summary>
        public List<Wisp> Live { get; } = new List<Wisp>();

        /// <summary>the next <paramref name="cells"/> cells looked at, round (x, y), for a wind toward (east, north)</summary>
        public void Look(double x, double y, double east, double north, int cells)
        {
            double w = Math.Sqrt(east * east + north * north);
            if (!(w > 0)) return;
            for (; cells > 0; cells--)
            {
                _cells[_next] = Find(CellGrid.Near(x, _next % Side, Side, Cell), CellGrid.Near(y, _next / Side, Side, Cell),
                    east / w, north / w);
                _next = (_next + 1) % _cells.Length;
            }
            Live.Clear();
            foreach (var c in _cells)
                if (c.Power > 0) Live.Add(c);
        }

        Wisp Find(long ci, long cj, double e, double n)
        {
            double seed = CellGrid.Hash(ci, cj), x = (ci + seed) * Cell, y = (cj + CellGrid.Hash(cj, ci)) * Cell, z = _ground(x, y);
            double power = Open(x, y, z, e, n);
            if (!(power > 0)) return default;
            power *= Clear(x, y) * Clear(x - e * Length / 2, y - n * Length / 2) * Clear(x + e * Length / 2, y + n * Length / 2);
            if (!(power > 0)) return default;
            float Up(int step)
            {
                double s = Length * ((double)step / Steps - 0.5);
                return (float)(_ground(x + e * s, y + n * s) - z);
            }
            var wisp = new Wisp
            {
                X = (float)x, Y = (float)y, Z = (float)z, Power = (float)power, Seed = (float)seed,
                Up0 = Up(0), Up1 = Up(1), Up2 = Up(2), Up3 = Up(3), Up4 = Up(4), Up5 = Up(5),
                Tilt = (float)((_ground(x - n, y + e) - _ground(x + n, y - e)) / 2),
            };
            // an end of it over ground that is not loaded
            return float.IsNaN(wisp.Up0 + wisp.Up1 + wisp.Up2 + wisp.Up3 + wisp.Up4 + wisp.Up5 + wisp.Tilt) ? default : wisp;
        }

        /// <summary>0..1: how freely the wind reaches (x, y): it stands proud of the ground round it,
        /// with nothing up the wind to hide behind</summary>
        double Open(double x, double y, double z, double e, double n)
        {
            double round = (_ground(x + Round, y) + _ground(x - Round, y) + _ground(x, y + Round) + _ground(x, y - Round)) / 4;
            double open = Geom2D.SmoothStep(z - round, ProudFrom, ProudFull);
            if (!(open > 0)) return 0;
            double rise = double.NegativeInfinity;
            foreach (double d in Upwind) rise = Math.Max(rise, (_ground(x - e * d, y - n * d) - z) / d);
            return open * (1 - Geom2D.SmoothStep(rise, ShelterFrom, ShelterFull));
        }

        /// <summary>0..1: open snow under it, not trees or rock</summary>
        double Clear(double x, double y)
        {
            double open = 1 - Geom2D.SmoothStep(_stand(x, y), StandFrom, StandFull);
            return open > 0 ? open * (1 - Geom2D.SmoothStep(_rock(x, y), RockFrom, RockFull)) : 0;
        }
    }
}
