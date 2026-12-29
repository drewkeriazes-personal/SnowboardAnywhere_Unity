using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// Which way the line runs at each point of its cable, and what is placed by it: the ropes to either side and the towers.
    /// TS gives a lift one direction, from station to station, which a straight lift keeps.
    /// </summary>
    public sealed partial class LiftRuntime
    {
        /// <summary>
        /// a bend is rounded from this far before it to this far after (m), and at most this share of the leg on either side, so
        /// two bends never meet. The ride takes 40 degrees in 1.5 s at its usual speed, and the cable passes 2.6 m inside the tower
        /// </summary>
        const double BendReach = 15, BendShare = 0.45;
        /// <summary>the pieces of cable a bend is drawn in; even, so its middle is one of its points</summary>
        const int BendPieces = 12;

        /// <summary>the cable through `pts`, turning at the inner `corners`, each of which is one of them</summary>
        void Run(List<double[]> pts, double[][] corners)
        {
            var flat = new double[pts.Count]; // metres along it on the map
            for (int i = 1; i < flat.Length; i++)
                flat[i] = flat[i - 1] + Geom2D.Length(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]);
            var bends = new double[corners.Length]; // how far along each corner is
            bends[corners.Length - 1] = flat[flat.Length - 1];
            for (int i = 0, c = 1; c < corners.Length - 1; i++)
                if (pts[i][0] == corners[c][0] && pts[i][1] == corners[c][1]) bends[c++] = flat[i];

            var points = new List<double[]>();
            var ways = new List<double[]>();
            var way = LiftBends.Direction(corners[0], corners[1]);
            int next = 0;
            for (int c = 1; c < corners.Length - 1; c++)
            {
                double leg = Math.Min(bends[c] - bends[c - 1], bends[c + 1] - bends[c]), reach = Math.Min(BendReach, BendShare * leg);
                for (; flat[next] < bends[c] - reach; next++) { points.Add(pts[next]); ways.Add(way); }
                var after = LiftBends.Direction(corners[c], corners[c + 1]);
                double[] p = On(pts, flat, bends[c] - reach), q = On(pts, flat, bends[c] + reach);
                for (int k = 0; k <= BendPieces; k++)
                {
                    // a quadratic Bezier on the map, whose tangent turns evenly from one leg to the next; its height is the cable's
                    double t = (double)k / BendPieces, s = 1 - t;
                    double Rounded(int axis) => s * s * p[axis] + 2 * s * t * corners[c][axis] + t * t * q[axis];
                    points.Add(new[] { Rounded(0), Rounded(1), On(pts, flat, bends[c] + reach * (2 * t - 1))[2] });
                    double x = s * way[0] + t * after[0], y = s * way[1] + t * after[1], l = Geom2D.Length(x, y);
                    ways.Add(l > 1e-9 ? new[] { x / l, y / l } : way); // a line that doubles straight back has no way between
                }
                while (flat[next] <= bends[c] + reach) next++;
                way = after;
            }
            for (; next < pts.Count; next++) { points.Add(pts[next]); ways.Add(way); }
            (curve, along) = (points.ToArray(), ways.ToArray());
            Measure();
        }

        /// <summary>the point `at` m along pts on the map</summary>
        static double[] On(List<double[]> pts, double[] flat, double at)
        {
            int i = 0;
            while (i < flat.Length - 2 && flat[i + 1] <= at) i++;
            double t = (at - flat[i]) / Math.Max(1e-9, flat[i + 1] - flat[i]);
            double[] a = pts[i], b = pts[i + 1];
            return new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };
        }

        /// <summary>the way the line goes up where it loads, unit (pack x, y)</summary>
        public (double x, double y) UpAtBottom =>
            upFromA ? (along[0][0], along[0][1]) : (-along[along.Length - 1][0], -along[along.Length - 1][1]);

        /// <summary>`off` m to the right of the cable's point i, on the way from station a to b (pack x, y, z)</summary>
        public (double x, double y, double z) Beside(int i, double off) =>
            (curve[i][0] + along[i][1] * off, curve[i][1] - along[i][0] * off, curve[i][2]);

        /// <summary>
        /// The point of rope `side` d m along the cable from station a, into o (pack x, y, z), and the way the line runs there
        /// from station a to b (not quite unit in a bend). It runs straight between the points the ropes are drawn through.
        /// </summary>
        public (double x, double y) OnRope(double d, int side, double[] o)
        {
            int lo = 0, hi = cum.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (cum[mid] <= d) lo = mid; else hi = mid; }
            double t = (d - cum[lo]) / Math.Max(1e-6, cum[hi] - cum[lo]), off = RopeAt(side);
            for (int k = 0; k < 3; k++) o[k] = curve[lo][k] + (curve[hi][k] - curve[lo][k]) * t;
            double[] a = along[lo], b = along[hi];
            double x = a[0] + (b[0] - a[0]) * t, y = a[1] + (b[1] - a[1]) * t;
            o[0] += y * off;
            o[1] -= x * off;
            return (x, y);
        }

        /// <summary>the cable's point nearest a tower: its own, but at a bend, where the cable is rounded off inside it</summary>
        int Nearest(double[] tower)
        {
            int best = 0;
            double away = double.PositiveInfinity;
            for (int i = 0; i < curve.Length; i++)
            {
                double d = Geom2D.Length(curve[i][0] - tower[0], curve[i][1] - tower[1]);
                if (d < away) (away, best) = (d, i);
            }
            return best;
        }

        /// <summary>how far along the cable from station a a tower is (m), on the length the carriers run on</summary>
        public double AlongCable(double[] tower) => cum[Nearest(tower)];

        /// <summary>how far up the cable from the bottom station a tower is (m)</summary>
        double AlongFromBottom(double[] tower) => upFromA ? AlongCable(tower) : length - AlongCable(tower);

        /// <summary>where a tower is drawn: under the middle of the ropes (pack x, y, its ground), square to the line there</summary>
        public (double x, double y, double z, double heading) Stand(double[] tower)
        {
            int i = Nearest(tower);
            var (x, y, _) = Beside(i, Middle);
            return (x, y, tower[2], Math.Atan2(along[i][0], along[i][1]));
        }
    }
}
