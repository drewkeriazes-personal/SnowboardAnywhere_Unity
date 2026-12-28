using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>The steps of one rider, a metre or so each, and the line they leave.</summary>
    sealed class SkiLineTrace
    {
        /// <summary>steps from one of a line's points to the next</summary>
        public const int StepsPerPoint = 4;
        /// <summary>m over which a groove comes in on a ridge, or is lost on level or groomed snow</summary>
        const double Taper = 10;
        const double TraverseWidth = 1.15;
        /// <summary>radians a step he turns at most to get into another's track: a 6 m radius</summary>
        const double Sharpest = 1 / 6.0;

        readonly List<(double X, double Y)> _steps = new List<(double, double)>();

        public SkiLineTrace(double x, double y) => _steps.Add((x, y));

        /// <summary>the last step's index</summary>
        public int Last => _steps.Count - 1;

        public (double X, double Y) this[int step] => _steps[step];

        public void Add(double x, double y) => _steps.Add((x, y));

        /// <summary>the way he goes at a step, radians</summary>
        public double Heading(int step)
        {
            var (ax, ay) = _steps[Math.Max(0, step - 1)];
            var (bx, by) = _steps[step];
            return Math.Atan2(by - ay, bx - ax);
        }

        /// <summary>straight on to the line's next point: its last steps short of one are left out</summary>
        public void OnToAPoint()
        {
            double way = Heading(Last);
            while (Last % StepsPerPoint != 0)
                Add(_steps[Last].X + Math.Cos(way), _steps[Last].Y + Math.Sin(way));
        }

        /// <summary>
        /// This trace up to a step, then a smooth curve into (x, y) going <paramref name="way"/> there; null where that is off
        /// the snow or sharper than a rider turns.
        /// </summary>
        public SkiLineTrace Into(int step, double x, double y, double way, SkiLineGround ground)
        {
            var (ax, ay) = _steps[step];
            double l = Geom2D.Length(x - ax, y - ay), from = Heading(step);
            int n = StepsPerPoint * Math.Max(1, (int)Math.Round(l * 1.04 / StepsPerPoint));
            var t = new SkiLineTrace(_steps[0].X, _steps[0].Y);
            for (int k = 1; k <= step; k++) t._steps.Add(_steps[k]);
            for (int k = 1; k <= n; k++)
            {
                // a cubic Hermite curve, with both ends' ways as long as the gap
                double u = (double)k / n, u2 = u * u, u3 = u2 * u;
                double a = 2 * u3 - 3 * u2 + 1, va = (u3 - 2 * u2 + u) * l, vb = (u3 - u2) * l;
                t.Add(a * ax + va * Math.Cos(from) + (1 - a) * x + vb * Math.Cos(way),
                    a * ay + va * Math.Sin(from) + (1 - a) * y + vb * Math.Sin(way));
                double turn = Math.IEEERemainder(t.Heading(t.Last) - t.Heading(t.Last - 1), 2 * Math.PI);
                if (Math.Abs(turn) > Sharpest || !ground.Rideable(t[t.Last].X, t[t.Last].Y)) return null;
            }
            return t;
        }

        public SkiLine Line(double rank, bool traverse, SkiLineMeets from, SkiLineMeets to)
        {
            var line = new SkiLine(rank, traverse, from, to);
            int arcs = Last / StepsPerPoint;
            for (int k = 0; k <= arcs; k++)
            {
                var (x, y) = _steps[k * StepsPerPoint];
                double at = k * StepsPerPoint, left = (arcs - k) * StepsPerPoint, width = traverse ? TraverseWidth : 1;
                if (from == SkiLineMeets.Ridge) width *= Math.Min(1, at / Taper);
                if (to == SkiLineMeets.Flat || to == SkiLineMeets.Groomer) width *= Math.Min(1, left / Taper);
                line.Points.Add(new SkiLinePoint(x, y, k < arcs ? Bow(k * StepsPerPoint) : 0, width));
            }
            return line;
        }

        double Bow(int from)
        {
            var a = _steps[from]; var m = _steps[from + StepsPerPoint / 2]; var b = _steps[from + StepsPerPoint];
            double cx = b.X - a.X, cy = b.Y - a.Y;
            return (cx * (m.Y - a.Y) - cy * (m.X - a.X)) / Geom2D.Length(cx, cy);
        }
    }
}
