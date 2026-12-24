using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// the buildings match TS world/Buildings.ts on real packs. fixtures/buildings/&lt;pack&gt;-ts.json
    /// (tools/buildings_vectors.mjs) holds TS's shelters, its 1 km cells, its collider counts and, for a few buildings
    /// (Eagle's Nest, a canopy, pavilions, a lean-to on bigsky, a hut, a house, a hotel, a gable, a flat block, a shed), its
    /// shape and every collider call. What is solid and how high each stands are TS's; the look is this game's own. Needs
    /// packs/vail and packs/bigsky.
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

        static readonly BigLodgeRule ShippedBigLodge = Repo.Contract.BigLodge;

        static Dictionary<string, object> Fixture(string pack) => Repo.Fixture("buildings", pack + "-ts.json");

        static Features Load(string pack)
        {
            string f = Path.Combine(Repo.PackDir(pack), "features.json");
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

            var town = new BuildingMesh(f.Buildings, shelters, ShippedBigLodge, BuildingDress.RegionOf(pack));
            Assert.AreEqual(f.Buildings.Count(b => b.Points.Length >= 3), town.Plans.Count, "a building was left out");
            var all = new Recorder();
            foreach (var plan in town.Plans) plan.Solid(all);
            Assert.AreEqual(D(ts["posts"]), all.posts.Count, "posts");
            Assert.AreEqual(D(ts["footprints"]), all.feet.Count, "footprints");
            CollectionAssert.AreEquivalent(L(ts["cells"]).ConvertAll(c => ((Dictionary<string, object>)c)["name"]),
                town.Binned(BuildingMesh.CellSize).ConvertAll(c => $"buildings {c.key.x}_{c.key.y}"), "cells");

            foreach (Dictionary<string, object> s in L(ts["samples"]))
            {
                int i = (int)D(s["index"]);
                string what = $"{pack} building {i} {s["name"]}";
                var rec = new Recorder();
                var plan = town.Plans[i];
                plan.Solid(rec);
                var mesh = new BuiltMesh();
                new BuildingKit(plan, mesh, (0, 0, 0)).Whole(new BuiltMesh());
                double tsTop = L(s["pos"]).Where((v, k) => k % 3 == 2).Max(D), top = mesh.Pos.Max(p => p.Y);
                // a gable's snow lies on the ridge TS drew; a flat roof's is the deck the rider stands on
                Assert.That(top - tsTop, Is.InRange(-0.3, plan.Flat ? 0.01 : 0.5), $"{what}: its top is {top:F2}, TS's {tsTop:F2}");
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
                TestContext.Out.WriteLine($"{what}: top {top - tsTop:F2} m over TS's, {rec.posts.Count} posts, {rec.feet.Count} footprints: same as TS");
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
                return new BuildingMesh(new[] { lodge }, new Dictionary<BuildingFeature, Shelter>(), rule, BuildingRegion.Vail).Plans[0]
                    .Top;
            }
            string copy = Path.Combine(Repo.StreamingAssets, PackContract.RelativePath);
            var o = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(copy));
            o["bigLodge"]["minArea"] = 60 * 40 + 1;
            var smaller = PackContract.Parse(o.ToString()).BigLodge;
            Assert.That(Top(ShippedBigLodge), Is.GreaterThan(Top(smaller)),
                "2,400 m2: a big lodge by the shipped rule, not by one over 2,401 m2");
        }
    }
}
