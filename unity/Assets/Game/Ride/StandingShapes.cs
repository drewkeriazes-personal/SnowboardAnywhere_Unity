using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>What is built round a place, as the shapes that hide the sky from the snow there (Sky/Model/BuiltShade.cs)</summary>
    public static class StandingShapes
    {
        /// <summary>m from the middle of the picture a shape can still darken a corner of it</summary>
        const double Near = BuiltShadeMap.Width / 2 + 8;

        /// <summary>
        /// The rails and boxes, the feed's posts, people and buildings, and the lifts' towers (x, y, ground, height) near (x, y).
        /// <paramref name="snow"/> is the snow's height, NaN where none is loaded: what stands there is left out and
        /// <paramref name="waiting"/> says to ask again.
        /// </summary>
        public static List<BuiltShape> Round(double x, double y, Func<double, double, double> snow, ColliderFeed feed,
            IReadOnlyList<JibShape> jibs, IEnumerable<double[]> towers, out bool waiting)
        {
            var shapes = new List<BuiltShape>();
            bool missing = false;
            double Over(double px, double py, double top)
            {
                double z = snow(px, py);
                if (double.IsNaN(z)) missing = true;
                return top - z;
            }
            void Add(BuiltShape s)
            {
                if (s != null) shapes.Add(s);
            }
            bool Close(double px, double py) => Math.Max(Math.Abs(px - x), Math.Abs(py - y)) < Near;

            if (jibs != null)
                foreach (var j in jibs)
                    if (j.MaxX > x - Near && j.MinX < x + Near && j.MaxY > y - Near && j.MinY < y + Near) AddJib(j, Add);
            if (feed != null)
            {
                foreach (var p in feed.Posts)
                    if (Close(p[0], p[1])) Add(BuiltShape.Post(p[0], p[1], p[2], Over(p[0], p[1], p[4])));
                foreach (var (points, top) in feed.Blocks)
                    if (Array.Exists(points, p => Close(p[0], p[1])))
                        Add(BuiltShape.Block(points, Array.ConvertAll(points, p => Over(p[0], p[1], top))));
            }
            if (towers != null)
                foreach (var t in towers)
                    if (Close(t[0], t[1])) Add(BuiltShape.Post(t[0], t[1], TowerRadius(t[3]), Over(t[0], t[1], t[2] + t[3])));
            waiting = missing;
            return shapes;
        }

        /// <summary>a lift tower's tube near the snow, thicker the taller it is (Lifts/LiftKit.cs, Tower)</summary>
        static double TowerRadius(double height) => 0.3 + 0.065 * (Math.Clamp(Math.Round((height - 1) / 4.4), 1, 4) - 1);

        /// <summary>a rail as pipes, a box as walls; the shape's own snow is under it, so its heights need no ground</summary>
        static void AddJib(JibShape j, Action<BuiltShape> add)
        {
            var at = new[] { 0, JibShape.StandIn / 2, Math.Min(JibShape.StandIn, j.PlanLength), j.PlanLength };
            if (j.Type == JibType.Rail)
            {
                double r = Math.Max(j.HalfTop, 0.03);
                for (int i = 0; i + 1 < at.Length; i++)
                {
                    j.Point(at[i], 0, out double x0, out double y0);
                    j.Point(at[i + 1], 0, out double x1, out double y1);
                    add(BuiltShape.Pipe(x0, y0, j.StandAt(at[i]) - r, x1, y1, j.StandAt(at[i + 1]) - r, r));
                }
                return;
            }
            var corners = new double[at.Length * 2][];
            var high = new double[corners.Length];
            for (int i = 0; i < at.Length; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    int k = side < 0 ? i : corners.Length - 1 - i;
                    j.Point(at[i], side * j.HalfTop, out double cx, out double cy);
                    (corners[k], high[k]) = (new[] { cx, cy }, j.StandAt(at[i]));
                }
            add(BuiltShape.Block(corners, high));
        }
    }
}
