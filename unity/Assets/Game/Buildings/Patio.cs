using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>a level timber deck with picnic tables on it, drawn into its cell's mesh and solid as it is drawn</summary>
    public sealed class Patio
    {
        const double Sink = 2.5, Edge = 0.2;
        /// <summary>tables stand this far apart, and this far in from the deck's edge and any wall (m)</summary>
        const double Every = 3, Clear = 1.5;
        /// <summary>half a table's length, and its top over the deck (m)</summary>
        const double Half = 0.9, High = 0.75;
        static readonly Float3 Up = new Float3(0, 1, 0);
        static readonly Coat Boards = Coat.Of(Surface.Timber, "#7a6a58"), Rim = Coat.Of(Surface.Timber, "#5b4434"),
            Wood = Coat.Of(Surface.Timber, "#84592f");

        /// <summary>the outline, counter-clockwise</summary>
        public readonly List<double[]> Points;
        public readonly double Bottom, Top;
        /// <summary>the middle of each table; all lie along <see cref="Along"/></summary>
        public readonly List<double[]> Tables = new List<double[]>();
        public readonly (double x, double y) Along;

        public Patio(PatioFeature f, IReadOnlyList<BuildingPlan> buildings)
        {
            Points = new List<double[]>(f.Points);
            if (Shelters.SignedArea2(Points) < 0) Points.Reverse();
            (Bottom, Top) = (f.ZBase - Sink, f.Z ?? f.ZMax);
            var box = new RoofBox(Points, 1);
            Along = box.Along;
            int Fit(double room) => Math.Max(0, (int)Math.Floor((room - 2 * Clear) / Every) + 1);
            int n = Fit(box.U1 - box.U0), rows = Fit(box.V1 - box.V0);
            for (int i = 0; i < n; i++)
                for (int k = 0; k < rows; k++)
                {
                    var at = box.At((box.U0 + box.U1) / 2 + (i - (n - 1) / 2.0) * Every, box.Mid + (k - (rows - 1) / 2.0) * Every);
                    if (Geom2D.PointInPolygon(Points.ToArray(), at[0], at[1]) && Rimmed(Points, at) >= Clear && Free(buildings, at)) Tables.Add(at);
                }
        }

        /// <summary>how far a point is from the outline, inside it or out</summary>
        static double Rimmed(List<double[]> pts, double[] at)
        {
            double d = double.PositiveInfinity;
            for (int i = 0; i < pts.Count; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % pts.Count];
                d = Math.Min(d, Geom2D.SegDist(at[0], at[1], a[0], a[1], c[0], c[1]));
            }
            return d;
        }

        static bool Free(IReadOnlyList<BuildingPlan> buildings, double[] at)
        {
            foreach (var b in buildings)
                if (Math.Abs(b.Corner[0] - at[0]) < 200 && Math.Abs(b.Corner[1] - at[1]) < 200
                    && SimBuildings.polyDist(b.Points.ToArray(), at[0], at[1]) < Clear) return false;
            return true;
        }

        /// <summary>the deck to stand on, and each table as two posts</summary>
        public void Solid(IBuildingColliders colliders)
        {
            colliders.Footprint(Points.ConvertAll(p => new[] { p[0], p[1] }).ToArray(), Bottom, Top);
            foreach (var t in Tables)
                foreach (double s in new[] { -0.4, 0.4 }) colliders.Post(t[0] + Along.x * s, t[1] + Along.y * s, 0.6, Top, Top + High);
        }

        public void Draw(BuiltMesh m, (double x, double y, double z) origin)
        {
            Float3 At(double[] p, double z) => new Float3((float)(p[0] - origin.x), (float)(z - origin.z), (float)(p[1] - origin.y));
            Float3 along = new Float3((float)Along.x, 0, (float)Along.y), across = BuiltMesh.Cross(Up, along);
            int first = m.Pos.Count;
            foreach (var p in Points)
            {
                var v = At(p, Top);
                m.Vert(v, Up, BuiltMesh.Dot(v, along), BuiltMesh.Dot(v, across), Boards);
            }
            var tris = Earcut.Triangulate(Points);
            for (int t = 0; t < tris.Count; t += 3) m.Face(first + tris[t], first + tris[t + 1], first + tris[t + 2]);
            for (int i = 0; i < Points.Count; i++)
            {
                double[] a = Points[i], c = Points[(i + 1) % Points.Count];
                Float3 a1 = At(a, Top), c1 = At(c, Top), side = BuiltMesh.Cross(Up, c1 - a1) * -1f, lip = Up * (float)-Edge;
                m.Quad(a1, c1, c1 + lip, a1 + lip, side, c1 - a1, Rim);
                m.Quad(a1 + lip, c1 + lip, At(c, Bottom), At(a, Bottom), side, c1 - a1, Boards, 0, 0, 0.6, 0.6);
            }
            foreach (var t in Tables) Table(m, At(t, Top), along, across);
        }

        static void Table(BuiltMesh m, Float3 foot, Float3 along, Float3 across)
        {
            void Plank(double side, double high, double wide) =>
                m.Box(foot + across * (float)side + Up * (float)(high - 0.025), along * (float)(2 * Half), Up * 0.05f, across * (float)wide, Wood);
            Plank(0, High, 0.76);
            foreach (int s in new[] { -1, 1 })
            {
                Plank(s * 0.68, 0.45, 0.28);
                var end = foot + along * (float)(s * (Half - 0.25));
                foreach (int k in new[] { -1, 1 })
                    m.Beam(end + across * (k * 0.62f), end + across * (k * 0.22f) + Up * (float)(High - 0.05), 0.09, 0.04, along, Wood);
                m.Beam(end - across * 0.8f + Up * 0.38f, end + across * 0.8f + Up * 0.38f, 0.09, 0.04, along, Wood);
            }
        }
    }
}
