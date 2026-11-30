using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>an end station on a lift's line: where it is and the unit direction of the line</summary>
    public struct StationLine { public double x, y, ux, uy; }

    /// <summary>how a lift station building is drawn: a pavilion, or a lean-to against `wall` (TS Shelter)</summary>
    public sealed class Shelter
    {
        public List<StationLine> lines;
        /// <summary>the bigger building's outline a lean-to leans on; null for a pavilion</summary>
        public double[][] wall;
        public bool LeanTo => wall != null;
    }

    /// <summary>
    /// FEAT-442 (U-53): TS Buildings.ts stationShelters and canopyPosts. FEAT-323: a footprint within STATION_NEAR m of a
    /// lift's end station and no bigger than STATION_MAX_M2 (STATION_NAMED_M2 when its name says station) is an open
    /// shelter: a pavilion, or against a bigger building's wall (within ATTACH_GAP m) a lean-to. The lifts themselves are
    /// U-52's; only their stations are read here, from the pack's features.
    /// </summary>
    public static class Shelters
    {
        public const double STATION_NEAR = 2, STATION_MAX_M2 = 1000, STATION_NAMED_M2 = 2500, ATTACH_GAP = 1.5, LINE_CLEAR = 2.5;
        static readonly Regex StationName = new Regex("station|gondola|tram|lift|express|chair|bahn|terminal", RegexOptions.IgnoreCase);
        /// <summary>BUG-045: canopy posts go at corners turning more than POST_TURN (radians), no closer than POST_GAP (m)</summary>
        const double POST_TURN = 30 * Math.PI / 180, POST_GAP = 3;

        public static double Js.hypot(double x, double y) => Math.Sqrt(x * x + y * y);

        /// <summary>twice the signed shoelace area: positive for a counter-clockwise footprint</summary>
        public static double SignedArea2(IReadOnlyList<double[]> pts)
        {
            double a = 0;
            for (int i = 0; i < pts.Count; i++) { double[] p = pts[i], q = pts[(i + 1) % pts.Count]; a += p[0] * q[1] - q[0] * p[1]; }
            return a;
        }

        static double AreaOf(BuildingFeature b) => Math.Abs(SignedArea2(b.Points)) / 2;

        /// <summary>distance between two footprints' outlines (0 when one has a corner inside the other)</summary>
        static double PolyGap(double[][] p, double[][] q)
        {
            double d = double.PositiveInfinity;
            foreach (var v in p) d = Math.Min(d, SimBuildings.polyDist(q, v[0], v[1]));
            foreach (var v in q) d = Math.Min(d, SimBuildings.polyDist(p, v[0], v[1]));
            return d;
        }

        /// <summary>both end stations of every lift with two or more stations, with the line's direction</summary>
        public static List<StationLine> Stations(IEnumerable<LiftFeature> lifts)
        {
            var o = new List<StationLine>();
            foreach (var l in lifts)
            {
                if (l.Stations == null || l.Stations.Length < 2) continue;
                double[] a = l.Stations[0], z = l.Stations[l.Stations.Length - 1];
                double d = Js.orElse(Js.hypot(z[0] - a[0], z[1] - a[1]), 1);
                double ux = (z[0] - a[0]) / d, uy = (z[1] - a[1]) / d;
                o.Add(new StationLine { x = a[0], y = a[1], ux = ux, uy = uy });
                o.Add(new StationLine { x = z[0], y = z[1], ux = ux, uy = uy });
            }
            return o;
        }

        /// <summary>which buildings are lift station shelters, and how each is drawn</summary>
        public static Dictionary<BuildingFeature, Shelter> Find(IReadOnlyList<BuildingFeature> buildings, IReadOnlyList<StationLine> stations)
        {
            var o = new Dictionary<BuildingFeature, Shelter>();
            foreach (var b in buildings)
            {
                if (b.Points.Length < 3) continue;
                var lines = new List<StationLine>();
                foreach (var s in stations) if (SimBuildings.polyDist(b.Points, s.x, s.y) <= STATION_NEAR) lines.Add(s);
                if (lines.Count == 0) continue;
                double area = AreaOf(b);
                if (area > (!string.IsNullOrEmpty(b.Name) && StationName.IsMatch(b.Name) ? STATION_NAMED_M2 : STATION_MAX_M2)) continue;
                double[][] wall = null;
                foreach (var w in buildings)
                {
                    if (w == b || w.Points.Length < 3 || o.ContainsKey(w) || AreaOf(w) <= area) continue;
                    if (Math.Abs(w.Points[0][0] - b.Points[0][0]) > 600 || Math.Abs(w.Points[0][1] - b.Points[0][1]) > 600) continue;
                    if (PolyGap(b.Points, w.Points) < ATTACH_GAP) { wall = w.Points; break; }
                }
                o[b] = new Shelter { lines = lines, wall = wall };
            }
            return o;
        }

        /// <summary>
        /// BUG-045: where a canopy's posts stand. Only real corners get one; a round or smooth outline gets about six,
        /// evenly spaced.
        /// </summary>
        public static List<double[]> CanopyPosts(IReadOnlyList<double[]> pts)
        {
            int n = pts.Count;
            var o = new List<double[]>();
            for (int i = 0; i < n; i++)
            {
                double[] a = pts[(i + n - 1) % n], p = pts[i], c = pts[(i + 1) % n];
                double t = Math.Abs(Math.Atan2((p[0] - a[0]) * (c[1] - p[1]) - (p[1] - a[1]) * (c[0] - p[0]), (p[0] - a[0]) * (c[0] - p[0]) + (p[1] - a[1]) * (c[1] - p[1])));
                if (t < POST_TURN) continue;
                if (o.Count == 0 || Js.hypot(p[0] - o[o.Count - 1][0], p[1] - o[o.Count - 1][1]) >= POST_GAP) o.Add(p);
            }
            if (o.Count > 1 && Js.hypot(o[0][0] - o[o.Count - 1][0], o[0][1] - o[o.Count - 1][1]) < POST_GAP) o.RemoveAt(o.Count - 1);
            if (o.Count >= 3) return o;
            double perim = 0;
            for (int i = 0; i < n; i++) perim += Js.hypot(pts[(i + 1) % n][0] - pts[i][0], pts[(i + 1) % n][1] - pts[i][1]);
            double spacing = Math.Max(POST_GAP, perim / 6), run = 0;
            var even = new List<double[]> { pts[0] };
            for (int i = 1; i < n; i++)
            {
                run += Js.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]);
                if (run >= spacing) { even.Add(pts[i]); run = 0; }
            }
            var last = even[even.Count - 1];
            if (even.Count > 3 && Js.hypot(last[0] - pts[0][0], last[1] - pts[0][1]) < spacing / 2) even.RemoveAt(even.Count - 1);
            return even.Count >= 3 ? even : new List<double[]>(pts);
        }
    }
}
