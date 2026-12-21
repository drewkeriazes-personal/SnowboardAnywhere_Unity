using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The point the world streams toward: the focus plus its travel over <see cref="LookAheadSeconds"/>, and the boxes of
    /// fine terrain and mask tiles to keep loaded round it, so a fast run never reaches ground or cells still in flight.
    /// The velocity comes from the focus's frame-to-frame motion, so it covers lift rides and a detached camera too; on a
    /// lift the unloading point is kept loaded, ready for the drop or a skip to it. Port of game/src/sim/Prefetch.ts.
    /// </summary>
    public sealed class Prefetch
    {
        public const double LookAheadSeconds = 3;
        /// <summary>half-widths (m) of the box round the focus (and a lift top) and of the corridor's padding</summary>
        const double Around = 400, Corridor = 250;
        /// <summary>a frame-to-frame move faster than this (m/s) is a teleport (a restart, a map pick, a lift skip), not travel</summary>
        const double TeleportSpeed = 120;
        /// <summary>how fast the eased velocity follows the measured one (1/s)</summary>
        const double Ease = 4;

        public readonly struct Box
        {
            public readonly double MinX, MinY, MaxX, MaxY;
            public Box(double minX, double minY, double maxX, double maxY) => (MinX, MinY, MaxX, MaxY) = (minX, minY, maxX, maxY);
        }

        /// <summary>the look-ahead point (pack m)</summary>
        public double AheadX { get; private set; }
        public double AheadY { get; private set; }
        /// <summary>this frame's boxes to keep loaded: round the focus, the corridor to the look-ahead point, and the lift top</summary>
        public IReadOnlyList<Box> Boxes => _boxes;

        readonly List<Box> _boxes = new List<Box>(3);
        double _lastX = double.NaN, _lastY = double.NaN, _vx, _vy;

        /// <summary>
        /// Once a streaming frame with the focus (pack m) and the frame's length; <paramref name="liftTop"/> is the ridden
        /// lift's top (x, y first) or null off a lift.
        /// </summary>
        public void Update(double x, double y, double dt, double[] liftTop)
        {
            if (dt > 0 && !double.IsNaN(_lastX))
            {
                double mx = (x - _lastX) / dt, my = (y - _lastY) / dt;
                if (Geom2D.Length(mx, my) > TeleportSpeed) (_vx, _vy) = (0, 0);
                else
                {
                    double k = Math.Min(1, dt * Ease);
                    _vx += (mx - _vx) * k;
                    _vy += (my - _vy) * k;
                }
            }
            (_lastX, _lastY) = (x, y);
            AheadX = x + _vx * LookAheadSeconds;
            AheadY = y + _vy * LookAheadSeconds;
            _boxes.Clear();
            _boxes.Add(new Box(x - Around, y - Around, x + Around, y + Around));
            _boxes.Add(new Box(Math.Min(x, AheadX) - Corridor, Math.Min(y, AheadY) - Corridor,
                Math.Max(x, AheadX) + Corridor, Math.Max(y, AheadY) + Corridor));
            if (liftTop != null) _boxes.Add(new Box(liftTop[0] - Around, liftTop[1] - Around, liftTop[0] + Around, liftTop[1] + Around));
        }
    }
}
