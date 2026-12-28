using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The ski lines as the terrain shader reads them (Shaders/TerrainSkiLines.hlsl): every point in one row after another, and
    /// a grid that says which stretches of which lines come near each cell, so a pixel measures its distance to those alone
    /// (random-access vector graphics). It is the same curve from across the valley and underfoot.
    /// </summary>
    public sealed class SkiLineGrid
    {
        /// <summary>m: a cell's side, and how far past it a stretch still counts as near. TerrainSkiLines.hlsl has both.</summary>
        public const double Cell = 8, Reach = 4.5;
        /// <summary>texels across the points' texture</summary>
        public const int PointsWide = 1024;
        /// <summary>stretches a cell can name; the riders let no more through one (SkiLineCrowd), or the first ridden stay</summary>
        public const int Runs = 4;
        /// <summary>arcs in a stretch, at most: a stretch is its first point's index times this and one, plus its arcs</summary>
        public const int MaxArcs = 15;
        /// <summary>m that a drawn arc may be off the ridden line, half a groove's half; and how many of its points it may span</summary>
        const double Off = 0.1;
        const int Longest = 6;
        /// <summary>steps in a groove's width of 1, as it is packed in front of the rank</summary>
        public const int WidthSteps = 16;

        public readonly double MinX, MinY;
        public readonly int Width, Height;
        /// <summary>per cell, south row first, <see cref="Runs"/> stretches; 0 is none</summary>
        public readonly float[] Cells;
        /// <summary>per point: x and y from the grid's corner, the bow, and the width's steps plus the rank</summary>
        public readonly float[] Points;
        /// <summary>stretches left out of a cell that was full</summary>
        public readonly int Dropped;

        /// <summary>The lines, first ridden first; null with none.</summary>
        public static SkiLineGrid Of(List<SkiLine> lines) => lines.Count == 0 ? null : new SkiLineGrid(lines);

        SkiLineGrid(List<SkiLine> lines)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            var drawn = new List<List<Arc>>();
            int points = 0;
            foreach (var line in lines)
            {
                drawn.Add(Arcs(line));
                points += drawn[drawn.Count - 1].Count;
                foreach (var p in line.Points)
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
            }
            double margin = Reach + Cell;
            MinX = Math.Floor((minX - margin) / Cell) * Cell;
            MinY = Math.Floor((minY - margin) / Cell) * Cell;
            Width = (int)Math.Ceiling((maxX + margin - MinX) / Cell);
            Height = (int)Math.Ceiling((maxY + margin - MinY) / Cell);
            Cells = new float[Width * Height * Runs];
            Points = new float[(points + PointsWide - 1) / PointsWide * PointsWide * 4];
            int first = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var arcs = drawn[i];
                for (int k = 0; k < arcs.Count; k++)
                {
                    var p = arcs[k].Start;
                    int at = (first + k) * 4;
                    Points[at] = (float)(p.X - MinX);
                    Points[at + 1] = (float)(p.Y - MinY);
                    Points[at + 2] = p.Bow;
                    Points[at + 3] = (float)(Math.Round(p.Width * WidthSteps) + Math.Min(0.999, lines[i].Rank));
                    if (k + 1 < arcs.Count) Dropped += Name(first, first + k, p, arcs[k + 1].Start);
                }
                first += arcs.Count;
            }
        }

        /// <summary>where a drawn arc starts, with its bow, and which of the line's points that is</summary>
        public readonly struct Arc
        {
            public readonly SkiLinePoint Start;
            public readonly int Point;
            public Arc(SkiLinePoint start, int point) { Start = start; Point = point; }
        }

        /// <summary>
        /// The line in as few arcs as keep it where it is: each goes on over the line's points as long as one curve is within
        /// <see cref="Off"/> of them all. A pixel walks the arcs near it, so half as many is half the work.
        /// </summary>
        public static List<Arc> Arcs(SkiLine line)
        {
            var p = line.Points;
            var arcs = new List<Arc>();
            for (int from = 0; from + 1 < p.Count;)
            {
                int to = from + 1;
                double bow = p[from].Bow;
                while (to + 1 < p.Count && to - from < Longest && OneArc(p, from, to + 1, out double wider))
                {
                    to++;
                    bow = wider;
                }
                arcs.Add(new Arc(new SkiLinePoint(p[from].X, p[from].Y, bow, p[from].Width), from));
                from = to;
            }
            arcs.Add(new Arc(p[p.Count - 1], p.Count - 1));
            return arcs;
        }

        /// <summary>can one arc stand for those between two points, and with what bow?</summary>
        static bool OneArc(List<SkiLinePoint> p, int from, int to, out double bow)
        {
            double cx = p[to].X - p[from].X, cy = p[to].Y - p[from].Y, l = Geom2D.Length(cx, cy);
            cx /= l; cy /= l;
            // the bow that fits best, then what is left; the points between, and the middles of the arcs
            double sum = 0, squares = 0;
            bow = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int k = 2 * from + 1; k < 2 * to; k++)
                {
                    SkiLinePoint a = p[k / 2], b = p[(k + 1) / 2];
                    double x = (a.X + b.X) / 2 - p[from].X, y = (a.Y + b.Y) / 2 - p[from].Y;
                    if (k % 2 == 1)
                    {
                        double l1 = Geom2D.Length(b.X - a.X, b.Y - a.Y);
                        x -= (b.Y - a.Y) / l1 * a.Bow; y += (b.X - a.X) / l1 * a.Bow;
                    }
                    double t = (x * cx + y * cy) / l, off = y * cx - x * cy, share = 4 * t * (1 - t);
                    if (pass == 0) { sum += off * share; squares += share * share; continue; }
                    double width = (a.Width + b.Width) / 2 - p[from].Width - (p[to].Width - p[from].Width) * t;
                    if (Math.Abs(off - bow * share) > Off || Math.Abs(width) > 0.05) return false;
                }
                if (pass == 0) bow = sum / squares;
            }
            return true;
        }

        /// <summary>
        /// the arc from point <paramref name="index"/>, of the line that starts at <paramref name="first"/>, into every cell it
        /// comes near; how many were full
        /// </summary>
        int Name(int first, int index, SkiLinePoint a, SkiLinePoint b)
        {
            int full = 0;
            foreach (var (col, row) in Near(a, b, MinX, MinY))
                if (col >= 0 && row >= 0 && col < Width && row < Height && !Name(first, index, (row * Width + col) * Runs)) full++;
            return full;
        }

        /// <summary>the cells the arc from a to b comes within reach of, in a grid with its corner at (minX, minY)</summary>
        public static IEnumerable<(int Column, int Row)> Near(SkiLinePoint a, SkiLinePoint b, double minX, double minY)
        {
            double near = Reach + Math.Abs(a.Bow);
            int west = Column(Math.Min(a.X, b.X) - near - minX), east = Column(Math.Max(a.X, b.X) + near - minX);
            int south = Column(Math.Min(a.Y, b.Y) - near - minY), north = Column(Math.Max(a.Y, b.Y) + near - minY);
            for (int row = south; row <= north; row++)
                for (int col = west; col <= east; col++)
                    if (Far(a, b, minX + col * Cell, minY + row * Cell) <= Reach) yield return (col, row);
        }

        /// <summary>m from the arc, as four straight pieces, to the cell with its corner at (x, y)</summary>
        static double Far(SkiLinePoint a, SkiLinePoint b, double x, double y)
        {
            double cx = b.X - a.X, cy = b.Y - a.Y, l = Geom2D.Length(cx, cy), best = double.MaxValue;
            double ax = a.X, ay = a.Y;
            for (int k = 1; k <= 4; k++)
            {
                double t = k / 4.0, bow = 4 * a.Bow * t * (1 - t) / l;
                double bx = a.X + cx * t - cy * bow, by = a.Y + cy * t + cx * bow;
                best = Math.Min(best, ToSquare(ax, ay, bx, by, x, y));
                ax = bx; ay = by;
            }
            return best - Math.Abs(a.Bow) / 16; // what the pieces cut off the curve
        }

        /// <summary>m from the piece (ax, ay) to (bx, by) to a cell: 0 where it goes in, else from an end of it or a corner</summary>
        static double ToSquare(double ax, double ay, double bx, double by, double x, double y)
        {
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy, best = double.MaxValue;
            int left = 0;
            for (int k = 0; k < 4; k++)
            {
                double qx = x + k % 2 * Cell, qy = y + k / 2 * Cell;
                double t = Math.Clamp(((qx - ax) * dx + (qy - ay) * dy) / l2, 0, 1);
                best = Math.Min(best, Geom2D.Length(ax + dx * t - qx, ay + dy * t - qy));
                if (dx * (qy - ay) - dy * (qx - ax) > 0) left++;
            }
            double Out(double px, double py) => Geom2D.Length(px - Math.Clamp(px, x, x + Cell), py - Math.Clamp(py, y, y + Cell));
            best = Math.Min(best, Math.Min(Out(ax, ay), Out(bx, by)));
            bool through = left > 0 && left < 4 && Math.Max(ax, bx) >= x && Math.Min(ax, bx) <= x + Cell
                && Math.Max(ay, by) >= y && Math.Min(ay, by) <= y + Cell;
            return through ? 0 : best;
        }

        /// <summary>
        /// does an arc carry on a stretch of its own line that starts at <paramref name="from"/>? A turn that swings out of the
        /// cell for an arc and back is one stretch; more than that would have each pixel walk arcs it is nowhere near.
        /// </summary>
        public static bool GoesOn(int from, int arcs, int index) => index - from - arcs <= 1 && index - from < MaxArcs;

        static int Column(double metres) => (int)Math.Floor(metres / Cell);

        bool Name(int first, int index, int cell)
        {
            for (int k = cell; k < cell + Runs; k++)
            {
                int run = (int)Cells[k], from = run / (MaxArcs + 1), arcs = run % (MaxArcs + 1);
                bool goesOn = arcs > 0 && from >= first && GoesOn(from, arcs, index);
                if (!goesOn && run != 0) continue;
                Cells[k] = goesOn ? from * (MaxArcs + 1) + index - from + 1 : index * (MaxArcs + 1) + 1;
                return true;
            }
            return false;
        }
    }
}
