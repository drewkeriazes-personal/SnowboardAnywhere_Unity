using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Tests;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// U-45: the C# tree kit against the TS game's. Geometry: fixtures/trees/kit.json (tools/trees/kit_vectors.mjs, TS
    /// generate.ts in Node for fixed stand-in atlas means): every species x variant x LOD has the same vertex, index and
    /// shadow-cast counts and index sum, each attribute the same sum and every 25th vertex the same values, to float32
    /// rounding, but for two bark colours (<see cref="TsBark"/>) and the species whose shape is ours (SpireShapeTests.Built):
    /// aspen, krummholz, lodgepole, snag and hardwood are still TS's trees. The atlas needs a canvas in TS, so it is
    /// checked for its layout and alpha coverage through the mips.
    /// </summary>
    public class TreeKitTests
    {
        static Dictionary<string, object> Fixture()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "trees", "kit.json");
                if (File.Exists(p)) return FixtureJson.File(p);
            }
            throw new DirectoryNotFoundException("no fixtures/trees/kit.json above the test directory");
        }

        static double[] Nums(object o) => ((List<object>)o).ConvertAll(x => (double)x).ToArray();

        static float[] Attr(KitMesh m, string a) => a switch
        {
            "position" => m.Pos, "normal" => m.Nor, "uv" => m.Uv, "color" => m.Col, "snowHold" => m.Hold, "kCore" => m.Core, "kRoot" => m.Root,
            _ => throw new ArgumentException(a),
        };

        static int Width(string a) => a == "uv" ? 2 : a == "snowHold" || a == "kRoot" ? 1 : a == "kCore" ? 4 : 3;

        /// <summary>the bark colours that are not TS's: aspen's cream and lodgepole's grey, as TS has them (species.ts)</summary>
        static readonly Dictionary<int, uint> TsBark = new Dictionary<int, uint> { [1] = 0xd9d8cf, [4] = 0x6b5a44 };

        /// <summary>the mesh with its bark's and needles' colours put back to TS's, so every other term is still compared</summary>
        static KitMesh InTsColours(KitMesh m, int species)
        {
            var sp = TreeSpecies.All[species];
            Rgb ours = Rgb.Hex(sp.Bark), ts = TsBark.TryGetValue(species, out uint bark) ? Rgb.Hex(bark) : ours;
            double[] depth = TreeSpecies.LeafOff(sp.Form) ? new double[] { 1, 1, 1 } : TreeSpecies.NeedleDepth(sp.Form);
            var k = new[] { ts.R / ours.R, ts.G / ours.G, ts.B / ours.B };
            var col = (float[])m.Col.Clone();
            double barkTop = TreeAtlas.BarkRect(0, 0).V1;
            var dead = TreeAtlas.CellRect(TreeSpecies.Dead);
            for (int i = 0; i < m.VertexCount; i++)
            {
                double u = m.Uv[i * 2], v = m.Uv[i * 2 + 1];
                if (u >= dead.U0 && u <= dead.U1 && v >= dead.V0 && v <= dead.V1) continue; // a dead twig has its own grey
                for (int c = 0; c < 3; c++) col[i * 3 + c] = (float)(col[i * 3 + c] * (v <= barkTop ? k[c] : 1 / depth[c]));
            }
            return new KitMesh
            {
                Pos = m.Pos, Nor = m.Nor, Uv = m.Uv, Col = col, Hold = m.Hold,
                Core = m.Core, Root = m.Root, Idx = m.Idx, CastCount = m.CastCount,
            };
        }

        [Test]
        public void GeometryMatchesTs()
        {
            var f = Fixture();
            var species = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
            var (l0, l1) = TreeShapes.Build(species, Nums(f["cellMean"]), Nums(f["barkMean"]));
            var attrs = ((List<object>)f["attrs"]).ConvertAll(x => (string)x);
            int checkedRows = 0, compared = 0;
            foreach (Dictionary<string, object> m in (List<object>)f["meshes"])
            {
                int s = (int)(double)m["species"], v = (int)(double)m["variant"], lod = (int)(double)m["lod"];
                if (Array.IndexOf(SpireShapeTests.Built, s) >= 0) continue;
                compared++;
                var k = InTsColours((lod == 0 ? l0 : l1)[s][v], s);
                string at = $"species {s} variant {v} lod{lod}";
                Assert.AreEqual((double)m["vertices"], k.VertexCount, at + " vertices");
                Assert.AreEqual((double)m["indices"], k.Idx.Length, at + " indices");
                Assert.AreEqual((double)m["castCount"], k.CastCount, at + " cast count");
                long isum = 0; foreach (int i in k.Idx) isum += i;
                Assert.AreEqual((double)m["indexSum"], isum, at + " index sum");
                var sums = (Dictionary<string, object>)m["sums"];
                foreach (var a in attrs)
                {
                    double sum = 0; foreach (float x in Attr(k, a)) sum += x;
                    Assert.AreEqual((double)sums[a], sum, 1e-4 * Math.Max(1, Math.Abs(sum)), $"{at} {a} sum");
                }
                foreach (List<object> row in (List<object>)m["rows"])
                {
                    int i = (int)(double)row[0], c = 1;
                    foreach (var a in attrs)
                    {
                        var arr = Attr(k, a); int w = Width(a);
                        for (int j = 0; j < w; j++, c++) Assert.AreEqual((double)row[c], arr[i * w + j], 2e-6, $"{at} vertex {i} {a}[{j}]");
                    }
                    checkedRows++;
                }
            }
            Assert.AreEqual(5 * TreeSpecies.Variants * 2, compared, "every tree that is still TS's, at both LODs");
            TestContext.WriteLine($"{compared} meshes, {checkedRows} vertices compared");
        }

        [Test]
        public void AtlasLayoutAndCoverage()
        {
            var sw = Stopwatch.StartNew();
            var a = TreeAtlas.Build();
            TestContext.WriteLine($"atlas in {sw.ElapsedMilliseconds} ms; cell means {string.Join(" ", Array.ConvertAll(a.CellMean, x => x.ToString("F3")))}; bark {string.Join(" ", Array.ConvertAll(a.BarkMean, x => x.ToString("F3")))}");
            Assert.AreEqual(11, a.Mips.Count, "1024 down to 1 px");
            Assert.AreEqual(TreeAtlas.Size * TreeAtlas.Size * 4, a.Mips[0].Length);
            // the dense cell and the bark are opaque; the spray cells are part covered, and keep that share at 64 px
            double Cover(byte[] img, int size, int cell, double thr)
            {
                int k = TreeAtlas.Size / size, x0 = cell % 4 * 256 / k, y0 = (TreeAtlas.Size - (cell / 4 + 1) * 256) / k, n = 0, w = 256 / k;
                for (int y = y0; y < y0 + w; y++) for (int x = x0; x < x0 + w; x++) if (img[(y * size + x) * 4 + 3] >= thr) n++;
                return (double)n / (w * w);
            }
            Assert.AreEqual(1, Cover(a.Mips[0], 1024, TreeSpecies.Dense, 255), 1e-9, "dense cell opaque");
            for (int c = 0; c < 11; c++)
            {
                double full = Cover(a.Mips[0], 1024, c, 128), at64 = Cover(a.Mips[4], 64, c, 128);
                TestContext.WriteLine($"cell {c}: cover {full:F3} at 1024, {at64:F3} at 64 px");
                Assert.That(full, Is.InRange(0.02, 0.9), $"cell {c} coverage");
                Assert.AreEqual(Math.Min(1, full * TreeAtlas.FarFill(4, c)), at64, 0.06,
                    $"cell {c} keeps its coverage, or closes up, through the mips");
            }
            foreach (double m in a.CellMean) Assert.That(m, Is.InRange(0.15, 0.9));
            foreach (double m in a.BarkMean) Assert.That(m, Is.InRange(0.1, 0.9));
        }
    }
}
