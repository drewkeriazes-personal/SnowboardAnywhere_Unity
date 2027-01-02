using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Tests;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// U-44 done-when: the C# generator against the TS game's (fixtures/trees/*.json, printed in Node from TS world/trees and
    /// pack/treeLines.ts on the same packs; the generator script is in the PR). Exact: the same doubles, and the same float32
    /// bits where TS keeps a Float32Array (records, crowns, yaws, trims, leans), whole arrays by FNV-1a digest plus sampled rows.
    /// synth needs packs/synth (or SBA_SYNTH_PACK), vail needs SBA_PACKS (or packs/vail); a missing pack is ignored.
    /// </summary>
    public class TreeVectorTests
    {
        static string root;

        static string Root()
        {
            if (root != null) return root;
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "fixtures", "trees", "functions.json"))) return root = d.FullName;
            throw new DirectoryNotFoundException("no fixtures/trees above the test directory");
        }

        internal static Dictionary<string, object> Fixture(string name) =>
            FixtureJson.File(Path.Combine(Root(), "fixtures", "trees", name + ".json"));

        internal static Dictionary<string, object> O(object v) => (Dictionary<string, object>)v;
        internal static List<object> A(object v) => (List<object>)v;
        internal static double D(object v) => (double)v;

        internal static string PackDir(string slug)
        {
            if (slug == "synth" && Environment.GetEnvironmentVariable("SBA_SYNTH_PACK") is string s && s.Length > 0) return s;
            string packs = Environment.GetEnvironmentVariable("SBA_PACKS");
            return Path.Combine(!string.IsNullOrEmpty(packs) ? packs : Path.Combine(Root(), "packs"), slug);
        }

        static readonly PackContract Contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);

        static readonly Dictionary<string, TreeGenerator> gens = new Dictionary<string, TreeGenerator>();

        static TreeGenerator Gen(string slug, Dictionary<string, object> fx)
        {
            if (gens.TryGetValue(slug, out var g)) return g;
            string dir = PackDir(slug);
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no {slug} pack at {dir} (set SBA_PACKS)");
            var pack = PackReader.Load(dir);
            Assert.That(pack.Meta.Build, Is.EqualTo(fx["build"]), $"{slug}: the pack is not the build the vectors were printed from");
            // TS leaves the trees in the lifts' way, and a lone one narrow
            return gens[slug] = new TreeGenerator(pack, Contract, liftCut: false, openCrowns: false);
        }

        /// <summary>FNV-1a 32 over the bytes, as the generator script</summary>
        static string Fnv(byte[] b)
        {
            uint h = 0x811c9dc5;
            unchecked { foreach (byte x in b) h = (h ^ x) * 0x01000193; }
            return h.ToString("x8");
        }

        internal static string Fnv(float[] a)
        {
            var b = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, b, 0, b.Length);
            return Fnv(b);
        }

        internal static void Same(double want, double got, string what)
        {
            if (BitConverter.DoubleToInt64Bits(want) != BitConverter.DoubleToInt64Bits(got) && !(want == 0 && got == 0))
                Assert.Fail($"{what}: TS {want:R}, C# {got:R}");
        }

        [Test]
        public void Functions()
        {
            var fx = Fixture("functions");
            foreach (var r in A(fx["rows"]).Select(A))
            {
                double x = D(r[0]), y = D(r[1]);
                int salt = (int)D(r[2]), id = (int)D(r[4]), s = (int)D(r[7]);
                string at = $"({x:R}, {y:R})";
                Same(D(r[3]), TreeSpecies.Hash01(x, y, salt), $"hash01 {at} salt {salt}");
                Same(D(r[5]), TreeSpecies.SpeciesFor(id, x, y, true), $"legacy species {id} {at}");
                Same(D(r[8]), TreeSpecies.VariantFor(s, x, y), $"variant {s} {at}");
                Same(D(r[11]), TreeSpecies.CrownRadius(Contract.Species, s, D(r[9]), D(r[10]), false),
                    $"crownRadius {s} h {r[9]} crown {r[10]}");
                Same(D(r[12]), TreeSpecies.CrownRadius(Contract.Species, s, D(r[9]), D(r[10]), true),
                    $"crownRadius drawn {s} h {r[9]} crown {r[10]}");
            }
            var sp = A(fx["species"]).Select(O).ToList();
            Assert.That(sp.Count, Is.EqualTo(TreeSpecies.Count));
            for (int i = 0; i < sp.Count; i++)
            {
                var s = TreeSpecies.All[i];
                Assert.That((s.Id, s.Name, Contract.Species.CrownRatio[i], s.Trunk, s.CrownBase), Is.EqualTo(((int)D(sp[i]["id"]), (string)sp[i]["name"], D(sp[i]["radius"]), D(sp[i]["trunk"]), D(sp[i]["crownBase"]))));
                Assert.That(s.Weights, Is.EqualTo(A(sp[i]["weights"]).Select(D).ToArray()));
            }
        }

        [TestCase("synth")]
        [TestCase("vail")]
        public void TreeLineReads(string slug)
        {
            var fx = Fixture(slug);
            var g = Gen(slug, fx);
            Assert.That(g.Lines, Is.Not.Null, "no tree lines");
            Assert.That(g.Lines.Count, Is.EqualTo((int)D(fx["treeLineSegments"])), "segments");
            var reads = O(fx["lineReads"]);
            double[] p = new double[2], h = new double[5];
            foreach (var r in A(reads["rows"]).Select(A))
            {
                double x = D(r[0]), y = D(r[1]);
                string at = $"{slug} ({x:R}, {y:R})";
                bool ok = g.Lines.PlaceStem(x, y, p);
                Assert.That(ok ? 1 : 0, Is.EqualTo(D(r[2])), $"placeStem {at}");
                Same(D(r[3]), p[0], $"placeStem x {at}"); Same(D(r[4]), p[1], $"placeStem y {at}");
                Array.Clear(h, 0, 5);
                bool near = g.Lines.NearestLine(x, y, h);
                Assert.That(near ? 1 : 0, Is.EqualTo(D(r[5])), $"nearestLine {at}");
                for (int k = 0; k < 5; k++) Same(D(r[6 + k]), h[k], $"nearestLine [{k}] {at}");
                Same(D(r[11]), g.Lines.TrimAt(x, y), $"trimAt {at}");
            }
        }

        static IEnumerable<TestCaseData> Cells()
        {
            foreach (var slug in new[] { "synth", "vail" })
                foreach (var c in A(Fixture(slug)["cells"]))
                    yield return new TestCaseData(slug, (string)O(c)["key"]).SetName($"Cell({slug} {O(c)["key"]})");
        }

        [TestCaseSource(nameof(Cells))]
        public void Cell(string slug, string key)
        {
            var fx = Fixture(slug);
            var g = Gen(slug, fx);
            var c = A(fx["cells"]).Select(O).First(o => (string)o["key"] == key);
            var xy = key.Split('_').Select(int.Parse).ToArray();

            var stand = g.Stand(xy[0], xy[1]);
            Assert.That(stand != null, Is.EqualTo(c.ContainsKey("stems")), "stand image");
            if (stand != null)
            {
                Assert.That(Fnv(Stands.Area(stand, g.Species, g.Widths)), Is.EqualTo(O(c["stemArea"])["digest"]), "stemArea");
                foreach (var kv in O(c["stems"]))
                {
                    var v = O(kv.Value);
                    var lines = (bool)v["lines"] ? g.Lines.PlaceStem : (StemPlacer)null;
                    var s = Stands.Generate(stand, D(v["density"]), g.Species, g.Widths, lines, (bool)v["clumps"]);
                    string what = $"{slug} {key} stems {kv.Key}";
                    Assert.That(s.Length / 6, Is.EqualTo((int)D(v["count"])), $"{what}: count");
                    foreach (var r in A(v["sample"]).Select(A))
                    {
                        int i = (int)D(r[0]);
                        for (int k = 0; k < 6; k++) Same(D(r[1 + k]), s[i * 6 + k], $"{what} [{i}].{k}");
                    }
                    Assert.That(Fnv(s), Is.EqualTo(v["digest"]), $"{what}: digest");
                }
            }

            var cell = g.Build(xy[0], xy[1], 1);
            var t = O(c["trees"]);
            Assert.That(cell.CrownCount, Is.EqualTo((int)D(O(c["crowns"])["count"])), "crowns");
            Assert.That(cell.Count, Is.EqualTo((int)D(t["count"])), "trees");
            var lean = cell.Lean ?? new float[cell.Count * 2];
            foreach (var r in A(t["sample"]).Select(O))
            {
                int i = (int)D(r["i"]);
                string what = $"{slug} {key} tree {i}";
                Assert.That(cell.Species[i], Is.EqualTo((int)D(r["species"])), $"{what} species");
                Assert.That(cell.Variant[i], Is.EqualTo((int)D(r["variant"])), $"{what} variant");
                Same(D(r["crown"]), cell.Crown[i], $"{what} crown");
                Same(D(r["yaw"]), cell.Yaw[i], $"{what} yaw");
                Same(D(r["thin"]), cell.Thin[i], $"{what} thin");
                Same(D(r["grow"]), cell.Grow[i], $"{what} grow");
                for (int k = 0; k < 3; k++) Same(D(A(r["tint"])[k]), cell.Tint[i * 3 + k], $"{what} tint {k}");
                for (int k = 0; k < 3; k++) Same(D(A(r["trim"])[k]), cell.Trim[i * 3 + k], $"{what} trim {k}");
                for (int k = 0; k < 2; k++) Same(D(A(r["lean"])[k]), lean[i * 2 + k], $"{what} lean {k}");
            }
            var dg = O(t["digests"]);
            var got = new Dictionary<string, string>
            {
                ["species"] = Fnv(cell.Species), ["variant"] = Fnv(cell.Variant), ["crown"] = Fnv(cell.Crown), ["yaw"] = Fnv(cell.Yaw),
                ["tint"] = Fnv(cell.Tint), ["thin"] = Fnv(cell.Thin), ["grow"] = Fnv(cell.Grow), ["trim"] = Fnv(cell.Trim), ["lean"] = Fnv(lean),
            };
            foreach (var kv in got) Assert.That(kv.Value, Is.EqualTo(dg[kv.Key]), $"{slug} {key}: {kv.Key} digest");
        }
    }
}
