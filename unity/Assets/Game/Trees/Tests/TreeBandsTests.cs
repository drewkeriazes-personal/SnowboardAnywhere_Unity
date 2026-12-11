using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>LOD0's split at the mid edge (TreeRenderer.MidBands): the full cards, then one quad a card, crossfaded</summary>
    public sealed class TreeBandsTests
    {
        [Test]
        public void Lod0SplitsAtTheMidEdgeWithACrossfade()
        {
            var (lod0, _) = TreeRenderer.NearBands(800, 800);
            var (near, mid) = TreeRenderer.MidBands(lod0, 800, 300);
            Near(new Vector4(-2, -1, 292.5f, 307.5f), near, "the full cards to 300 m, crossfading over 15 m");
            Near(new Vector4(292.5f, 307.5f, 780, 820), mid, "then one quad a card to LOD0's own edge");
        }

        [Test]
        public void NoSplitWithoutLod0OrPastItsEdge()
        {
            var (off, _) = TreeRenderer.NearBands(0, 288);
            var (near, mid) = TreeRenderer.MidBands(off, 0, 300);
            Near(off, near, "LOD0 off (-lowgfx): its band unchanged");
            Assert.Greater(mid.x, 1e7f, "no one-quad cards");
            var (low, _) = TreeRenderer.NearBands(200, 288);
            (near, mid) = TreeRenderer.MidBands(low, 200, 300);
            Near(low, near, "the Low preset's 200 m reach ends before the mid edge");
            Assert.Greater(mid.x, 1e7f, "no one-quad cards on Low");
            var (medium, _) = TreeRenderer.NearBands(400, 400);
            (near, mid) = TreeRenderer.MidBands(medium, 400, 300);
            Near(new Vector4(292.5f, 307.5f, 390, 410), mid, "Medium's 400 m reach: one quad a card from 300 m");
        }

        static void Near(Vector4 want, Vector4 got, string what) =>
            Assert.Less(Vector4.Distance(want, got), 1e-3f, $"{what}: {got} for {want}");
    }
}
