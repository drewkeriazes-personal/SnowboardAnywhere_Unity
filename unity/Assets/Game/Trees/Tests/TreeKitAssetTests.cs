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
    /// bakes now, byte for byte, the game loads it with no CPU copy and no generator in the player's assemblies, and
    /// TreeRenderer has it on the GPU at Init, keeps it across a re-Init, refuses a missing one and says when the contract
    /// moved on. The bake runs on the GPU; the renderer cases need packs/synth (SBA_PACKS; skipped without it).
    /// </summary>
    public sealed class TreeKitAssetTests
    {
        const string Shaders = "Assets/Game/Trees/Shaders/";
        TreeRenderer trees;

        [TearDown]
        public void Close() { if (trees != null) Object.DestroyImmediate(trees.gameObject); }

        [Test]
        public void TheCommittedKitIsWhatTheCodeBakes()
        {
            var species = ShippedContract.Value.Species;
            byte[] fresh = TreeKitBake.Bake(species).Write(), again = TreeKitBake.Bake(species).Write();
            Assert.IsTrue(fresh.SequenceEqual(again), "two bakes of the same code differ");
            var committed = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), TreeKitBake.AssetPath));
            if (committed.SequenceEqual(fresh)) return;
            // say which part moved: the CPU parts are the same on every machine, the impostors are this GPU's
            KitFile a = KitFile.Read(committed), b = KitFile.Read(fresh);
            string Part()
            {
                var parts = new[]
                {
                    ("atlas", a.Atlas, b.Atlas), ("detail", a.Detail, b.Detail), ("impostor albedo", a.ImpAlbedo, b.ImpAlbedo),
                    ("impostor normal", a.ImpNormal, b.ImpNormal), ("impostor snow", a.ImpSnow, b.ImpSnow),
                };
                foreach (var (name, x, y) in parts)
                    if (x.Mips.Count != y.Mips.Count || !x.Mips.Zip(y.Mips, (p, q) => p.SequenceEqual(q)).All(s => s)) return name;
                return "meshes or numbers";
            }
            Assert.Fail($"{TreeKitBake.AssetPath} is not what the code bakes ({Part()} differ): "
                + "run Game > Trees > Bake tree kit and commit it");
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
