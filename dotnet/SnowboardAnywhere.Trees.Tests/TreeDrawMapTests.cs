using System.IO;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Game.Trees.TreeDrawMap;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>The forest's draw indices (TreeKit.hlsl's buckets): LOD, extra kit, shadow pass and capacity, and the stats</summary>
    public sealed class TreeDrawMapTests
    {
        [Test]
        public void EveryDrawHasOneLodKitAndCap()
        {
            Assert.AreEqual(324, Draws, "282 tree draws, then 21 extra kits twice");
            var lods = Enumerable.Range(0, TreeDraws).Where(d => !IsShadow(d)).GroupBy(DrawLod).ToDictionary(g => g.Key, g => g.Count());
            Assert.AreEqual(new[] { (0, 160), (1, 40), (2, 1), (3, 1) }, lods.OrderBy(kv => kv.Key).Select(kv => (kv.Key, kv.Value)),
                "LOD0's full and one-quad cards and the close trees twice, LOD1's cones, LOD2, the impostors");
            Assert.AreEqual(80, Enumerable.Range(0, TreeDraws).Count(IsShadow), "LOD0 and LOD1 cast");
            Assert.AreEqual((0, 1), (DrawLod(ShadowDraws), DrawLod(ShadowDraws + NearKits)));
            Assert.IsTrue(Enumerable.Range(0, TreeDraws).All(d => ExtraKit(d) == -1));
            Assert.AreEqual(Enumerable.Range(0, ExtraKits).Concat(Enumerable.Range(0, ExtraKits)),
                Enumerable.Range(TreeDraws, 2 * ExtraKits).Select(ExtraKit), "each extra kit a main and a shadow draw");
            Assert.AreEqual(ExtraKits, Enumerable.Range(TreeDraws, 2 * ExtraKits).Count(IsShadow));
            Assert.AreEqual((32768, 32768, 262144, 1048576, 8192),
                (DrawCap(0), DrawCap(NearKits), DrawCap(80), DrawCap(81), DrawCap(ShadowDraws)));
            Assert.AreEqual(32768, DrawCap(MidDraws), "the one-quad cards share LOD0's capacity");
            Assert.AreEqual(1024, DrawCap(CloseDraws), "the close trees reach a few metres");
            Assert.AreEqual((16384, 4096, 2048, 512),
                (DrawCap(TreeDraws), DrawCap(TreeDraws + ExtraKits),
                    DrawCap(TreeDraws + RockKits), DrawCap(TreeDraws + ExtraKits + RockKits)),
                "a rock variant's and a shrub mesh's, a quarter for their shadows");
            Assert.AreEqual((0, 0, 1, 1, 0),
                (SubMesh(0), SubMesh(CloseDraws), SubMesh(CloseDraws + NearKits), SubMesh(TreeDraws - 1), SubMesh(TreeDraws)),
                "a close tree's second set of draws is its second index order");
            Assert.AreEqual(6105600, Enumerable.Range(0, Draws).Sum(DrawCap), "the visible-index buffer's slots");
        }

        /// <summary>the cull appends by these numbers: one that moves alone sends trees into another kit's draw</summary>
        [Test]
        public void TheCullUsesTheSameIndices()
        {
            var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "unity", "Assets"))) d = d.Parent;
            string cull = File.ReadAllText(Path.Combine(d.FullName, "unity", "Assets", "Game", "Trees", "Shaders", "TreeCull.compute"));
            foreach (var (name, at) in new[] { ("TREE_MID", MidDraws), ("TREE_CLOSE", CloseDraws), ("TREE_DRAWS", TreeDraws) })
                StringAssert.Contains($"#define {name} {at}u", cull);
            StringAssert.Contains($"Append({ShadowDraws}u + kit, i)", cull);
            StringAssert.Contains($"behind ? {NearKits}u : 0u", cull, "a close tree's second order");
        }

        [Test]
        public void StatsSumTheirDraws()
        {
            var args = new uint[Draws * ArgsPerDraw];
            for (int d = 0; d < Draws; d++) args[d * ArgsPerDraw + 1] = 1;
            Assert.AreEqual(new long[] { 160, 40, 1, 1 }, DrawnPerLod(args), "shadow casters left out");
            Assert.AreEqual(40, DrawnMid(args));
            Assert.AreEqual(80, DrawnClose(args));
            Assert.AreEqual((21L, 21L), DrawnExtras(args));
            args[0] = 99;
            Assert.AreEqual(160, DrawnPerLod(args)[0], "the instance count only, not the index count");
        }
    }
}
