using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>A place on a ski line, and the arc on from it to the next.</summary>
    public readonly struct SkiLinePoint
    {
        /// <summary>pack metres</summary>
        public readonly float X, Y;
        /// <summary>m the middle of the arc to the next point stands left of the straight one</summary>
        public readonly float Bow;
        /// <summary>the groove's width here, 1 a rider's own</summary>
        public readonly float Width;

        public SkiLinePoint(double x, double y, double bow, double width)
        {
            X = (float)x; Y = (float)y; Bow = (float)bow; Width = (float)width;
        }
    }

    /// <summary>One rider's track of the day.</summary>
    public sealed class SkiLine
    {
        /// <summary>the share of the day's lines there before this one, 0 to 1</summary>
        public readonly double Rank;
        /// <summary>a way across the top of a face, ridden by all who drop in from it</summary>
        public readonly bool Traverse;
        public readonly List<SkiLinePoint> Points = new List<SkiLinePoint>();

        public SkiLine(double rank, bool traverse)
        {
            Rank = rank;
            Traverse = traverse;
        }
    }
}
