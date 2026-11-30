using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>A point in pack coordinates (x east, y north, z up).</summary>
    public sealed class Vec3 { public double x, y, z; }

    public enum LiftKind { chair, gondola, surface, carpet }

    /// <summary>
    /// What the sims read of a lift (sim/LiftLine.ts): the kind, where along the line you board and unload, and the
    /// rideable length, in pack coordinates. The world's lifts build these and answer ILiftNetwork, so the sims never
    /// see a scene object (FEAT-166).
    /// </summary>
    public class LiftLine
    {
        /// <summary>metres along the line from the station node to where you board / unload</summary>
        public const double LOAD_OFFSET = 8;

        public LiftKind kind;
        public double speed;
        /// <summary>how far below the cable the rider sits (chair, gondola floor); surface and carpet put the rider on the snow</summary>
        public double riderDrop;
        /// <summary>cable length from station a to station b</summary>
        public double length;
        /// <summary>across the line, unit (pack x, y)</summary>
        public double[] lateral = new double[2];
        /// <summary>true when station a (curve start) is the lower terminal, so riding up means d: 0 -> length</summary>
        public bool upFromA;
        /// <summary>pack coords of the loading point and the unloading point</summary>
        public double[] bottom = new double[3], top = new double[3];
        /// <summary>distance from the bottom station node of each tower along the line (sorted ascending)</summary>
        public double[] towerUp = new double[0];

        /// <summary>Rideable length between the loading and unloading points.</summary>
        public static double rideLength(LiftLine l) => Math.Max(1, l.length - 2 * LOAD_OFFSET);
    }

    /// <summary>The lifts as the sims ask about them (TS LiftNetwork).</summary>
    public interface ILiftNetwork
    {
        /// <summary>Nearest lift whose loading point is within `maxDist` m of a point, or null.</summary>
        LiftLine nearestBoardable(double x, double y, double maxDist = double.PositiveInfinity);
        /// <summary>FEAT-323: every lift whose loading point is within `maxDist` m of a point, nearest first.</summary>
        IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist);
        double rideLength(LiftLine l);
        /// <summary>Rider position (pack coords) at distance `up` metres from the loading point along the line.</summary>
        Vec3 seatAt(LiftLine l, double up, Vec3 @out);
    }

    /// <summary>The one helper LiftRide takes from world/Buildings.ts.</summary>
    public static class Buildings
    {
        static bool pointInPoly(double[][] pts, double x, double y)
        {
            bool c = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                double xi = pts[i][0], yi = pts[i][1], xj = pts[j][0], yj = pts[j][1];
                if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi)) / (yj - yi) + xi) c = !c;
            }
            return c;
        }

        static double segDist(double x, double y, double[] a, double[] b)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1];
            double t = Math.Max(0, Math.Min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / Js.orElse(dx * dx + dy * dy, 1)));
            return Js.hypot(a[0] + dx * t - x, a[1] + dy * t - y);
        }

        /// <summary>distance from a point to a footprint (0 inside)</summary>
        public static double polyDist(double[][] pts, double x, double y)
        {
            if (pointInPoly(pts, x, y)) return 0;
            double d = double.PositiveInfinity;
            for (int i = 0; i < pts.Length; i++) d = Math.Min(d, segDist(x, y, pts[i], pts[(i + 1) % pts.Length]));
            return d;
        }
    }
}
