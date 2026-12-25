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
using UnityEngine.Experimental.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The tree kit baked in the Editor (TreeKitBake, TreeKitImporter, TreeKitAssets): the committed bake is what the code
    /// bakes now (its GPU-rendered impostors to a tolerance), it imports as BC7 that reads back close to the file, the game
    /// loads it with no CPU copy and no generator in the player's assemblies, and TreeRenderer has it on the GPU at Init,
    /// keeps it across a re-Init, refuses a missing one, says when the contract moved on and lets go of it once destroyed.
    /// The bake runs on the GPU; the renderer cases need packs/synth (SBA_PACKS; skipped without it).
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
            var committed = Committed();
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
            var committed = Committed();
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

        static KitFile Committed() =>
            KitFile.Read(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), TreeKitBake.AssetPath)));

        /// <summary>each kit texture as imported, its file image, and the alpha byte its shaders cut at (0: none)</summary>
        static (string name, Texture2D tex, KitFile.Image file, int cut)[] Textures(TreeKitAssets kit, KitFile f) => new[]
        {
            ("card atlas", kit.Atlas, f.Atlas, 128), ("card detail", kit.Detail, f.Detail, 0),
            ("impostor albedo", kit.ImpAlbedo, f.ImpAlbedo, TreeKitBake.FarCut), ("impostor normal", kit.ImpNormal, f.ImpNormal, 0),
            ("impostor snow", kit.ImpSnow, f.ImpSnow, TreeKitBake.FarCut),
        };

        [Test]
        public void TheKitImportsBlockCompressed()
        {
            long gpu = 0, raw = 0;
            foreach (var (name, tex, file, _) in Textures(TreeKitAssets.Load(), Committed()))
            {
                Assert.AreEqual(file.Srgb ? GraphicsFormat.RGBA_BC7_SRGB : GraphicsFormat.RGBA_BC7_UNorm, tex.graphicsFormat, name);
                Assert.AreEqual(file.Mips.Count, tex.mipmapCount, $"{name} keeps its mips");
                gpu += (long)GraphicsFormatUtility.ComputeMipChainSize(tex.width, tex.height, tex.graphicsFormat, tex.mipmapCount);
                raw += file.Mips.Sum(m => (long)m.Length);
            }
            Debug.Log($"[trees] kit textures {gpu / 1048576.0:F2} MiB on the GPU, {raw / 1048576.0:F2} MiB as RGBA32");
            // BC7 is a byte a texel to RGBA32's four; the mips under 4 x 4 still take a whole block
            Assert.LessOrEqual(gpu, raw / 4 * 1.01, "a quarter of RGBA32's bytes");
        }

        /// <summary>
        /// Of 255 per channel: BC7's mean error, which the impostors' noisy snow masks come nearest to, and the shift of the
        /// channel's average, which is what far trees show (more or less snow, a lighter crown). Then the shift in the share
        /// of texels over a shader's alpha cut (the crowns' cover, and the clump canopy baked from the card atlas at 0.5)
        /// </summary>
        const double ChannelMeanTolerance = 4, ChannelShiftTolerance = 0.5, CutShareTolerance = 0.01;

        [Test]
        public void TheCompressedKitLooksLikeItsFile()
        {
            foreach (var (name, tex, file, cut) in Textures(TreeKitAssets.Load(), Committed()))
                for (int m = 0; m < 4; m++)
                {
                    byte[] want = file.Mips[m], got = TreeDump.Pixels(tex, file.Srgb, m);
                    Assert.AreEqual(want.Length, got.Length, $"{name} mip {m} size");
                    for (int c = 0; c < 4; c++)
                    {
                        double sum = 0, moved = 0;
                        for (int i = c; i < want.Length; i += 4) { sum += Math.Abs(want[i] - got[i]); moved += got[i] - want[i]; }
                        double mean = sum / (want.Length / 4), shift = moved / (want.Length / 4);
                        Debug.Log($"[trees] {name} mip {m} {"rgba"[c]} mean error {mean:F2}, average moved {shift:F2}");
                        Assert.LessOrEqual(mean, ChannelMeanTolerance, $"{name} mip {m} channel {"rgba"[c]}");
                        Assert.AreEqual(0, shift, ChannelShiftTolerance, $"{name} mip {m} channel {"rgba"[c]} average");
                    }
                    if (cut > 0)
                        Assert.AreEqual(CutShare(want, cut), CutShare(got, cut), CutShareTolerance, $"{name} mip {m} texels over {cut}");
                }
        }

        static double CutShare(byte[] rgba, int cut)
        {
            int over = 0;
            for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] >= cut) over++;
            return over / (rgba.Length / 4.0);
        }

        /// <summary>the share of one impostor view's texels at the far shader's cut, in a mip whose views are t px</summary>
        static double ViewShare(byte[] rgba, int width, int t, int c, int r)
        {
            int n = 0;
            for (int y = r * t; y < (r + 1) * t; y++)
                for (int x = c * t; x < (c + 1) * t; x++) if (rgba[(y * width + x) * 4 + 3] >= TreeKitBake.FarCut) n++;
            return (double)n / (t * t);
        }

        /// <summary>
        /// BC7 keeps the coverage the impostor albedo's mips were scaled for: each view's share at the far cut, read back
        /// from the GPU, within the bound <see cref="TheImpostorAlbedoMipsKeepEachViewsCoverage"/> holds the file to
        /// </summary>
        [Test]
        public void TheCompressedImpostorsKeepEachViewsCoverage()
        {
            var a = Committed().ImpAlbedo;
            var tex = TreeKitAssets.Load().ImpAlbedo;
            for (int m = 0; TreeKitGpu.Tile >> m >= TreeKitBake.FarMinTile; m++)
                HoldViews(a, m, TreeDump.Pixels(tex, true, m), m, "after BC7");
        }

        /// <summary>
        /// Each 128 px view of the committed impostor albedo keeps its share of texels at the far shader's cut down the mips:
        /// within 2% while a view is 8 px and up, within half a texel at 4 and 2 px, where it has 16 and 4 texels
        /// (<see cref="CoverageMips"/>); a box filter loses up to 0.3 of a view's share by 2 px.
        /// </summary>
        [Test]
        public void TheImpostorAlbedoMipsKeepEachViewsCoverage()
        {
            var a = Committed().ImpAlbedo;
            for (int m = 1; TreeKitGpu.Tile >> m >= TreeKitBake.FarMinTile; m++) HoldViews(a, m, a.Mips[m], 0, "");
        }

        /// <summary>each view's share at the far cut in level m's texels <paramref name="got"/>, against the file's level refMip</summary>
        static void HoldViews(KitFile.Image a, int m, byte[] got, int refMip, string what)
        {
            int t0 = TreeKitGpu.Tile, t = t0 >> m, tr = t0 >> refMip;
            double tol = Math.Max(0.02, 0.5 / (t * t)), worst = 0;
            for (int r = 0; r < a.Height / t0; r++)
                for (int c = 0; c < a.Width / t0; c++)
                {
                    double d = ViewShare(got, a.Width >> m, t, c, r) - ViewShare(a.Mips[refMip], a.Width >> refMip, tr, c, r);
                    if (Math.Abs(d) > Math.Abs(worst)) worst = d;
                    Assert.AreEqual(0, d, tol, $"species {r} view {c} at mip {m} ({t} px) {what}");
                }
            TestContext.WriteLine($"mip {m} ({t} px): worst view {what} {worst:+0.000;-0.000}");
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
