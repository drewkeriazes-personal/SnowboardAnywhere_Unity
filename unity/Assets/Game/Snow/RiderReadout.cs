using System;
using System.Globalization;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// The rider's brake and carve numbers at a still, as TS tools/brakeshot.mjs and carveshot.mjs print them beside each
    /// shot: the board's angle off the travel, the brake's bite and scrape; the edge, its share of the track's full edge,
    /// the turn actually followed, the skid, the slip and the hard carve. SnowTools logs it at every shot.
    /// </summary>
    public static class RiderReadout
    {
        /// <summary>the edge angle at which the track is cut full width (rad, 55 degrees)</summary>
        const double FullEdge = 55 * Math.PI / 180;
        /// <summary>under this speed (m/s) the travel has no direction to measure the board against</summary>
        const double Moving = 0.5;
        /// <summary>the longest radius printed (m): straight running reads as this</summary>
        const double MaxRadius = 999;

        /// <summary>the board's yaw off the direction of travel (degrees, -180..180), or null when barely moving</summary>
        public static double? BoardOffTravel(Rider r) =>
            r.Speed > Moving ? RiderMath.Wrap(r.BoardYaw - Math.Atan2(r.Vx, r.Vy)) * 180 / Math.PI : (double?)null;

        /// <summary>the edge as a share of <see cref="FullEdge"/>, 0..1</summary>
        public static double EdgeShare(Rider r) => Math.Min(1, Math.Abs(r.Edge) / FullEdge);

        /// <summary>the radius of the turn the heading is following (m), capped at <see cref="MaxRadius"/></summary>
        public static double Radius(Rider r) => Math.Min(MaxRadius, r.TurnRadius);

        /// <summary>one log line of every number brakeshot and carveshot print</summary>
        public static string Line(Rider r)
        {
            double? off = BoardOffTravel(r);
            return string.Format(CultureInfo.InvariantCulture,
                "speed {0:F2} m/s, board off travel {1} deg, brake {2:F1} m/s2 side {3} scrape {4:F2}, slope {5:F0} deg; "
                + "edge {6:F0} deg ({7:F2} of full), lateral {8:F2} g, radius {9:F1} m, skid {10:F2}, slip {11:F0} deg, hard {12:F2}, "
                + "short {13:F2}; snow {14}, groomed {15:F2}, powder {16:F2}, chop {17:F2}",
                r.Speed, off.HasValue ? off.Value.ToString("F0", CultureInfo.InvariantCulture) : "none", r.BrakeAcc, r.BrakeSide,
                r.Scrape, r.SlopeDeg, Math.Abs(r.Edge) * 180 / Math.PI, EdgeShare(r), r.LateralG, Radius(r), r.Skid,
                r.Slip * 180 / Math.PI, r.HardCarve, r.CarveShort, r.Snow.kind, r.Surface.Groomed, r.Snow.powder, r.Snow.chop);
        }
    }
}
