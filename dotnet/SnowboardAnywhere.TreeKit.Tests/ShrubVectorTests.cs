using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// ShrubKit against the TS game (fixtures/trees/shrubs.json, tools/trees/rock_shrub_vectors.mjs): the kind table,
    /// buryShrub over every kind, and what 60 records draw as (the hashes exactly). The meshes are ours (ShrubShapeTests,
    /// YoungTreeTests).
    /// </summary>
    public class ShrubVectorTests
    {
        static readonly SpeciesRule Species = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
        static Dictionary<string, object> fixture;

        static Dictionary<string, object> Fixture()
        {
            if (fixture != null) return fixture;
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "trees", "shrubs.json");
                if (File.Exists(p)) return fixture = (Dictionary<string, object>)Json.Parse(File.ReadAllText(p));
            }
            throw new FileNotFoundException("no fixtures/trees/shrubs.json above the test directory");
        }

        static double[] Nums(object o) => ((List<object>)o).ConvertAll(x => (double)x).ToArray();

        [Test]
        public void KindsMatchTs()
        {
            var kinds = (List<object>)Fixture()["kinds"];
            Assert.AreEqual(kinds.Count, ShrubKit.Kinds.Length);
            for (int i = 0; i < kinds.Count; i++)
            {
                var want = (Dictionary<string, object>)kinds[i];
                var k = ShrubKit.Kinds[i];
                Assert.AreEqual(want["name"], k.Name);
                Assert.AreEqual(new[] { want["variants"], want["radius"], want["hump"], want["mound"], want["drift"], want["brush"] },
                    new object[] { (double)k.Variants, k.Radius, k.Hump, k.Mound, k.Drift, k.Brush }, k.Name);
            }
        }

        [Test]
        public void BurialMatchesTs()
        {
            foreach (List<object> row in (List<object>)Fixture()["bury"])
            {
                var r = Nums(row);
                var b = ShrubKit.Bury((int)r[0], r[1], r[2]);
                string at = $"{ShrubKit.Kinds[(int)r[0]].Name} {r[1]} m under {r[2]} m";
                Assert.AreEqual(r[3], b.Visible, 1e-12, at + " visible");
                Assert.AreEqual(r[4], b.SnowLine, 1e-12, at + " snow line");
                Assert.AreEqual(r[5], b.Mound, 1e-12, at + " mound");
            }
        }

        [Test]
        public void RecordsMatchTs()
        {
            var seen = new HashSet<int>();
            foreach (List<object> row in (List<object>)Fixture()["records"])
            {
                var r = Nums(row);
                var look = ShrubKit.Look(Species, r[0], r[1], r[2], r[3], r[4]);
                string at = $"record at ({r[0]}, {r[1]})";
                Assert.AreEqual((int)r[5], look.Kind, at + " kind");
                int ts = (int)r[6], mesh = ShrubKit.FirstMesh[look.Kind] + ts;
                // TS's young conifer 0..3 is a spruce of that variant, 4..7 a fir: ours folds spruce to two, and turns some to pines
                if (look.Kind == ShrubKit.YoungConifer)
                    mesh = Hash.species01(r[0], r[1], 31) < 0.15 ? 9 + ts % 2 : ts < 4 ? 7 + ts % 2 : mesh;
                Assert.AreEqual(mesh, look.Mesh, at + " mesh");
                Assert.AreEqual(r[7], look.Crown, 1e-12, at + " crown");
                Assert.AreEqual(r[8], look.Yaw, 0, at + " yaw");
                Assert.AreEqual(r[9], look.Tint, 0, at + " tint");
                Assert.AreEqual(r[10], look.Jitter, 0, at + " jitter");
                seen.Add(look.Kind);
            }
            Assert.AreEqual(ShrubKit.Kinds.Length, seen.Count, "every kind among the records");
        }
    }
}
