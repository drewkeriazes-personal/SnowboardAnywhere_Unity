using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The mountains' shade for where the light is now. A bake runs on a worker, one at a time; the last map stays until the
    /// next is ready. With no mid heights, or once a read or a bake fails, there is no map and so no shade.
    /// Everything but the bake itself runs on the caller's thread.
    /// </summary>
    public sealed class HorizonMap
    {
        /// <summary>radians the light may turn before the map is baked again</summary>
        public const double TurnStep = 0.5 * Math.PI / 180;
        /// <summary>radians: half the sun's width, so the shade's edge is as wide as the sun takes to set behind a ridge</summary>
        public const double LightRadius = 0.27 * Math.PI / 180;
        /// <summary>m: the horizon falls to level over this far inside the map's border, so its shade ends without a line</summary>
        public const double EdgeM = 1024;

        readonly Func<HorizonGrid> _readGround;
        readonly Action<Action> _run;
        HorizonGrid _ground;
        volatile HorizonGrid _baked;
        volatile bool _off;
        bool _baking;
        HorizonGrid _spare;
        double _lightX, _lightY;

        /// <summary>each cell's horizon in radians, or null; the next one reuses the cells of the one before it</summary>
        public HorizonGrid Horizon { get; private set; }

        /// <param name="readGround">reads the heights, once, on the worker; null when the pack has none</param>
        /// <param name="run">queues work on a worker, which reports what it throws (Workers.Run)</param>
        public HorizonMap(Func<HorizonGrid> readGround, Action<Action> run)
        {
            _readGround = readGround;
            _run = run;
        }

        /// <summary>
        /// Takes a finished bake and starts the next when the light has turned; (lightX, lightY) points toward it, east and
        /// north. True when <see cref="Horizon"/> changed.
        /// </summary>
        public bool Update(double lightX, double lightY)
        {
            if (_off)
            {
                bool had = Horizon != null;
                Horizon = null;
                return had;
            }
            var baked = _baked;
            if (baked != null)
            {
                _spare = Horizon;
                Horizon = baked;
                _baked = null;
                _baking = false;
            }
            if (!_baking && Turned(lightX, lightY))
            {
                _baking = true;
                _lightX = lightX; _lightY = lightY;
                _run(() => Bake(lightX, lightY));
            }
            return baked != null;
        }

        /// <summary>no bake is running or due for this light</summary>
        public bool Settled(double lightX, double lightY) => _off || !_baking && !Turned(lightX, lightY);

        /// <summary>No more shade; a bake still running is dropped.</summary>
        public void Close() => _off = true;

        /// <summary>The share of a light this high (radians) that clears the mountains at (x, y), 0 to 1; 1 without a map.</summary>
        public double Lit(double x, double y, double elevation)
        {
            if (Horizon == null || double.IsNaN(x + y)) return 1;
            double top = Horizon.Sample(x, y);
            return Geom2D.SmoothStep(elevation, top - LightRadius, top + LightRadius);
        }

        bool Turned(double x, double y)
        {
            // straight overhead there is no direction to bake for, and no shade to miss
            if (x * x + y * y < 1e-12) return false;
            if (_lightX == 0 && _lightY == 0) return true;
            return Math.Abs(Math.Atan2(_lightX * y - _lightY * x, _lightX * x + _lightY * y)) >= TurnStep;
        }

        void Bake(double lightX, double lightY)
        {
            if (_off) return;
            try
            {
                _ground ??= _readGround();
                if (_ground == null) { _off = true; return; }
                var g = _ground;
                var cells = _spare?.Cells ?? new float[g.Cells.Length];
                HorizonSweep.Bake(g.Cells, g.Width, g.Height, g.Res, lightX, lightY, cells);
                EaseToLevel(cells, g);
                _baked = g.Horizon(cells, _spare?.Texels ?? new ushort[cells.Length]);
            }
            catch
            {
                _off = true;
                throw;
            }
        }

        /// <summary>the outermost cells come out level, so a clamped read anywhere outside the map is too</summary>
        static void EaseToLevel(float[] cells, HorizonGrid g)
        {
            for (int row = 0; row < g.Height; row++)
                for (int col = 0; col < g.Width; col++)
                {
                    int inside = Math.Min(Math.Min(col, g.Width - 1 - col), Math.Min(row, g.Height - 1 - row));
                    if (inside * g.Res < EdgeM) cells[row * g.Width + col] *= (float)(inside * g.Res / EdgeM);
                }
        }
    }
}
