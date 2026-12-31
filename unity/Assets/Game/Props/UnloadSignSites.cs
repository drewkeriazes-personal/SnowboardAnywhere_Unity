using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// What an unload sign is fixed to: a lift tower on the side with no ladder, one whose ladder it stands in front of, a mast of
    /// its own as high as the riders, or a low post at the spot where they get off
    /// </summary>
    public enum UnloadSignMount { Tower, OverLadder, Mast, Post }

    /// <summary>where one stands (pack metres), the way its readers travel (radians clockwise from north) and the cable over it</summary>
    public readonly struct UnloadSignSpot
    {
        public readonly UnloadSignMount Mount;
        public readonly double X, Y, Heading, Cable;

        public UnloadSignSpot(UnloadSignMount mount, double x, double y, double heading, double cable)
        {
            (Mount, X, Y, Heading, Cable) = (mount, x, y, heading, cable);
        }

        /// <summary>it has a foot in the snow; one on a tower has none of its own</summary>
        public bool OnSnow => Mount == UnloadSignMount.Mast || Mount == UnloadSignMount.Post;
    }

    /// <summary>
    /// Where a chairlift's unload signs go. "Prepare to unload" and "tips up" share the last tower that is far enough ahead, or a
    /// mast where no tower is; "unload here" is on a post at the unloading spot. Colorado asks for 50 ft of warning (C.R.S.
    /// 33-44-106). A mast or post stands between the ropes, where no carrier goes, or outside the up rope when a tower or another
    /// lift is in the way.
    /// </summary>
    public static class UnloadSignSites
    {
        /// <summary>
        /// how far before the unloading spot the warning may be on a tower (m): the least is the law's 50 ft, the most about six
        /// seconds of the game's sped-up ride
        /// </summary>
        public const double Least = 15, Most = 60;
        /// <summary>half the widest sign (m): the tower's tube is as wide, so chairs that clear it clear the sign</summary>
        public const double HalfWide = 0.3;
        /// <summary>between a sign and a chair passing it (m): on a tower what its tube leaves, more where there is a choice</summary>
        const double TowerGap = 0.04, Gap = 0.1;
        /// <summary>where a mast is tried, nearest first (m along the cable, so on the steepest lift still 15 m on the map)</summary>
        static readonly double[] MastBacks = { 22, 30, 40, 50 };
        /// <summary>a tower from this far before the unloading spot to this far after it hides a board between the ropes (m)</summary>
        const double HidesBefore = 10, HidesAfter = 2;
        /// <summary>room asked for between a sign and another lift's carriers (m)</summary>
        const double Clear = 0.3;

        /// <summary>the signs of `lift`, the first the riders come to first; none unless it is a chairlift</summary>
        /// <param name="all">every lift of the resort</param>
        public static List<UnloadSignSpot> Of(LiftRuntime lift, IEnumerable<LiftRuntime> all)
        {
            var signs = new List<UnloadSignSpot>();
            if (lift.kind != LiftKind.chair) return signs;
            var others = all.Where(o => o != lift).ToList();
            double spot = LiftLine.LOAD_OFFSET + lift.RideLength;
            if (OnTower(lift, spot) is UnloadSignSpot tower) signs.Add(tower);
            else
            {
                // a line too short for the warning has only the sign at its end
                var masts = MastBacks.Where(back => spot - back > LiftLine.LOAD_OFFSET)
                    .SelectMany(back => Across(lift, true).Select(across => At(lift, spot - back, across, UnloadSignMount.Mast))).ToList();
                if (masts.Count > 0) signs.Add(Clearest(masts, others));
            }
            bool hidden = lift.towers.Any(t => spot - Up(lift, t) is double before && before > -HidesAfter && before < HidesBefore);
            signs.Add(Clearest(Across(lift, !hidden).Select(across => At(lift, spot, across, UnloadSignMount.Post)).ToList(), others));
            return signs;
        }

        /// <summary>the nearest tower that gives enough warning, where the chairs clear a sign as wide as its tube; null: none</summary>
        static UnloadSignSpot? OnTower(LiftRuntime lift, double spot)
        {
            if (!Between(lift)) return null;
            var end = At(lift, spot, Middle(lift), UnloadSignMount.Post);
            UnloadSignSpot? best = null;
            double nearest = Most;
            foreach (var t in lift.towers)
            {
                double up = Up(lift, t), before = spot - up;
                if (before < Least || before > nearest || up <= LiftLine.LOAD_OFFSET) continue;
                var (x, y, z, heading) = lift.Stand(t);
                if (Geom2D.Length(x - end.X, y - end.Y) < Least) continue; // a steep cable is longer than its ground
                nearest = before;
                // a tower's ladder is on its b side (LiftKit.Tower), where riders going from b to a come from
                best = lift.upFromA ? new UnloadSignSpot(UnloadSignMount.Tower, x, y, heading, z + t[3])
                    : new UnloadSignSpot(UnloadSignMount.OverLadder, x, y, heading + Math.PI, z + t[3]);
            }
            return best;
        }

        /// <summary>do chairs on both ropes pass clear of a sign between them?</summary>
        static bool Between(LiftRuntime lift) => lift.gauge / 2 - LiftRuntime.ChairWidth(lift.seats) / 2 >= HalfWide + TowerGap;

        /// <summary>how far to the riders' right of the line the middle of its ropes is (m)</summary>
        static double Middle(LiftRuntime lift) => lift.lateralOff - lift.gauge / 2;

        /// <summary>how far to the riders' right of the line a sign may stand (m), best first</summary>
        static IEnumerable<double> Across(LiftRuntime lift, bool between)
        {
            if (between && Between(lift)) yield return Middle(lift);
            yield return lift.lateralOff + LiftRuntime.ChairWidth(lift.seats) / 2 + Gap + HalfWide;
        }

        /// <summary>how far up the cable from the bottom a tower is (m)</summary>
        static double Up(LiftRuntime lift, double[] tower) => lift.upFromA ? lift.AlongCable(tower) : lift.length - lift.AlongCable(tower);

        static UnloadSignSpot At(LiftRuntime lift, double up, double across, UnloadSignMount mount)
        {
            int side = lift.upFromA ? 1 : -1;
            var on = new double[3];
            var (x, y) = lift.OnRope(lift.upFromA ? up : lift.length - up, side, on);
            double k = side / Math.Max(1e-9, Geom2D.Length(x, y)), east = x * k, north = y * k, off = across - lift.lateralOff;
            return new UnloadSignSpot(mount, on[0] + north * off, on[1] - east * off, Math.Atan2(east, north), on[2]);
        }

        /// <summary>the first spot clear of every other lift, else the one with the most room</summary>
        static UnloadSignSpot Clearest(IReadOnlyList<UnloadSignSpot> spots, IReadOnlyList<LiftRuntime> others)
        {
            var (best, most) = (spots[0], double.NegativeInfinity);
            foreach (var s in spots)
            {
                double room = others.Select(o => Room(o, s.X, s.Y)).DefaultIfEmpty(double.PositiveInfinity).Min();
                if (room >= Clear) return s;
                if (room > most) (best, most) = (s, room);
            }
            return best;
        }

        /// <summary>from a sign at (x, y) to a lift's carriers and stations on the map (m), under 0 inside them</summary>
        public static double Room(LiftRuntime lift, double x, double y)
        {
            double carrier = lift.kind == LiftKind.chair ? LiftRuntime.ChairWidth(lift.seats) : lift.kind == LiftKind.gondola
                ? LiftRuntime.CABIN_W : 1;
            double line = double.PositiveInfinity;
            var c = lift.curve;
            for (int i = 0; i + 1 < c.Length; i++)
            {
                var (p, q) = (lift.Beside(i, lift.Middle), lift.Beside(i + 1, lift.Middle));
                line = Math.Min(line, Geom2D.SegDist(x, y, p.x, p.y, q.x, q.y));
            }
            double room = line - lift.gauge / 2 - carrier / 2;
            if (lift.kind == LiftKind.chair || lift.kind == LiftKind.gondola)
            {
                var (length, width) = LiftRuntime.StationSize(lift.Station);
                foreach (int i in new[] { 0, c.Length - 1 })
                {
                    var (sx, sy, _) = lift.Beside(i, lift.Middle);
                    double dx = lift.along[i][0] * length / 2, dy = lift.along[i][1] * length / 2;
                    room = Math.Min(room, Geom2D.SegDist(x, y, sx - dx, sy - dy, sx + dx, sy + dy) - width / 2);
                }
            }
            return room - HalfWide;
        }
    }
}
