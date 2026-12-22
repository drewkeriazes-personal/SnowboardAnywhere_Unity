using System;
using NUnit.Framework;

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
            Near(new TreeBand(-2, -1, 292.5f, 307.5f), near, "the full cards to 300 m, crossfading over 15 m");
            Near(new TreeBand(292.5f, 307.5f, 780, 820), mid, "then one quad a card to LOD0's own edge");
        }

        [Test]
        public void NoSplitWithoutLod0OrPastItsEdge()
        {
            var (off, _) = TreeBands.Near(0, 288);
            var (near, mid) = TreeBands.Mid(off, 0, 300);
            Near(off, near, "LOD0 off (-lowgfx): its band unchanged");
            Assert.Greater(mid.FadeInStart, 1e7f, "no one-quad cards");
            var (low, _) = TreeBands.Near(200, 288);
            (near, mid) = TreeBands.Mid(low, 200, 300);
            Near(low, near, "the Low preset's 200 m reach ends before the mid edge");
            Assert.Greater(mid.FadeInStart, 1e7f, "no one-quad cards on Low");
            var (medium, _) = TreeBands.Near(400, 400);
            (near, mid) = TreeBands.Mid(medium, 400, 300);
            Near(new TreeBand(292.5f, 307.5f, 390, 410), mid, "Medium's 400 m reach: one quad a card from 300 m");
        }

        [Test]
        public void NoImpostorsCarryLod2ToTheFarEdge()
        {
            // High: b1 400, b2 1500, b3 9700 (TreeRenderer.SetBands); TS trees/index.ts setBands
            var (lod2, imp) = TreeBands.Far(400, 1500, 9700, true);
            Near(new TreeBand(390, 410, 1462.5f, 1537.5f), lod2, "LOD2 to b2");
            Near(new TreeBand(1462.5f, 1537.5f, 1e8f, 1e8f + 1), imp, "the impostors from b2 on");
            (lod2, imp) = TreeBands.Far(400, 1500, 9700, false);
            Near(new TreeBand(390, 410, 7760, 9700), lod2, "-noimpostors: LOD2 to the far edge, fading over its last 20%");
            Assert.Greater(imp.FadeInStart, 1e7f, "and no impostors");
        }

        [Test]
        public void Lod0ReachIsTheSettingsUnlessTheOptionSetsIt()
        {
            Assert.That((TreeBands.Lod0Reach(1, null), TreeBands.Lod0Reach(0.6f, null), TreeBands.Lod0Reach(0.3f, null)),
                Is.EqualTo((800f, 400f, 200f)),
                "High, Medium, Low (Drew's call: 800, 400, 200)");
            Assert.That((TreeBands.Lod0Reach(1, 300), TreeBands.Lod0Reach(0.3f, 1200), TreeBands.Lod0Reach(1, 0)),
                Is.EqualTo((300f, 1200f, 10f)),
                "-lod0 over any setting, at least 10 m");
        }

        [Test]
        public void WithoutLod0TheConesRunFromTheCamera()
        {
            var (l0, l1) = TreeBands.Near(0, 288);
            Assert.Greater(l0.FadeInStart, 1e7f, "LOD0's band lies past any tree");
            Near(new TreeBand(-2, -1, 288 - 7.2f, 288 + 7.2f), l1, "LOD1 from the camera to its edge's crossfade");
            var (n0, n1) = TreeBands.Near(400, 600);
            Near(new TreeBand(-2, -1, 390, 410), n0, "with LOD0: the cards to 400 m, crossfading over 20 m");
            Near(new TreeBand(390, 410, 585, 615), n1, "then the cones");
        }

        [Test]
        public void EdgesForHighMediumLowAndLod0Off()
        {
            Edges(TreeBands.Edges(1, true, null), 800, 800, 1500, 9700, "High");
            Edges(TreeBands.Edges(0.6f, true, null), 400, 400, 900, 6100, "Medium");
            Edges(TreeBands.Edges(0.3f, true, null), 200, 288, 450, 3400, "Low");
            Edges(TreeBands.Edges(0.3f, false, null), 0, 288, 450, 3400, "Low with -lowgfx: no LOD0, the cones from the camera");
            Edges(TreeBands.Edges(1, true, 2000), 1200, 1200, 1500, 9700, "-lod0 past LOD2's edge: held to 80 % of it");
            Edges(TreeBands.Edges(0.1f, true, null), 200, 280, 375, 2950, "the setting clamps to 0.25");
            Edges(TreeBands.Edges(2, true, null), 800, 800, 1500, 9700, "and to 1");
            var high = TreeBands.Edges(1, true, null);
            Assert.That((high.NearRadius, high.Thin, high.Far), Is.EqualTo((1500f, 4500f, 9000f)),
                "the stems' radius, the impostors' thinning, the forest's end before its tail");
        }

        /// <summary>-lod0 NaN parses (double.Parse); Mathf.Min gave LOD2's 80 % for it, and so must the band math</summary>
        [Test]
        public void ANaNLod0OverFallsBackLikeMathf()
        {
            var e = TreeBands.Edges(1, true, double.NaN);
            Edges(e, 1200, 1200, 1500, 9700, "-lod0 NaN");
        }

        [Test]
        public void OnHighOnlyTheFullCardsDrawTwice()
        {
            const float reach = TreeBands.PrepassReach;
            var (lod0, lod1) = TreeBands.Near(800, 800);
            var (near, mid) = TreeBands.Mid(lod0, 800, 300);
            Assert.IsTrue(TreeBands.InSsaoPrepass(near, reach), "the full cards, from the camera");
            Assert.IsFalse(TreeBands.InSsaoPrepass(mid, reach), "the one-quad cards, from 292.5 m");
            Assert.IsFalse(TreeBands.InSsaoPrepass(lod1, reach), "the cones, from 780 m");
        }

        [Test]
        public void ConesFromTheCameraStayInTheSsaoPrepass()
        {
            const float reach = TreeBands.PrepassReach;
            var (off, lod1) = TreeBands.Near(0, 288);
            var (near, mid) = TreeBands.Mid(off, 0, 300);
            Assert.IsTrue(TreeBands.InSsaoPrepass(lod1, reach), "-lowgfx: LOD1 from the camera");
            Assert.IsFalse(TreeBands.InSsaoPrepass(near, reach), "no LOD0 at all");
            Assert.IsFalse(TreeBands.InSsaoPrepass(mid, reach), "no one-quad cards");
            var (low, lowCones) = TreeBands.Near(200, 280);
            Assert.IsTrue(TreeBands.InSsaoPrepass(low, reach), "Low's cards");
            Assert.IsTrue(TreeBands.InSsaoPrepass(lowCones, reach), "Low's cones, from 195 m");
        }

        /// <summary>
        /// The stems hand over to the crowns from 0.65 of their reach to the reach itself, where every stem's cell is built,
        /// and on every Trees setting, LOD0 on or off, that lies past LOD2's crossfade: impostor stems to impostor crowns
        /// </summary>
        [Test]
        public void TheStemsHandOverInsideTheImpostorsBandAndEndAtTheirReach()
        {
            Assert.That(TreeBands.StemFade(2500), Is.EqualTo((1625f, 2500f)), "High: 2.5 km reach");
            for (float k = 0.25f; k <= 1.001f; k += 0.05f)
                foreach (bool lod0 in new[] { true, false })
                {
                    var e = TreeBands.Edges(k, lod0, null);
                    var (lod2, imp) = TreeBands.Far(e.B1, e.B2, e.B3, true);
                    var (from, to) = TreeBands.StemFade(TreeBands.StemReach(e.NearRadius));
                    Assert.Greater(from, lod2.FadeOutEnd, $"Trees {k}: the handover starts past LOD2");
                    Assert.GreaterOrEqual(from, imp.FadeInEnd, $"Trees {k}: in the impostors' band");
                    Assert.Less(to, e.B3 - TreeBands.FarFadeWidth(e.B3), $"Trees {k}: and ends before they do");
                    Assert.Less(from, to);
                }
            Assert.Greater(TreeBands.StemFade(1e8f).From, 1e7f, "no stems drawn (1e8): past any tree");
        }

        static void Edges(TreeBandEdges e, float b0, float b1, float b2, float b3, string what) =>
            Assert.That(new[] { e.B0, e.B1, e.B2, e.B3 }, Is.EqualTo(new[] { b0, b1, b2, b3 }).Within(1e-3f), what);

        /// <summary>Vector4.Distance, as the Unity test measured it</summary>
        internal static void Near(TreeBand want, TreeBand got, string what)
        {
            double a = want.FadeInStart - got.FadeInStart, b = want.FadeInEnd - got.FadeInEnd;
            double c = want.FadeOutStart - got.FadeOutStart, d = want.FadeOutEnd - got.FadeOutEnd;
            Assert.Less(Math.Sqrt(a * a + b * b + c * c + d * d), 1e-3, $"{what}: {got} for {want}");
        }
    }
}
