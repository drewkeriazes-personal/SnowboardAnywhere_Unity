using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// The bootprints on the snow, in pack metres: a ring of <see cref="Max"/> prints, one per foot plant. A plant within
    /// MinStep of that foot's last print, or centred within Overlap of a live print, presses that print deeper instead of
    /// adding one. Prints fill back in over the tracks' <see cref="TrackRing.Fade"/>, times <see cref="FillRate"/>,
    /// ticked twice a second. Bootprints draws them. Port of game/src/world/Bootprints.ts.
    /// </summary>
    public sealed class PrintField
    {
        public const int Max = 4000;
        const float MinStep = 0.25f, Overlap = 0.14f, Deepen = 1.15f, DeepenCap = 1.6f, Grid = 0.5f, TickEvery = 0.5f;
        /// <summary>a print shallower than this fill has filled back in: a plant there makes a new print</summary>
        const float LiveFill = 0.3f;
        const long NoCell = long.MinValue;

        /// <summary>how many times faster prints fill in while it snows (SnowTracks.fillRate)</summary>
        public float FillRate = 1;
        /// <summary>plants that pressed into an existing print instead of adding one</summary>
        public int Reused { get; private set; }
        public int Count => _count;

        readonly IGround _ground;
        readonly float _scale;
        readonly float[] _age = new float[Max], _depth0 = new float[Max], _depth = new float[Max], _fill = new float[Max];
        readonly double[] _x = new double[Max], _y = new double[Max], _z = new double[Max];
        readonly long[] _cellOf = new long[Max];
        readonly Dictionary<long, HashSet<int>> _grid = new Dictionary<long, HashSet<int>>();
        readonly int[] _lastOf = { -1, -1 };
        int _head, _count;
        float _tickAcc;

        /// <param name="scale">bigger soles for the monster's prints (3 is about a metre long)</param>
        public PrintField(IGround ground, float scale = 1)
        {
            _ground = ground; _scale = scale;
            for (int i = 0; i < Max; i++) { _age[i] = 1e9f; _cellOf[i] = NoCell; }
        }

        /// <summary>print s: pack centre on the snow, depth (m), fill 0..1 (1 a fresh dent)</summary>
        public (double X, double Y, double Z, float Depth, float Fill) this[int s] => (_x[s], _y[s], _z[s], _depth[s], _fill[s]);

        /// <summary>
        /// A foot plant, `depth` (m) from how far the boot sank: returns the slot it made (`fresh`) or pressed, or -1 for
        /// none (no ground under it).
        /// </summary>
        public int Add(Plant p, double depth, out bool fresh)
        {
            fresh = false;
            int last = _lastOf[p.side];
            if (last >= 0 && Live(last) && Geom2D.Length(p.x - _x[last], p.y - _y[last]) < MinStep * _scale) { Press(last); return last; }
            int hit = Overlapping(p.x, p.y);
            if (hit >= 0) { Press(hit); _lastOf[p.side] = hit; return hit; }
            int s = _head;
            double z = _ground.groundHeight(p.x, p.y);
            if (double.IsNaN(z)) return -1;
            File(s, p.x, p.y);
            _lastOf[p.side] = s;
            _z[s] = z;
            _depth[s] = _depth0[s] = (float)depth;
            _fill[s] = 1;
            _age[s] = 0;
            _head = (s + 1) % Max;
            _count = Math.Min(Max, _count + 1);
            fresh = true;
            return s;
        }

        /// <summary>a print that is still a visible dent (not filled back in or overwritten)</summary>
        bool Live(int s) => _cellOf[s] != NoCell && _fill[s] > LiveFill;

        /// <summary>a slot that holds a print (Clear and the overwrite take it out)</summary>
        public bool Filed(int s) => _cellOf[s] != NoCell;

        static long Cell(long cx, long cy) => (cx << 32) ^ (uint)cy;
        static long Cell(double x, double y) => Cell((long)Math.Floor(x / Grid), (long)Math.Floor(y / Grid));

        /// <summary>the live print whose centre is within Overlap of (x, y), or -1</summary>
        int Overlapping(double x, double y)
        {
            double bd = Overlap * _scale;
            int best = -1;
            long cx = (long)Math.Floor(x / Grid), cy = (long)Math.Floor(y / Grid);
            for (long j = -1; j <= 1; j++)
                for (long i = -1; i <= 1; i++)
                {
                    if (!_grid.TryGetValue(Cell(cx + i, cy + j), out var set)) continue;
                    foreach (int s in set)
                    {
                        double d = Geom2D.Length(x - _x[s], y - _y[s]);
                        if (d < bd && Live(s)) { bd = d; best = s; }
                    }
                }
            return best;
        }

        /// <summary>press an existing print a little deeper (capped) and freshen it, instead of adding an edge</summary>
        void Press(int s)
        {
            Reused++;
            _depth[s] = Math.Min(_depth0[s] * DeepenCap, _depth[s] * Deepen);
            _age[s] = 0; _fill[s] = 1;
        }

        /// <summary>file slot s under its grid cell, taking it out of the cell of the print it overwrites</summary>
        void File(int s, double x, double y)
        {
            if (_cellOf[s] != NoCell && _grid.TryGetValue(_cellOf[s], out var old)) old.Remove(s);
            long key = Cell(x, y);
            if (!_grid.TryGetValue(key, out var set)) _grid[key] = set = new HashSet<int>();
            set.Add(s); _cellOf[s] = key; _x[s] = x; _y[s] = y;
        }

        /// <summary>per frame: true when this frame's tick aged the prints and let the snow fill them back in</summary>
        public bool Update(float dt)
        {
            _tickAcc += dt;
            if (_tickAcc < TickEvery) return false;
            for (int s = 0; s < _count; s++)
            {
                _age[s] += _tickAcc * FillRate;
                // the oldest prints in the ring also fade so the overwrite is not a pop
                float ringAge = (float)((_head - 1 - s + Max) % Max) / Max;
                _fill[s] = Math.Max(0, 1 - _age[s] / TrackRing.Fade) * (1 - ringAge * ringAge);
            }
            _tickAcc = 0;
            return true;
        }

        public void Clear()
        {
            _count = 0; _head = 0;
            _grid.Clear();
            for (int i = 0; i < Max; i++) _cellOf[i] = NoCell;
            _lastOf[0] = _lastOf[1] = -1;
        }
    }
}
