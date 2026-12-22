using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.EditorTools;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The tree kit baked in the Editor (TreeKitBake, TreeKitImporter, TreeKitAssets): the committed bake is what the code
    /// bakes now (its GPU-rendered impostors to a tolerance), the game loads it with no CPU copy and no generator in the
    /// player's assemblies, and TreeRenderer has it on the GPU at Init, keeps it across a re-Init, refuses a missing one,
    /// says when the contract moved on and lets go of it once destroyed. The bake runs on the GPU; the renderer cases need packs/synth (SBA_PACKS; skipped without it).
    /// </summary>
    public sealed class TreeKitAssetTests
    {
        const string Shaders = "Assets/Game/Trees/Shaders/";
        TreeRenderer trees;

        [TearDown]
        public void Close() { if (trees != null) Object.DestroyImmediate(trees.gameObject); }

        /// <summary>
        /// The impostors are rendered on this machine's GPU, so another GPU, driver or Unity pin draws them a little
        /// differently: they must match in shape and come within this mean difference per byte (of 255) at level 0, which
        /// stray edge texels stay under and a changed impostor shader or view does not.
        /// </summary>
        const double ImpostorMeanTolerance = 2;

        [Test]
        public void TheCommittedKitIsWhatTheCodeBakes()
        {
            var species = ShippedContract.Value.Species;
            KitFile fresh = TreeKitBake.Bake(species);
            Assert.IsTrue(fresh.Write().SequenceEqual(TreeKitBake.Bake(species).Write()), "two bakes of the same code differ");
            var committed = KitFile.Read(
                File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), TreeKitBake.AssetPath)));
            string stale = $"{TreeKitBake.AssetPath} is not what the code bakes: run Game > Trees > Bake tree kit and commit it";
            foreach (var (name, was, now) in new[]
            {
                ("impostor albedo", committed.ImpAlbedo, fresh.ImpAlbedo), ("impostor normal", committed.ImpNormal, fresh.ImpNormal),
                ("impostor snow", committed.ImpSnow, fresh.ImpSnow),
            })
            {
                Assert.AreEqual((was.Width, was.Height, was.Srgb, was.Mips.Count), (now.Width, now.Height, now.Srgb, now.Mips.Count),
                    $"{name} shape; {stale}");
                byte[] p = was.Mips[0], q = now.Mips[0];
                Assert.AreEqual(p.Length, q.Length, $"{name} size; {stale}");
                double mean = p.Zip(q, (x, y) => (double)Math.Abs(x - y)).Sum() / p.Length;
                Assert.LessOrEqual(mean, ImpostorMeanTolerance, $"{name} mean byte difference; {stale}");
            }
            // the rest is CPU work, the same on every machine: byte for byte, both written by this runtime's Deflate
            committed.ImpAlbedo = fresh.ImpAlbedo; committed.ImpNormal = fresh.ImpNormal; committed.ImpSnow = fresh.ImpSnow;
            if (committed.Write().SequenceEqual(fresh.Write())) return;
            bool Same(KitFile.Image x, KitFile.Image y) =>
                x.Mips.Count == y.Mips.Count && x.Mips.Zip(y.Mips, (p, q) => p.SequenceEqual(q)).All(s => s);
            string part = !Same(committed.Atlas, fresh.Atlas) ? "atlas"
                : !Same(committed.Detail, fresh.Detail) ? "detail" : "meshes or numbers";
            Assert.Fail($"{part} differ; {stale}");
        }

        /// <summary>TS treeshot.mjs's budgets on the kit the game ships, the GPU-baked impostors' memory and LOD2's quads too</summary>
        [Test]
        public void TheCommittedKitMeetsItsBudgets()
        {
            var committed = KitFile.Read(
                File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), TreeKitBake.AssetPath)));
            Debug.Log(TreeKitBudget.Table(committed));
            Assert.That(TreeKitBudget.Breaks(committed), Is.Empty);
            var gpu = new TreeKitGpu(TreeKitAssets.Load());
            try
            {
                Assert.LessOrEqual(gpu.Crossed.GetIndexCount(0) / 3, TreeKitBudget.Lod2Triangles, "LOD2's crossed quads");
                Assert.AreEqual(2, gpu.Billboard.GetIndexCount(0) / 3, "the impostor is one quad");
            }
            finally { gpu.Dispose(); }
        }

        /// <summary>
        /// Each 128 px view of the committed impostor albedo keeps its share of texels at the far shader's cut down the mips:
        /// within 2% while a view is 8 px and up, within half a texel at 4 and 2 px, where it has 16 and 4 texels
        /// (<see cref="CoverageMips"/>); a box filter loses up to 0.3 of a view's share by 2 px.
        /// </summary>
        [Test]
        public void TheImpostorAlbedoMipsKeepEachViewsCoverage()
        {
            var a = KitFile.Read(
                File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), TreeKitBake.AssetPath))).ImpAlbedo;
            int t0 = TreeKitGpu.Tile, cols = a.Width / t0, rows = a.Height / t0;
            double Share(int m, int c, int r)
            {
                int w = Math.Max(1, a.Width >> m), t = t0 >> m, n = 0;
                for (int y = r * t; y < (r + 1) * t; y++)
                    for (int x = c * t; x < (c + 1) * t; x++) if (a.Mips[m][(y * w + x) * 4 + 3] >= TreeKitBake.FarCut) n++;
                return (double)n / (t * t);
            }
            for (int m = 1; t0 >> m >= TreeKitBake.FarMinTile; m++)
            {
                int t = t0 >> m;
                double tol = Math.Max(0.02, 0.5 / (t * t)), worst = 0;
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                    {
                        double d = Share(m, c, r) - Share(0, c, r);
                        if (Math.Abs(d) > Math.Abs(worst)) worst = d;
                        Assert.AreEqual(0, d, tol, $"species {r} view {c} at mip {m} ({t} px)");
                    }
                TestContext.WriteLine($"mip {m} ({t} px): worst view {worst:+0.000;-0.000}");
            }
        }

        [Test]
        public void TheGameLoadsTheKitWithNoCpuCopy()
        {
            var kit = TreeKitAssets.Load();
            Assert.IsNotNull(kit, "no Resources/" + TreeKitAssets.ResourcePath);
            Assert.IsTrue(kit.Complete);
            foreach (var t in new[] { kit.Atlas, kit.Detail, kit.ImpAlbedo, kit.ImpNormal, kit.ImpSnow })
                Assert.IsFalse(t.isReadable, t.name);
            foreach (var m in kit.Lod0.Concat(kit.Lod0Mid).Concat(kit.Lod1).Concat(kit.Shrubs)) Assert.IsFalse(m.isReadable, m.name);
            Assert.IsTrue(kit.Atlas.isDataSRGB, "the atlas is sRGB");
            Assert.IsFalse(kit.Detail.isDataSRGB, "the detail map is linear");
            Assert.AreEqual(11, kit.Atlas.mipmapCount, "the atlas keeps its own mips");
            // young spruce (shrub meshes 7..10) draw spruce's LOD1 (0..3), young fir (11..14) fir's (12..15)
            for (int m = 0; m < ShrubKit.MeshCount; m++)
            {
                int lod1 = m >= 7 && m <= 10 ? m - 7 : m >= 11 && m <= 14 ? m + 1 : -1;
                if (lod1 < 0) Assert.IsFalse(kit.Lod1.Contains(kit.Shrubs[m]), $"shrub {m}");
                else Assert.AreSame(kit.Lod1[lod1], kit.Shrubs[m], $"young conifer {m}");
            }
            Assert.That(kit.MeanThrough, Is.InRange(0.3f, 1f));
            Assert.IsTrue(kit.BuiltFor(ShippedContract.Value.Species));
        }

        [Test]
        public void NoGeneratorReachesAPlayer()
        {
            const string bake = "SnowboardAnywhere.Game.Trees.Kit.Bake";
            foreach (var t in new[] { typeof(TreeRenderer), typeof(ShrubKit) })
                Assert.IsFalse(t.Assembly.GetReferencedAssemblies().Any(a => a.Name == bake), t.Assembly.GetName().Name);
            var asmdef = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Trees/Kit/Bake/" + bake + ".asmdef").text;
            StringAssert.IsMatch(@"""includePlatforms"":\s*\[\s*""Editor""\s*\]", asmdef);
        }

        TreeRenderer Renderer(TreeKitAssets kit = null)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir}");
            trees = new GameObject("trees test").AddComponent<TreeRenderer>();
            trees.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(Shaders + "TreeCull.compute");
            trees.nearShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeNear.shader");
            trees.farShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeFar.shader");
            trees.kit = kit;
            trees.Init(PackReader.Load(dir));
            return trees;
        }

        [Test]
        public void TheKitIsUpAtInit()
        {
            var lines = new System.Collections.Generic.List<string>();
            void Log(string text, string stack, LogType type) => lines.Add(text);
            Application.logMessageReceived += Log;
            try
            {
                Renderer();
                Assert.IsTrue(trees.Ready, "on the GPU before the first tick");
                Assert.AreSame(TreeKitAssets.Load(), trees.Kit.Assets);
                var t0 = DateTime.UtcNow;
                while (trees.Stream == null)
                {
                    trees.Tick(WorldFrame.ToUnity(0, 0, 0));
                    System.Threading.Thread.Sleep(1);
                    Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 120, "the generator");
                }
            }
            finally { Application.logMessageReceived -= Log; }
            Assert.IsFalse(lines.Any(l => l.StartsWith("[trees] kit")), "the kit is not built at load");
            Assert.IsTrue(lines.Any(l => l.StartsWith("[trees] generator")), "the generator's time is still logged");
        }

        /// <summary>
        /// destroyed in edit mode, where OnDestroy does not run, the renderer lets go of the GPU at the next camera; it went on
        /// drawing its forest into each later test's camera
        /// </summary>
        [Test]
        public void ADestroyedRendererLetsGoAtTheNextCamera()
        {
            var dead = Renderer();
            Object.DestroyImmediate(dead.gameObject);
            trees = null;
            var cam = new GameObject("camera").AddComponent<Camera>();
            var rt = new RenderTexture(16, 16, 24);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
            }
            finally
            {
                cam.targetTexture = null;
                Object.DestroyImmediate(cam.gameObject);
                Object.DestroyImmediate(rt);
            }
            Assert.IsFalse(dead.Ready, "the destroyed renderer still holds its kit on the GPU");
        }

        [Test]
        public void ReInitKeepsTheLoadedAssets()
        {
            Renderer();
            var atlas = trees.Kit.Atlas;
            trees.Init(PackReader.Load(Path.Combine(PackStream.DefaultPacksDir(), "synth")));
            Assert.IsTrue(atlas != null, "Release destroyed the loaded atlas");
            Assert.IsTrue(trees.Kit.Lod0.All(m => m != null), "Release destroyed the loaded meshes");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AMissingKitStopsInitWithTheBakeToRun()
        {
            var empty = ScriptableObject.CreateInstance<TreeKitAssets>();
            try
            {
                var e = Assert.Throws<InvalidOperationException>(() => Renderer(empty));
                StringAssert.Contains("Bake tree kit", e.Message);
                Assert.IsNull(trees.Pack, "a renderer with no kit has nothing to tick");
                Assert.IsFalse(trees.Ready);
            }
            finally { Object.DestroyImmediate(empty); }
        }

        [Test]
        public void AKitBakedForOtherCrownRatiosSaysSo()
        {
            var other = Object.Instantiate(TreeKitAssets.Load());
            try
            {
                other.CrownRatio = other.CrownRatio.Select(r => r * 1.1).ToArray();
                LogAssert.Expect(LogType.Error, new Regex("other species crown ratios.*bake it again"));
                Renderer(other);
                Assert.IsTrue(trees.Ready, "it still draws");
            }
            finally { Object.DestroyImmediate(other); }
        }
    }
}
