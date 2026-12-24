using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    public sealed partial class TreeLines
    {
        /// <summary>
        /// How high a side hit can pile before its foot reaches the next line's trench. Where two lines run a few metres
        /// apart, the snow one line throws out lands on the other's rim and its riders scrape it off, so no pile builds
        /// there; a pile pressed against that rim would sink into the other trench as a face steeper than 40 degrees.
        /// </summary>
        sealed class Room
        {
            /// <summary>a bend's own line is not "the next line" within this arc length, m</summary>
            const double SELF_ARC = 30;
            readonly List<Plan> plans;
            readonly List<int> segPlan = new List<int>(), segAt = new List<int>();
            readonly List<double> segS = new List<double>();
            readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
            /// <summary>whose segClosest scratch the queries use</summary>
            readonly TreeLines lines;

            public Room(TreeLines lines, List<Plan> plans)
            {
                this.lines = lines; this.plans = plans;
                double widest = 0;
                foreach (var p in plans) foreach (double w in p.w) widest = Math.Max(widest, w);
                // a pile's widest footprint past its line's rim, and the rims either side
                double pad = 2 * (widest + TRENCH_WALL) + BERM_W + PILE_W * PILE_CAP;
                for (int li = 0; li < plans.Count; li++)
                {
                    var p = plans[li];
                    double s = 0;
                    for (int i = 0; i + 1 < p.x.Count; i++)
                    {
                        segPlan.Add(li); segAt.Add(i); segS.Add(s);
                        AddToGrid(grid, segAt.Count - 1, p.x[i], p.y[i], p.x[i + 1], p.y[i + 1], pad, GRID);
                        s += Geom2D.Length(p.x[i + 1] - p.x[i], p.y[i + 1] - p.y[i]);
                    }
                }
            }

            /// <summary>
            /// the highest pile, m, that line `li` (at arc length `s`, point (x, y), its trench rim `rim` m out) can raise
            /// towards (nx, ny) before its berm's foot meets another line's trench rim
            /// </summary>
            public double PileRoom(int li, double s, double x, double y, double nx, double ny, double rim)
            {
                if (!grid.TryGetValue(key(x, y, GRID), out var ids)) return double.PositiveInfinity;
                double gap = double.PositiveInfinity;
                foreach (int id in ids)
                {
                    int pi = segPlan[id], at = segAt[id];
                    if (pi == li && Math.Abs(segS[id] - s) < SELF_ARC) continue;
                    var q = plans[pi];
                    double d = Math.Sqrt(lines.segClosest(x, y, q.x[at], q.y[at], q.x[at + 1], q.y[at + 1]));
                    double otherRim = q.w[at] + TRENCH_WALL;
                    // only a trench on the pile's side, or one this point is already in
                    if (d >= otherRim && -lines.segEx * nx - lines.segEy * ny <= 0) continue;
                    gap = Math.Min(gap, d - otherRim);
                }
                return Math.Max(0, (gap - rim - BERM_W) / PILE_W);
            }
        }
    }
}
