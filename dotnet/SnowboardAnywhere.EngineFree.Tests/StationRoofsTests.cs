using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>a lift's station under a shelter the map has stays under its roof and out of its posts, on the real packs</summary>
    public sealed class StationRoofsTests
    {
        sealed class Posts : IBuildingColliders
        {
            public readonly List<(double x, double y)> At = new List<(double, double)>();
            public void Post(double x, double y, double radius, double zBase, double zTop) => At.Add((x, y));
            public void Footprint(double[][] pts, double zBase, double zTop) { }
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("bigsky")]
        public void AShelteredStationStaysUnderItsRoofAndOutOfItsPosts(string pack)
        {
            string file = Path.Combine(Repo.PackDir(pack), "features.json");
            if (!File.Exists(file)) Assert.Ignore($"no {file} (set SBA_PACKS)");
            var f = Features.Parse(File.ReadAllText(file));
            var found = Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts));
            var roofs = new StationRoofs(f, Repo.Contract.BigLodge);
            // the roofs as they are drawn: what faces down in a shelter's mesh
            var shelters = found.Keys.Select(b =>
            {
                var (mesh, posts) = (new MeshBuf(), new Posts());
                new BuildingMesh(f.Buildings, found, posts, Repo.Contract.BigLodge).Extrude(b, mesh);
                var under = Enumerable.Range(0, mesh.idx.Count / 3).Select(t => Enumerable.Range(0, 3).Select(k => mesh.idx[3 * t + k])
                    .ToArray()).Where(t => mesh.nor[3 * t[0] + 2] < -0.5)
                    .Select(t => t.Select(v => new[] { mesh.pos[3 * v], mesh.pos[3 * v + 1], mesh.pos[3 * v + 2] }).ToArray()).ToList();
                return (outline: b.Points, under, posts: posts.At);
            }).ToList();
            Assert.That(shelters.All(s => s.under.Count > 0), "a shelter with no underside");

            int low = 0, checkedVertices = 0, noHut = 0;
            var fails = new List<string>();
            foreach (var feature in f.Lifts.Where(l => l.Stations?.Length > 1))
            {
                var lift = LiftRuntime.Build(feature, (x, y) => double.NaN, Repo.Contract.LiftTowers);
                if (lift.kind == LiftKind.carpet) continue;
                foreach (bool atB in new[] { false, true })
                {
                    var s = LiftKit.Stand(lift, atB, roofs.Over);
                    string what = $"{pack} {feature.Name} {(atB ? "top" : "bottom")} end";
                    if (s.Sheltered) { low++; if (s.HutZ == 0) noHut++; }
                    var m = s.Sheltered ? LiftKit.Sheltered(s.High, s.HutZ) : LiftKit.Station(lift.Station);
                    double above = 0;
                    foreach (var p in m.Pos)
                    {
                        double x = s.X + p.X * s.BackY + p.Z * s.BackX, y = s.Y - p.X * s.BackX + p.Z * s.BackY;
                        foreach (var (outline, under, _) in shelters)
                        {
                            if (!Geom2D.PointInPolygon(outline, x, y)) continue;
                            double roof = Under(under, x, y);
                            if (double.IsInfinity(roof)) continue;
                            checkedVertices++;
                            above = Math.Max(above, s.Z + p.Y - roof);
                        }
                    }
                    if (above > 0) fails.Add($"{what}: {above:F2} m through the roof");
                    if (!s.Sheltered || s.HutZ == 0) continue;
                    foreach (var (px, py) in shelters.SelectMany(q => q.posts))
                    {
                        double dx = px - s.X, dy = py - s.Y, across = dx * s.BackY - dy * s.BackX, along = dx * s.BackX + dy * s.BackY;
                        // the hut's roof is 3 by 2.6 m, a post 0.35
                        if (Math.Abs(across + 1.9) < 1.5 + 0.17 && Math.Abs(along - s.HutZ) < 1.3 + 0.17)
                            fails.Add($"{what}: a post in the hut");
                    }
                }
            }
            TestContext.WriteLine($"{pack}: {shelters.Count} shelters, {low} low stations ({noHut} with no hut), "
                + $"{checkedVertices} vertices");
            Assert.That(checkedVertices, Is.GreaterThan(1000));
            Assert.That(fails, Is.Empty, string.Join("\n", fails));
        }

        /// <summary>the lowest of these triangles straight over or under a point</summary>
        static double Under(List<double[][]> triangles, double x, double y)
        {
            double low = double.PositiveInfinity;
            foreach (var t in triangles)
            {
                double[] a = t[0], b = t[1], c = t[2];
                double area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
                if (Math.Abs(area) < 1e-9) continue;
                double v = ((x - a[0]) * (c[1] - a[1]) - (y - a[1]) * (c[0] - a[0])) / area;
                double w = ((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0])) / area;
                if (v < -1e-9 || w < -1e-9 || v + w > 1 + 1e-9) continue;
                low = Math.Min(low, a[2] + v * (b[2] - a[2]) + w * (c[2] - a[2]));
            }
            return low;
        }
    }
}
