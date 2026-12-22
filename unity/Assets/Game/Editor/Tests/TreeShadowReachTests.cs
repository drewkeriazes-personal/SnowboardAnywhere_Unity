using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using UnityEngine;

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
    }
}
