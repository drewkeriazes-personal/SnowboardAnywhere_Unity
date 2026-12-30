using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The smoothest way down a line past what stands on it: a shortest path over places <see cref="Step"/> m apart down the line and
    /// <see cref="Across"/> m apart across it, that pays for each change of direction and for being off the line. Solved once from
    /// the bottom up, so every place knows the best way on from it.
    /// </summary>
    sealed class WayFinder
    {
        /// <summary>
        /// between places down and across the line (m). One change of direction is Across over Step squared: a 30 m turn, 0.33 g at 10 m/s
        /// </summary>
        public const double Step = 3, Across = 0.3;
        /// <summary>
        /// how far off the line it looks (places each side: 18 m), and the steepest it crosses (places a step: 22 degrees)
        /// </summary>
        public const int Side = 60, Steep = 4;
        const int Wide = 2 * Side + 1, Ways = 2 * Steep + 1, Cell = Wide * Ways;
        /// <summary>what a change of direction costs, and each place off the line for each step it lasts</summary>
        const float Turn = 1, Off = 0.02f;
        const sbyte Done = 2, None = 3;

        readonly bool[] _open;
        readonly float[] _price;
        readonly float[] _cost;
        /// <summary>the change of direction to make next: -1 to 1, or Done or None</summary>
        readonly sbyte[] _next;

        public int Count { get; }

        /// <summary>
        /// `open`: whether a place (the step down the line, the places right of it) can be ridden; `price`: what it costs to
        /// </summary>
        public WayFinder(int count, Func<int, int, bool> open, Func<int, int, double> price)
        {
            Count = count;
            _open = new bool[count * Wide];
            _price = new float[count * Wide];
            for (int i = 0; i < count; i++)
                for (int o = -Side; o <= Side; o++)
                {
                    int at = i * Wide + o + Side;
                    _open[at] = open(i, o);
                    if (_open[at]) _price[at] = (float)price(i, o);
                }
            _cost = new float[count * Cell];
            _next = new sbyte[count * Cell];
        }

        static int At(int i, int o, int slope) => i * Cell + (o + Side) * Ways + slope + Steep;

        /// <summary>
        /// Solves for ways that end on `main` (a place for each step; null: the line itself), going its way, where `done` says; and,
        /// `toTheEnd`, for ones that reach the last step anywhere.
        /// </summary>
        public void Solve(Func<int, bool> done, bool toTheEnd, IReadOnlyList<int> main = null)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                int on = main?[i] ?? 0, along = main != null && i > 0 ? on - main[i - 1] : 0;
                bool ends = done(i);
                for (int o = -Side; o <= Side; o++)
                {
                    bool open = _open[i * Wide + o + Side];
                    for (int slope = -Steep; slope <= Steep; slope++)
                    {
                        float least = float.PositiveInfinity;
                        sbyte next = None;
                        if (open && ends && o == on && slope == along) { least = 0; next = Done; }
                        else if (open && i == Count - 1) { if (toTheEnd) { least = Off * Math.Abs(o); next = Done; } }
                        else if (open)
                            for (sbyte turn = -1; turn <= 1; turn++)
                            {
                                int to = slope + turn, there = o + to;
                                if (Math.Abs(to) > Steep || Math.Abs(there) > Side) continue;
                                float cost = _cost[At(i + 1, there, to)] + Turn * Math.Abs(turn) + Off * Math.Abs(there)
                                    + _price[(i + 1) * Wide + there + Side];
                                // straight on wins a tie, so nobody wiggles for nothing
                                if (cost < least || (cost == least && turn == 0 && next != None)) { least = cost; next = turn; }
                            }
                        int at = At(i, o, slope);
                        _cost[at] = least;
                        _next[at] = next;
                    }
                }
            }
        }

        /// <summary>what the way on costs from here, riding along the line; infinite when there is none</summary>
        public double Cost(int i, int o) => i >= 0 && i < Count && Math.Abs(o) <= Side ? _cost[At(i, o, 0)] : double.PositiveInfinity;

        /// <summary>the way on from here: its place at each step, to where it ends; null when there is none</summary>
        public List<int> Way(int i, int o)
        {
            if (double.IsPositiveInfinity(Cost(i, o))) return null;
            var way = new List<int>();
            for (int slope = 0; ; i++)
            {
                way.Add(o);
                sbyte next = _next[At(i, o, slope)];
                if (next == Done) return way;
                slope += next;
                o += slope;
            }
        }

        /// <summary>
        /// `way`, one value a step from step `from`, read `s` m down the line: a quadratic B-spline, so the rider turns evenly where
        /// the steps have corners; it goes on level past both ends
        /// </summary>
        public static double Between(IReadOnlyList<double> way, int from, double s)
        {
            double At(int k) => way[Math.Max(0, Math.Min(way.Count - 1, k))];
            double u = s / Step - from;
            int i = (int)Math.Round(u);
            double t = u - i;
            return At(i - 1) * (0.5 - t) * (0.5 - t) / 2 + At(i) * (0.75 - t * t) + At(i + 1) * (0.5 + t) * (0.5 + t) / 2;
        }
    }
}
