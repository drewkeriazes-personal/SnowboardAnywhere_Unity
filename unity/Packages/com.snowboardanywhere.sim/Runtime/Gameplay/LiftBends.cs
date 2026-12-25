using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Where a lift's line turns between its stations, read off the pack's towers, and what follows from it at its two ends.
    /// Most lifts are straight; a gondola may turn at stations on the way that the pack holds only as towers.
    /// </summary>
    public static class LiftBends
    {
        /// <summary>a tower this near the line between its neighbours is only roughly mapped, not a bend (m)</summary>
        const double Stray = 3;
        /// <summary>a lift is straight unless a part of it runs more than 5 degrees off the line from station to station</summary>
        static readonly double Straight = Math.Cos(5 * Math.PI / 180);

        /// <summary>station a, the towers the line bends at, station b: a straight lift's two stations alone</summary>
        public static double[][] Corners(LiftFeature lift)
        {
            double[] a = lift.Stations[0], b = lift.Stations[lift.Stations.Length - 1];
            var line = new List<double[]> { a };
            if (lift.Towers != null) line.AddRange(lift.Towers);
            line.Add(b);
            var corners = new List<double[]> { a };
            Keep(line, 0, line.Count - 1, corners);
            corners.Add(b);
            var whole = Direction(a, b);
            for (int i = 1; i < corners.Count && corners.Count > 2; i++)
            {
                var leg = Direction(corners[i - 1], corners[i]);
                if (leg[0] * whole[0] + leg[1] * whole[1] < Straight) return corners.ToArray();
            }
            return new[] { a, b };
        }

        /// <summary>Douglas-Peucker: the points of line[from..to] that stray from the line between its ends, in order</summary>
        static void Keep(List<double[]> line, int from, int to, List<double[]> kept)
        {
            double worst = Stray;
            int at = -1;
            for (int i = from + 1; i < to; i++)
            {
                double off = Geom2D.SegDist(line[i][0], line[i][1], line[from][0], line[from][1], line[to][0], line[to][1]);
                if (off > worst) (worst, at) = (off, i);
            }
            if (at < 0) return;
            Keep(line, from, at, kept);
            kept.Add(line[at]);
            Keep(line, at, to, kept);
        }

        /// <summary>the unit direction from p to q (pack x, y); zero when they are one point</summary>
        public static double[] Direction(double[] p, double[] q)
        {
            double x = q[0] - p[0], y = q[1] - p[1], length = Geom2D.Length(x, y), l = length > 0 ? length : 1;
            return new[] { x / l, y / l };
        }

        /// <summary>
        /// Set which way `line` runs and where it loads and unloads: LOAD_OFFSET in from its stations along the cable there. The
        /// two points' heights are the caller's to fill in
        /// </summary>
        public static void SetEnds(LiftLine line, double[][] corners)
        {
            int last = corners.Length - 1;
            double[] a = corners[0], b = corners[last], atA = Direction(a, corners[1]), atB = Direction(corners[last - 1], b);
            double[] nearA = { a[0] + atA[0] * LiftLine.LOAD_OFFSET, a[1] + atA[1] * LiftLine.LOAD_OFFSET, 0 };
            double[] nearB = { b[0] - atB[0] * LiftLine.LOAD_OFFSET, b[1] - atB[1] * LiftLine.LOAD_OFFSET, 0 };
            line.upFromA = a[2] <= b[2];
            (line.bottom, line.top) = line.upFromA ? (nearA, nearB) : (nearB, nearA);
            var atTop = line.upFromA ? atB : atA;
            line.lateral = new[] { atTop[1], -atTop[0] };
        }
    }
}
