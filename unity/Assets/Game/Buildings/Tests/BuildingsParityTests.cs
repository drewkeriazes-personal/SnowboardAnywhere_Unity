using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Buildings.Tests
{
    /// <summary>
    /// U-53 numeric check: the buildings match TS world/Buildings.ts on real packs. fixtures/buildings/&lt;pack&gt;-ts.json
    /// (tools/buildings_vectors.mjs) holds TS's shelters, its 1 km cells' vertex and triangle counts, its collider counts
    /// and, for a few buildings (Eagle's Nest, a canopy, pavilions, a lean-to on bigsky, a hut, a house, a hotel, a gable,
    /// a flat block, a shed), every vertex, normal, colour, triangle and collider call. Needs packs/vail and packs/bigsky.
    /// </summary>
    public sealed class BuildingsParityTests
    {
        const double Tol = 1e-6;

        sealed class Recorder : IBuildingColliders
        {
            public readonly List<double[]> posts = new List<double[]>();
            public readonly List<(double[][] pts, double b, double t)> feet = new List<(double[][], double, double)>();
            public void Post(double x, double y, double r, double b, double t) => posts.Add(new[] { x, y, r, b, t });
            public void Footprint(double[][] pts, double b, double t) => feet.Add((pts, b, t));
        }

        static Dictionary<string, object> Fixture(string pack) =>
            (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "buildings", pack + "-ts.json"))));

        static Features Load(string pack)
        {
            string f = Path.Combine(PackStream.DefaultPacksDir(), pack, "features.json");
            if (!File.Exists(f)) Assert.Ignore($"no {f} (set SBA_PACKS)");
            return Features.Parse(File.ReadAllText(f));
        }

        static List<object> L(object o) => (List<object>)o;
        static double D(object o) => Convert.ToDouble(o);

        static void Near(List<object> want, IList<double> got, string what)
        {
            Assert.AreEqual(want.Count, got.Count, what + " count");
            for (int i = 0; i < got.Count; i++)
                if (Math.Abs(D(want[i]) - got[i]) > Tol) Assert.Fail($"{what}[{i}]: TS {D(want[i]):R}, Unity {got[i]:R}");
        }

        [TestCase("vail")]
        [TestCase("bigsky")]
        public void MatchesTs(string pack)
        {
            var f = Load(pack);
            var ts = Fixture(pack);
            Assert.AreEqual(D(ts["buildings"]), f.Buildings.Count, "a different pack build than the fixture's");

            var shelters = Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts));
            var want = new List<string>();
            foreach (var s in L(ts["shelters"])) want.Add($"{L(s)[0]}:{L(s)[1]}");
            var got = new List<string>();
            foreach (var kv in shelters) got.Add($"{f.Buildings.IndexOf(kv.Key)}:{(kv.Value.LeanTo ? 1 : 0)}");
            CollectionAssert.AreEqual(want, got, "shelters (building index: 1 for a lean-to)");

            var all = new Recorder();
            var cells = BuildingMesh.Cells(f, shelters, all, ShippedContract.Value.BigLodge);
            Assert.AreEqual(D(ts["posts"]), all.posts.Count, "posts");
            Assert.AreEqual(D(ts["footprints"]), all.feet.Count, "footprints");
            var tsCells = L(ts["cells"]);
            Assert.AreEqual(tsCells.Count, cells.Count, "cells");
            for (int i = 0; i < cells.Count; i++)
            {
                var c = (Dictionary<string, object>)tsCells[i];
                var (k, m) = cells[i];
                Assert.AreEqual(c["name"], $"buildings {k.x}_{k.y}");
                Assert.AreEqual(D(c["verts"]), m.Count, $"{c["name"]} vertices");
                Assert.AreEqual(D(c["tris"]), m.idx.Count / 3, $"{c["name"]} triangles");
            }

            foreach (Dictionary<string, object> s in L(ts["samples"]))
            {
                int i = (int)D(s["index"]);
                string what = $"{pack} building {i} {s["name"]}";
                var rec = new Recorder();
                var m = new MeshBuf();
                new BuildingMesh(f.Buildings, shelters, rec, ShippedContract.Value.BigLodge).Extrude(f.Buildings[i], m);
                Near(L(s["pos"]), m.pos, what + " position");
                Near(L(s["nor"]), m.nor, what + " normal");
                Near(L(s["col"]), m.col.ConvertAll(v => (double)v), what + " colour");
                CollectionAssert.AreEqual(L(s["idx"]).ConvertAll(v => (int)D(v)), m.idx, what + " triangles");
                var calls = L(s["colliders"]);
                Assert.AreEqual(calls.Count, rec.posts.Count + rec.feet.Count, what + " collider calls");
                int p = 0, q = 0;
                foreach (Dictionary<string, object> c in calls)
                {
                    if (c.ContainsKey("post")) { Near(L(c["post"]), rec.posts[p++], what + " post"); continue; }
                    var (pts, b, t) = rec.feet[q++];
                    var flat = new List<double>();
                    foreach (var v in pts) flat.AddRange(v);
                    var tsFlat = new List<object>();
                    foreach (var v in L(c["foot"])) tsFlat.AddRange(L(v));
                    Near(tsFlat, flat, what + " footprint");
                    Near(new List<object> { c["b"], c["t"] }, new[] { b, t }, what + " footprint base and top");
                }
                TestContext.Out.WriteLine($"{what}: {m.Count} vertices, {m.idx.Count / 3} triangles, {rec.posts.Count} posts, {rec.feet.Count} footprints: same as TS");
            }
        }

        /// <summary>a big named lodge (5.5 m default height, no zMax) takes the contract's height, only over its area</summary>
        [Test]
        public void BigLodgeComesFromTheContract()
        {
            var lodge = new BuildingFeature
            {
                Name = "Lodge", Kind = "yes", ZBase = 2500, Height = 5.5,
                Points = new[] { new[] { 0.0, 0 }, new[] { 60.0, 0 }, new[] { 60.0, 40 }, new[] { 0.0, 40 } },
            };
            double Top(BigLodgeRule rule)
            {
                var m = new MeshBuf();
                new BuildingMesh(new[] { lodge }, new Dictionary<BuildingFeature, Shelter>(), null, rule).Extrude(lodge, m);
                return m.pos.Max();
            }
            string copy = Path.Combine(Application.streamingAssetsPath, PackContract.RelativePath);
            var o = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(copy));
            o["bigLodge"]["minArea"] = 60 * 40 + 1;
            var smaller = PackContract.Parse(o.ToString()).BigLodge;
            Assert.That(Top(ShippedContract.Value.BigLodge), Is.GreaterThan(Top(smaller)),
                "2,400 m2: a big lodge by the shipped rule, not by one over 2,401 m2");
        }
    }
}
