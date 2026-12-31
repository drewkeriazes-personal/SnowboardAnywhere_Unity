using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>where a building stops the rider: a post (TS Collider.add) or a footprint, counter-clockwise (addFootprint)</summary>
    public interface IBuildingColliders
    {
        void Post(double x, double y, double radius, double zBase, double zTop);
        void Footprint(double[][] pts, double zBase, double zTop);
    }

    /// <summary>
    /// One building's walls, heights and roof as the ride knows them (pack metres), before anything is drawn. Port of the
    /// measures in game/src/world/Buildings.ts extrude: the base sunk below the lowest ground, the eaves over the highest, a
    /// gable over a footprint that fills its rectangle, and a canopy or a lift station's shelter as a roof on posts.
    /// </summary>
    public sealed class BuildingPlan
    {
        const double Sink = 2.5;
        /// <summary>a canopy's post (m)</summary>
        public const double Post = 0.35;
        /// <summary>a lean-to's roof falls this share of its depth, and this much (m) at most</summary>
        const double LeanRise = 2.5, LeanPitch = 0.3;
        /// <summary>a footprint must fill this much of its rectangle to get a pitched roof</summary>
        const double MinFill = 0.72;
        /// <summary>unnamed village blocks bigger than this (m2) keep a flat roof</summary>
        const double FlatBlock = 2500;
        /// <summary>roof pitch as rise over half-span, by style</summary>
        static readonly double[] Pitches = { 0.75, 0.85, 0.8, 0.9, 0.3 };
        /// <summary>eaves brought down to meet a measured ridge stop here (m)</summary>
        const double LowEaves = 3, LeastRise = 0.3;
        /// <summary>
        /// the steepest pitch anyone builds, an A-frame's 60 degrees. A ridge measured higher than that over its walls is the tree
        /// beside a hut, not its roof
        /// </summary>
        static readonly double Steepest = Math.Sqrt(3);
        /// <summary>a yurt's wall (m), and its cone's rise as a share of its radius</summary>
        const double YurtWall = 2.1, YurtRise = 0.55;

        /// <summary>the footprint, counter-clockwise, its closing point dropped</summary>
        public readonly List<double[]> Points;
        /// <summary>the pack's own first corner, which says what square it is in; Points of a clockwise one start elsewhere</summary>
        public readonly double[] Corner;
        public readonly double Bottom, Ground, Top;
        /// <summary>the ridge, or a yurt's tip, over the eaves (m)</summary>
        public readonly double Rise;
        /// <summary>a yurt's radius (m) about <see cref="Middle"/>; 0 for any other building</summary>
        public readonly double Radius;
        public readonly (double x, double y) Middle;
        public readonly BuildingStyle Style;
        public readonly BuildingDress Dress;
        /// <summary>a roof on posts, and one level all over (a lean-to's is tilted, <see cref="RoofAt"/>)</summary>
        public readonly bool Canopy, Flat;
        public readonly RoofBox Box;
        /// <summary>a canopy's posts: where each stands and its top</summary>
        public readonly List<(double x, double y, double top)> Posts = new List<(double, double, double)>();
        /// <summary>a lean-to's way down from its wall, its fall a metre and where along it the fall starts</summary>
        readonly double _leanX, _leanY, _fall, _from;

        public bool LeanTo => _fall > 0;
        public bool Round => Radius > 0;
        public double Height => Top - Ground;

        /// <param name="guessed">the pack has no height of its own, so `height` may give way to `ridge`</param>
        /// <param name="ridge">the roof's measured top over the highest ground (m); unused where no roof could reach it</param>
        public BuildingPlan(List<double[]> points, double[] corner, double area, double lowest, double highest, double height,
            BuildingStyle style, BuildingDress dress, bool named, string kind, Shelter shelter, bool guessed = false, double? ridge = null)
        {
            (Points, Bottom, Ground, Style, Dress) = (points, lowest - Sink, highest, style, dress);
            Corner = corner;
            bool roofOnly = kind == "roof";
            Canopy = roofOnly || shelter != null;
            if (shelter != null && shelter.LeanTo) (_leanX, _leanY, _fall, _from) = Lean(points, shelter.wall);
            Box = new RoofBox(points, area);
            Flat = Canopy && (shelter == null || shelter.LeanTo) || Box.Fill < MinFill
                || style == BuildingStyle.Village && area > FlatBlock && !named || style == BuildingStyle.Utility;
            if (kind == "yurt" && !Canopy) (Middle, Radius, Flat) = (Centre(points), Math.Sqrt(area / Math.PI), false);
            Rise = Round ? Radius * YurtRise : Box.Rise(Pitches[(int)style]);
            if (Round) height = guessed ? YurtWall : Math.Max(YurtWall, height - Rise);
            if (ridge is double r && !Canopy && r - height <= (Flat ? double.PositiveInfinity : Steepest * Box.Half))
            {
                if (Flat) height = Math.Max(LowEaves, r);
                else
                {
                    if (guessed && !Round) height = Math.Max(LowEaves, Math.Min(height, r - Rise));
                    Rise = Math.Max(LeastRise, r - height);
                }
            }
            Top = highest + height;
            if (!Canopy) return;
            foreach (var p in Shelters.CanopyPosts(points))
            {
                // the way in and out along the lift's line stays clear, and a lean-to stands on its open side only
                if (shelter != null && (!shelter.lines.TrueForAll(l =>
                        Math.Abs((p[0] - l.x) * l.uy - (p[1] - l.y) * l.ux) >= Shelters.LINE_CLEAR)
                    || LeanTo && SimBuildings.polyDist(shelter.wall, p[0], p[1]) < Shelters.ATTACH_GAP)) continue;
                Posts.Add((p[0], p[1], RoofAt(p[0], p[1])));
            }
        }

        /// <summary>the roof's height at a point: level, or a lean-to's falling away from the wall it leans on</summary>
        public double RoofAt(double x, double y) => LeanTo ? Top - _fall * (x * _leanX + y * _leanY - _from) : Top;

        /// <summary>the roof's up direction, pack axes</summary>
        public (double x, double y, double z) RoofUp()
        {
            double l = Geom2D.Length(_fall, 1);
            return (_fall * _leanX / l, _fall * _leanY / l, 1 / l);
        }

        /// <summary>what the rider meets: a post a canopy's post, or the whole footprint up to its eaves</summary>
        public void Solid(IBuildingColliders colliders)
        {
            if (!Canopy) { colliders.Footprint(Points.ConvertAll(p => new[] { p[0], p[1] }).ToArray(), Bottom, Top); return; }
            foreach (var (x, y, top) in Posts) colliders.Post(x, y, Post / 2 + 0.05, Bottom, top);
        }

        static (double x, double y) Centre(List<double[]> pts)
        {
            double x = 0, y = 0;
            foreach (var p in pts) { x += p[0] / pts.Count; y += p[1] / pts.Count; }
            return (x, y);
        }

        static (double x, double y, double fall, double from) Lean(List<double[]> pts, double[][] w)
        {
            int n = pts.Count;
            var (cx, cy) = Centre(pts);
            double wx = cx, wy = cy, wd = double.PositiveInfinity;
            for (int i = 0; i < w.Length; i++)
            {
                double[] a = w[i], c = w[(i + 1) % w.Length];
                double dx = c[0] - a[0], dy = c[1] - a[1], l2 = dx * dx + dy * dy;
                double t = Math.Max(0, Math.Min(1, ((cx - a[0]) * dx + (cy - a[1]) * dy) / (l2 > 0 ? l2 : 1)));
                double qx = a[0] + dx * t, qy = a[1] + dy * t, d = Geom2D.Length(cx - qx, cy - qy);
                if (d < wd) { wd = d; wx = qx; wy = qy; }
            }
            double nLen = Geom2D.Length(cx - wx, cy - wy), nl = nLen > 0 ? nLen : 1;
            double lnx = (cx - wx) / nl, lny = (cy - wy) / nl;
            double v0 = double.PositiveInfinity, v1 = double.NegativeInfinity;
            foreach (var p in pts) { double v = p[0] * lnx + p[1] * lny; v0 = Math.Min(v0, v); v1 = Math.Max(v1, v); }
            double depth = Math.Max(1, v1 - v0), rise = Math.Min(LeanRise, depth * LeanPitch);
            return (lnx, lny, rise / depth, v0);
        }
    }
}
