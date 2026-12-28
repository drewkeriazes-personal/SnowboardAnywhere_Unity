using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A row of rollers down the hill: smooth waves of built snow, one straight after another, rounded off at the sides. Each is
    /// a raised cosine, so it starts and ends level with the hill and turns nowhere sharply.
    /// </summary>
    public sealed class RollerShape : ITerrainEdit
    {
        /// <summary>half the rollers' full width, and how far each side takes to come down to the hill (m)</summary>
        const double HalfWidth = 7, Side = 4;
        /// <summary>the hill they roll best on, and the steepest and flattest they go on (degrees)</summary>
        const double BestHill = 7, HillMax = 12, HillMin = 3;

        /// <summary>the start of the first roller (pack metres) and the way down them (radians clockwise from north)</summary>
        public double X { get; }
        public double Y { get; }
        public double Heading { get; }
        /// <summary>how many, how long each is and how high its crest stands over the hill (m)</summary>
        public int Count { get; }
        public double Wave { get; }
        public double Height { get; }
        public double Length => Count * Wave;

        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        readonly double _ux, _uy;

        public RollerShape(double x, double y, double heading, int count = 5, double wave = 14, double height = 1)
        {
            X = x; Y = y; Heading = heading; Count = count; Wave = wave; Height = height;
            _ux = Math.Sin(heading); _uy = Math.Cos(heading);
            const double reach = HalfWidth + Side;
            double wide = reach * Math.Abs(_uy), deep = reach * Math.Abs(_ux), ex = x + _ux * Length, ey = y + _uy * Length;
            MinX = Math.Min(x, ex) - wide; MaxX = Math.Max(x, ex) + wide;
            MinY = Math.Min(y, ey) - deep; MaxY = Math.Max(y, ey) + deep;
        }

        /// <summary>the point `s` m down the middle of them from the first one's start; less than 0 is above it</summary>
        public void PointAt(double s, out double x, out double y) { x = X + _ux * s; y = Y + _uy * s; }

        public double Offset(double x, double y, out double gx, out double gy)
        {
            gx = gy = 0;
            double dx = x - X, dy = y - Y, s = dx * _ux + dy * _uy, t = dx * _uy - dy * _ux, off = Math.Abs(t) - HalfWidth;
            if (!(s > 0 && s < Length && off < Side)) return 0;
            double k = 2 * Math.PI / Wave, h = Height * (1 - Math.Cos(k * s)) / 2, dh = Height * k * Math.Sin(k * s) / 2;
            double share = 1, dShare = 0;
            if (off > 0)
            {
                double a = Math.PI / Side;
                share = (1 + Math.Cos(a * off)) / 2;
                dShare = -a * Math.Sin(a * off) / 2 * Math.Sign(t);
            }
            double down = dh * share, across = h * dShare;
            gx = down * _ux + across * _uy; gy = down * _uy - across * _ux;
            return h * share;
        }

        /// <summary>
        /// The rollers down `line` on `ground` (pack metres, x and y of each point) where the hill is nearest the one they roll best on:
        /// the run straight there and no moguls, with the run-in and run-out a pipe has; null when there is no such place
        /// </summary>
        public static RollerShape Along(IGround ground, IReadOnlyList<double[]> line)
        {
            var path = new JumpLine.Path(line);
            RollerShape best = null;
            double least = double.PositiveInfinity;
            double length = new RollerShape(0, 0, 0).Length;
            for (double d = PipeLine.RunIn; d + length + PipeLine.RunOut < path.Length; d += JumpLine.Step)
            {
                path.At(d, out double x, out double y, out _);
                path.At(d + length, out double x1, out double y1, out _);
                double heading = Math.Atan2(x1 - x, y1 - y), hill = JumpLine.Grade(ground, x, y, heading, length);
                double off = Math.Abs(hill - BestHill);
                if (!(hill >= HillMin && hill <= HillMax) || off >= least) continue;
                if (!PipeLine.Clear(ground, path, d, length, x, y, heading)) continue;
                best = new RollerShape(x, y, heading);
                least = off;
            }
            return best;
        }
    }
}
