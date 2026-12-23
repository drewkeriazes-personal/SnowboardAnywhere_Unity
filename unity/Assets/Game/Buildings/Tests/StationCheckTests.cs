using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Buildings.Tests
{
    /// <summary>
    /// The rules of TS stationcheck.mjs on its made-up resort (no pack), with its labels: a small building over a station
    /// is a pavilion and one against a bigger wall a lean-to, a lodge over a station, a building 9 m off one and ordinary
    /// buildings stay buildings, a big building named as a gondola station is a pavilion; no shelter registers a solid
    /// footprint, no post stands on the lift's line, a lean-to's posts are on its open side and reach its roof, and the
    /// shelter geometry is finite.
    /// </summary>
    public sealed class StationCheckTests
    {
        sealed class Recorder : IBuildingColliders
        {
            public readonly List<double[]> posts = new List<double[]>();
            public readonly List<double[][]> feet = new List<double[][]>();
            public void Post(double x, double y, double r, double b, double t) => posts.Add(new[] { x, y, r, b, t });
            public void Footprint(double[][] pts, double b, double t) => feet.Add(pts);
        }

        static double[][] Rect(double cx, double cy, double w, double h) => new[]
        {
            new[] { cx - w / 2, cy - h / 2 }, new[] { cx + w / 2, cy - h / 2 }, new[] { cx + w / 2, cy + h / 2 }, new[] { cx - w / 2,
                cy + h / 2 },
        };

        static BuildingFeature Bld(double[][] pts, string name = null, double height = 5.5, bool heightDefault = true,
            string kind = "yes") =>
            new BuildingFeature { Points = pts, ZBase = 100, Height = height, HeightDefault = heightDefault, Kind = kind, Name = name };

        static LiftFeature Lift(string name, string type, double[] a, double[] b) =>
            new LiftFeature { Name = name, Type = type, Stations = new[] { a, b }, Towers = new double[0][], Cable = new double[0][] };

        static bool Inside(double[][] pts, double x, double y) =>
            x >= pts.Min(p => p[0]) - 0.01 && x <= pts.Max(p => p[0]) + 0.01 && y >= pts.Min(p => p[1]) - 0.01 && y <= pts.Max(p
                => p[1]) + 0.01;

        [Test]
        public void StationShelters()
        {
            var f = new Features();
            // one lift north from (0, 0) to (0, 1000), one east from (300, 0) to (800, 0), a gondola north from (-500, 0)
            f.Lifts.Add(Lift("North Chair", "chair_lift", new double[] { 0, 0, 100 }, new double[] { 0, 1000, 400 }));
            f.Lifts.Add(Lift("East Chair", "chair_lift", new double[] { 300, 0, 100 }, new double[] { 800, 0, 200 }));
            f.Lifts.Add(Lift("Gondola", "gondola", new double[] { -500, 0, 100 }, new double[] { -500, 900, 500 }));
            var pav = Bld(Rect(0, 2, 10, 16)); // over North Chair's bottom station, 10 m across the line, 16 m along it
            var lodgeTop = Bld(Rect(0, 1010, 60, 50), "Summit Lodge", 12, false); // 3000 m2 over its top
            var leanTo = Bld(Rect(300, 0, 12, 8)); // over East Chair's bottom station...
            var bigNext = Bld(Rect(300, -14, 30, 20)); // ...touching this bigger building's wall (its north wall at y = -4)
            var offBy = Bld(Rect(812, 0, 6, 6)); // 9 m off East Chair's top station
            var gondola = Bld(Rect(-500, 0, 30, 50), "Gondola Base Station"); // 1500 m2, named as a station
            var house = Bld(Rect(150, 150, 10, 10), kind: "house");
            f.Buildings.AddRange(new[] { pav, lodgeTop, leanTo, bigNext, offBy, gondola, house });

            var sh = Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts));
            var fails = new List<string>();
            void Ok(bool c, string m) { TestContext.WriteLine($"{(c ? "ok  " : "FAIL")} {m}"); if (!c) fails.Add(m); }
            Ok(sh.TryGetValue(pav, out var a) && !a.LeanTo, "a small building over a station is a pavilion");
            Ok(sh.TryGetValue(leanTo, out var b) && b.LeanTo, "a station building against a bigger wall is a lean-to");
            Ok(!sh.ContainsKey(lodgeTop), "a 3000 m2 lodge over a station stays a building");
            Ok(!sh.ContainsKey(offBy), "a building 9 m off a station stays a building");
            Ok(sh.TryGetValue(gondola, out var g) && !g.LeanTo, "a 1500 m2 building named as a gondola station is a pavilion");
            Ok(!sh.ContainsKey(house) && !sh.ContainsKey(bigNext), "ordinary buildings are not shelters");

            var rec = new Recorder();
            var town = new BuildingMesh(f.Buildings, sh, ShippedContract.Value.BigLodge, BuildingRegion.Mixed);
            foreach (var p in town.Plans) p.Solid(rec);
            var cells = town.Cells();
            bool Solid(BuildingFeature q) => rec.feet.Any(p => p.Length == q.Points.Length && p.Select((v, i) => v[0] == q.Points[i][0]
                && v[1] == q.Points[i][1]).All(x => x));
            Ok(!Solid(pav) && !Solid(leanTo) && !Solid(gondola), "no shelter registers a solid footprint");
            Ok(Solid(lodgeTop) && Solid(bigNext) && Solid(offBy) && Solid(house), "ordinary buildings keep their solid footprints");
            var pavPosts = rec.posts.Where(p => Inside(pav.Points, p[0], p[1])).ToList();
            Ok(pavPosts.Count == 4 && pavPosts.All(p => Math.Abs(p[0]) >= 2.5),
                $"the pavilion has its 4 corner posts, none on the lift's line ({pavPosts.Count})");
            var leanPosts = rec.posts.Where(p => Inside(leanTo.Points, p[0], p[1])).ToList();
            Ok(leanPosts.Count == 2 && leanPosts.All(p => p[1] > -2.5),
                $"the lean-to has posts only on its open side ({string.Join(", ", leanPosts.Select(p => p[1].ToString("F2")))})");
            Ok(leanPosts.Count > 0 && leanPosts.Max(p => p[4]) > 100, "the lean-to posts reach its roof");
            int verts = cells.Sum(c => c.Mesh.Pos.Count);
            bool finite = cells.All(c => c.Mesh.Pos.All(v => float.IsFinite(v.Magnitude)));
            Ok(finite && verts > 0, $"the shelter geometry is finite ({verts} vertices)");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
