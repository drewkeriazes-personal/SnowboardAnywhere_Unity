using NUnit.Framework;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The far forest handover (TreeBands.Handover; TS clumpcheck.mjs's handover and preset checks): no hole and no double
    /// forest where the trees end, the terrain's canopy past the clumps, no tree cell streamed past the handover, and the
    /// clumps only on Low and past Medium's trees, never on High (docs/port-decisions.md, Drew's calls; PR #645).
    /// </summary>
    public sealed class ForestHandoverTests
    {
        static ForestHandover At(float density, bool lod0 = true, bool clumps = true, double clumpFar = Clumps.FarMin, bool cover = true) =>
            TreeBands.Handover(TreeBands.Edges(density, lod0, null), density, clumps, clumpFar, cover);

        /// <summary>the trees fade out over exactly the metres the clumps fade in over, and the terrain takes its timber there</summary>
        static void Seamless(float density, ForestHandover h, string at)
        {
            var e = TreeBands.Edges(density, true, null);
            float treesFrom = e.B3 - TreeBands.FarFadeWidth(e.B3), treesTo = e.B3;
            Assert.That(h.Clumps, Is.True, at + ": clumps");
            Assert.That(h.ClumpNear - h.ClumpFade, Is.EqualTo(treesFrom).Within(0.5), at + ": the clumps start fading in where the trees start fading out");
            Assert.That(h.ClumpNear + h.ClumpFade, Is.EqualTo(treesTo).Within(0.5), at + ": and are in where the trees are gone");
            Assert.That((h.TerrainTreeEndFrom, h.TerrainTreeEndTo), Is.EqualTo((h.ClumpNear - h.ClumpFade, h.ClumpNear + h.ClumpFade)), at + ": terrain tree end");
            Assert.That(h.TerrainTreeReach, Is.EqualTo(h.ClumpFar), at + ": the terrain lifts its canopy from where the clumps end");
            Assert.That(h.StreamReach, Is.LessThanOrEqualTo(h.ClumpNear + h.ClumpFade + TreeBands.StreamAhead + 0.5f), at + ": no tree cell past the handover");
        }

        [Test]
        public void LowHandsOverToTheClumps()
        {
            var h = At(0.3f, lod0: false); // the Low preset: Trees 0.3, no LOD0
            Seamless(0.3f, h, "Low");
            TestContext.WriteLine($"Low: clumps in {h.ClumpNear - h.ClumpFade:F0}..{h.ClumpNear + h.ClumpFade:F0} m, out by {h.ClumpFar:F0} m");
        }

        [Test]
        public void MediumsClumpsFadeInOverItsTreesEndAndReach9Km()
        {
            var h = At(0.6f);
            Seamless(0.6f, h, "Medium");
            Assert.That((h.ClumpNear, h.ClumpFade, h.ClumpFar), Is.EqualTo((5490f, 610f, 9000f)));
        }

        [Test]
        public void HighKeepsItsOwnFarTreesAndNoClumps()
        {
            var e = TreeBands.Edges(1, true, null);
            var h = At(1);
            Assert.That(h.Clumps, Is.False);
            Assert.That((h.TerrainTreeEndFrom, h.TerrainTreeEndTo), Is.EqualTo((e.B3 - TreeBands.FarFadeWidth(e.B3), e.B3)), "the terrain takes the trees' own far fade");
            Assert.That(h.TerrainTreeReach, Is.EqualTo(e.Far));
            Assert.That(h.StreamReach, Is.EqualTo(e.B3 + TreeBands.StreamAhead));
        }

        [Test]
        public void ClumpsOnlyWhereTheTreesEndShortOfThem()
        {
            int on = 0;
            for (int i = 25; i <= 100; i++)
            {
                float d = i / 100f;
                var h = At(d);
                if (d >= 0.87f) Assert.That(h.Clumps, Is.False, $"Trees {d}: High's range never draws clumps");
                if (h.Clumps) { Seamless(d, h, $"Trees {d}"); on++; }
            }
            Assert.That(on, Is.GreaterThan(55), "Low and Medium's range draws them");
        }

        [Test]
        public void NoClumpsWithoutTheKnobOrCoverLevels()
        {
            foreach (var (h, why) in new[] { (At(0.6f, clumps: false), "-noclumps"), (At(0.6f, cover: false), "a pack with no cover levels") })
            {
                var e = TreeBands.Edges(0.6f, true, null);
                Assert.That(h.Clumps, Is.False, why);
                Assert.That((h.TerrainTreeEndFrom, h.TerrainTreeEndTo), Is.EqualTo((e.B3 - TreeBands.FarFadeWidth(e.B3), e.B3)), why + ": the terrain's timber at the trees' end");
                Assert.That(h.TerrainTreeReach, Is.EqualTo(e.Far), why);
            }
        }

        [Test]
        public void ClumpFarMovesOnlyTheirReach()
        {
            var h = At(0.6f, clumpFar: 12000);
            Seamless(0.6f, h, "-clumpfar 12000");
            Assert.That(h.ClumpFar, Is.EqualTo(12000f));
            Assert.That(At(1, clumpFar: 20000).Clumps, Is.True, "-clumpfar past High's trees asks for clumps there");
        }

        [Test]
        public void Lod0ReachLeavesTheHandoverAlone()
        {
            var a = TreeBands.Handover(TreeBands.Edges(0.6f, true, null), 0.6f, true, Clumps.FarMin, true);
            var b = TreeBands.Handover(TreeBands.Edges(0.6f, true, 50), 0.6f, true, Clumps.FarMin, true);
            Assert.That(b, Is.EqualTo(a));
        }
    }
}
