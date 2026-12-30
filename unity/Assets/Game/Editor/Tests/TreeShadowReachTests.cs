using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The tree cull queues a shadow caster only where its shadow can reach the view (ShadowReach): at Mid-Vail Wildwood
    /// with the sun casting soft shadows, from behind, beside and in front of the eye, the frame with the test is the same
    /// picture as the frame where every tree in the shadow distance casts, and fewer trees cast, except with the sun behind
    /// the eye: then every frustum plane but the far one faces the way the light travels, so the sweep carries every
    /// caster's shadow into the view and the test keeps them all. On the GPU, needs packs/vail.
    /// </summary>
    public sealed class TreeShadowReachTests
    {
        const float SunElevation = 25;

        // the sun's azimuth off the eye's heading: 0 behind the eye (shadows run into the view), 90 from the right, 180 in front
        [TestCase(78.5, 11.7, 75, 0, false)]
        [TestCase(78.5, 11.7, 75, 90, true)]
        [TestCase(78.5, 11.7, 75, 180, true)]
        [TestCase(357.3, 6.7, 90, 300, true)]
        public void CastersThatCannotReachTheViewAreDroppedAndThePictureHolds(
            double heading, double pitch, double fov, float sunOff, bool drops) =>
            TreeOcclusionTests.AtWildwood(heading, pitch, fov, (cam, trees, rt) =>
            {
                var sun = Object.FindFirstObjectByType<Light>();
                sun.shadows = LightShadows.Soft;
                RenderSettings.sun = sun;
                // the light travels away from the sun: a sun behind the eye shines along the eye's own heading
                sun.transform.rotation = Quaternion.Euler(SunElevation, cam.transform.eulerAngles.y + sunOff, 0);
                trees.occlusion = false; // TreeOcclusionTests' own; here every frame starts alike

                trees.shadowReach = false;
                var all = StillCapture.Render(cam, rt);
                long castAll = trees.DrawnCasters();
                trees.shadowReach = true;
                var culled = StillCapture.Render(cam, rt);
                long cast = trees.DrawnCasters();

                long differ = TreeOcclusionTests.Differ(all, culled);
                TestContext.WriteLine($"sun {sunOff} degrees off the heading: {castAll} casters without the test, {cast} with it "
                    + $"({100.0 * cast / Mathf.Max(1, castAll):F0}%); {differ} pixels differ");
                Assert.Greater(castAll, 0, "trees cast in the shadow distance");
                if (drops) Assert.Less(cast, castAll, "casters whose shadow cannot reach the view are dropped");
                else Assert.AreEqual(castAll, cast, "with the sun behind the eye every caster's sweep reaches the view");
                Assert.AreEqual(0, differ, $"pixels that changed of {rt.width * rt.height}");
                Object.DestroyImmediate(all); Object.DestroyImmediate(culled);
            });

        /// <summary>
        /// past TreeRenderer.fullCasters a tree casts as LOD1's cones: with the game's two shadow maps the same trees cast, each
        /// once, the snow is as dark in all, and the picture moves by a fraction of what it does without them
        /// </summary>
        [TestCase(78.5, 11.7, 75, 60)]
        [TestCase(357.3, 6.7, 90, 300)]
        public void FarTreesCastAsConesAndTheShadowsHold(double heading, double pitch, double fov, float sunOff) =>
            TreeOcclusionTests.AtWildwood(heading, pitch, fov, (cam, trees, rt) =>
            {
                var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                int was = urp.shadowCascadeCount;
                float reach = trees.fullCasters;
                var sun = Object.FindFirstObjectByType<Light>();
                sun.shadows = LightShadows.Soft;
                RenderSettings.sun = sun;
                sun.transform.rotation = Quaternion.Euler(SunElevation, cam.transform.eulerAngles.y + sunOff, 0);
                trees.occlusion = false;
                try
                {
                    urp.shadowCascadeCount = 2;
                    trees.fullCasters = 2000;
                    var cards = StillCapture.Render(cam, rt);
                    long castCards = trees.DrawnCasters();
                    trees.fullCasters = reach;
                    var cones = StillCapture.Render(cam, rt);
                    long castCones = trees.DrawnCasters();
                    trees.castShadows = false;
                    var none = StillCapture.Render(cam, rt);

                    long moved = Moved(cards, cones), shadows = Moved(cards, none);
                    double shade = (Light(none) - Light(cones)) / (Light(none) - Light(cards));
                    TestContext.WriteLine($"{castCards} casters as cards, {castCones} with cones past {reach} m; {moved} pixels moved "
                        + $"more than {Seen}, {shadows} without the trees' shadows; {shade:0.000} of the shade");
                    Assert.Greater(castCards, 1000, "a dense stand casts");
                    Assert.AreEqual(castCards, castCones, "every caster still casts, once");
                    Assert.Greater(shadows, 5000, "the trees' shadows are in the picture");
                    Assert.AreEqual(1, shade, 0.1, "the cones shade as much as the cards");
                    Assert.Less(moved, shadows / 5, "the cones' shadows stand in for the cards'");
                    foreach (var t in new[] { cards, cones, none }) Object.DestroyImmediate(t);
                }
                finally { urp.shadowCascadeCount = was; }
            });

        const int Seen = 8;

        /// <summary>the sum of a frame's channels</summary>
        static double Light(Texture2D x)
        {
            double sum = 0;
            foreach (var p in x.GetPixels32()) sum += p.r + p.g + p.b;
            return sum;
        }

        /// <summary>the pixels a channel of which differs by more than <see cref="Seen"/> between two frames</summary>
        static long Moved(Texture2D x, Texture2D y)
        {
            var a = x.GetPixels32(); var b = y.GetPixels32();
            long n = 0;
            for (int i = 0; i < a.Length; i++)
                if (Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)) > Seen) n++;
            return n;
        }
    }
}
