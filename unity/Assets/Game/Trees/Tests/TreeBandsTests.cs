using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>The tree LOD bands: LOD0 off (-lowgfx on the Low preset), and its split at the mid edge (TreeBands.Mid).</summary>
    public sealed class TreeBandsTests
    {
        [Test]
        public void Lod0SplitsAtTheMidEdgeWithACrossfade()
        {
            var (lod0, _) = TreeBands.Near(800, 800);
            var (near, mid) = TreeBands.Mid(lod0, 800, 300);
            Near(new Vector4(-2, -1, 292.5f, 307.5f), near, "the full cards to 300 m, crossfading over 15 m");
            Near(new Vector4(292.5f, 307.5f, 780, 820), mid, "then one quad a card to LOD0's own edge");
        }

        [Test]
        public void NoSplitWithoutLod0OrPastItsEdge()
        {
            var (off, _) = TreeBands.Near(0, 288);
            var (near, mid) = TreeBands.Mid(off, 0, 300);
            Near(off, near, "LOD0 off (-lowgfx): its band unchanged");
            Assert.Greater(mid.x, 1e7f, "no one-quad cards");
            var (low, _) = TreeBands.Near(200, 288);
            (near, mid) = TreeBands.Mid(low, 200, 300);
            Near(low, near, "the Low preset's 200 m reach ends before the mid edge");
            Assert.Greater(mid.x, 1e7f, "no one-quad cards on Low");
            var (medium, _) = TreeBands.Near(400, 400);
            (near, mid) = TreeBands.Mid(medium, 400, 300);
            Near(new Vector4(292.5f, 307.5f, 390, 410), mid, "Medium's 400 m reach: one quad a card from 300 m");
        }

        [Test]
        public void NoImpostorsCarryLod2ToTheFarEdge()
        {
            // High: b1 400, b2 1500, b3 9700 (TreeRenderer.SetBands); TS trees/index.ts setBands
            var (lod2, imp) = TreeBands.Far(400, 1500, 9700, true);
            Near(new Vector4(390, 410, 1462.5f, 1537.5f), lod2, "LOD2 to b2");
            Near(new Vector4(1462.5f, 1537.5f, 1e8f, 1e8f + 1), imp, "the impostors from b2 on");
            (lod2, imp) = TreeBands.Far(400, 1500, 9700, false);
            Near(new Vector4(390, 410, 7760, 9700), lod2, "-noimpostors: LOD2 to the far edge, fading over its last 20%");
            Assert.Greater(imp.x, 1e7f, "and no impostors");
        }

        [Test]
        public void Lod0ReachIsTheSettingsUnlessTheOptionSetsIt()
        {
            Assert.That((TreeBands.Lod0Reach(1, null), TreeBands.Lod0Reach(0.6f, null), TreeBands.Lod0Reach(0.3f, null)), Is.EqualTo((800f, 400f, 200f)),
                "High, Medium, Low (Drew's call: 800, 400, 200)");
            Assert.That((TreeBands.Lod0Reach(1, 300), TreeBands.Lod0Reach(0.3f, 1200), TreeBands.Lod0Reach(1, 0)), Is.EqualTo((300f, 1200f, 10f)),
                "-lod0 over any setting, at least 10 m");
        }

        [Test]
        public void WithoutLod0TheConesRunFromTheCamera()
        {
            var (l0, l1) = TreeBands.Near(0, 288);
            Assert.Greater(l0.x, 1e7f, "LOD0's band lies past any tree");
            Near(new Vector4(-2, -1, 288 - 7.2f, 288 + 7.2f), l1, "LOD1 from the camera to its edge's crossfade");
            var (n0, n1) = TreeBands.Near(400, 600);
            Near(new Vector4(-2, -1, 390, 410), n0, "with LOD0: the cards to 400 m, crossfading over 20 m");
            Near(new Vector4(390, 410, 585, 615), n1, "then the cones");
        }

        static void Near(Vector4 want, Vector4 got, string what) =>
            Assert.Less(Vector4.Distance(want, got), 1e-3f, $"{what}: {got} for {want}");
    }
}
