using System;
using System.Collections.Generic;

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
            int points = 0;
            foreach (var line in lines)
            {
                points += line.Points.Count;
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
            foreach (var line in lines)
            {
                for (int k = 0; k < line.Points.Count; k++)
                {
                    var p = line.Points[k];
                    int at = (first + k) * 4;
                    Points[at] = (float)(p.X - MinX);
                    Points[at + 1] = (float)(p.Y - MinY);
                    Points[at + 2] = p.Bow;
                    Points[at + 3] = (float)(Math.Round(p.Width * WidthSteps) + Math.Min(0.999, line.Rank));
                    if (k + 1 < line.Points.Count) Dropped += Name(first, first + k, p, line.Points[k + 1]);
                }
                first += line.Points.Count;
            }
        }

        /// <summary>
        /// the arc from point <paramref name="index"/>, of the line that starts at <paramref name="first"/>, into every cell it
        /// comes near; how many were full
        /// </summary>
        int Name(int first, int index, SkiLinePoint a, SkiLinePoint b)
        {
            var (west, east, south, north) = Near(a, b, MinX, MinY);
            int full = 0;
            for (int row = Math.Max(0, south); row <= Math.Min(Height - 1, north); row++)
                for (int col = Math.Max(0, west); col <= Math.Min(Width - 1, east); col++)
                    if (!Name(first, index, (row * Width + col) * Runs)) full++;
            return full;
        }

        /// <summary>the columns and rows of cells the arc from a to b comes near, in a grid with its corner at (minX, minY)</summary>
        public static (int West, int East, int South, int North) Near(SkiLinePoint a, SkiLinePoint b, double minX, double minY)
        {
            double near = Reach + Math.Abs(a.Bow);
            return (Column(Math.Min(a.X, b.X) - near - minX), Column(Math.Max(a.X, b.X) + near - minX),
                Column(Math.Min(a.Y, b.Y) - near - minY), Column(Math.Max(a.Y, b.Y) + near - minY));
        }

        static int Column(double metres) => (int)Math.Floor(metres / Cell);

        bool Name(int first, int index, int cell)
        {
            for (int k = cell; k < cell + Runs; k++)
            {
                int run = (int)Cells[k], from = run / (MaxArcs + 1), arcs = run % (MaxArcs + 1);
                // a turn that swings out of the cell and back is one stretch
                bool goesOn = arcs > 0 && from >= first && index - from < MaxArcs;
                if (!goesOn && run != 0) continue;
                Cells[k] = goesOn ? from * (MaxArcs + 1) + index - from + 1 : index * (MaxArcs + 1) + 1;
                return true;
            }
            return false;
        }
    }
}
