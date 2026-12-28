using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The sun's shadow map under a running day clock (an hour a minute): its texels stay where they are over the snow by the
    /// camera as the sun turns, 4.1 km from the world's origin as a ride is. One that slides them a centimetre or more a
    /// frame, about a pixel at the chase camera's distance, shows as shadow edges dancing. On the GPU.
    /// </summary>
    public sealed class SunShadowGridTests
    {
        const int Frames = 120;

        [TestCase(1, 0f, TestName = "one cascade, at the origin")]
        [TestCase(1, 4164f, TestName = "one cascade, 4.1 km out")]
        [TestCase(2, 0f, TestName = "two cascades, at the origin")]
        [TestCase(2, 4164f, TestName = "two cascades, 4.1 km out")]
        [TestCase(4, 0f, TestName = "four cascades, at the origin")]
        [TestCase(4, 4164f, TestName = "four cascades, 4.1 km out")]
        public void TheShadowsHoldStillWhileTheClockRuns(int cascades, float away)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            int wasCascades = urp.shadowCascadeCount;
            urp.shadowCascadeCount = cascades;
            var at = new Vector3(away * 0.71f, 0, away * 0.704f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = at + new Vector3(0, -3, 60);
            ground.transform.localScale = new Vector3(400, 2, 400);
            var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.transform.position = at + new Vector3(0, 0, 10);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.transform.position = at;
            cam.fieldOfView = 75;
            cam.farClipPlane = 5000;
            var rt = new RenderTexture(320, 180, 24);
            cam.targetTexture = rt;
            var sky = SkyRig.Create(new PackMeta { LonLat = new[] { -106.07, 39.48 }, ZMin = 2800, ZMax = 3900 }, hour: 13);
            sky.Clock.Speed = 60;
            var texels = new Vector2[cascades];
            var size = new float[cascades];
            void Read(ScriptableRenderContext context, Camera c)
            {
                if (c == cam) Texels(context, c, urp, post.transform.position, texels, size);
            }
            RenderPipelineManager.beginCameraRendering += Read;
            try
            {
                var last = new Vector2[cascades];
                var worst = new float[cascades];
                float off = 0;
                var from = sky.SunDir;
                cam.Render(); // the first map drawn: its texels' size is what the next frame goes by
                for (int i = 0; i <= Frames; i++)
                {
                    sky.Clock.Advance(1 / 60.0);
                    sky.Follow(at);
                    sky.Apply();
                    off = Mathf.Max(off, Vector3.Cross(sky.SunDir, sky.Sun.transform.forward).magnitude * Mathf.Rad2Deg);
                    cam.Render();
                    for (int k = 0; k < cascades; k++)
                    {
                        if (i > 0) worst[k] = Mathf.Max(worst[k],
                            100 * size[k] * Mathf.Max(Slid(texels[k].x - last[k].x), Slid(texels[k].y - last[k].y)));
                        last[k] = texels[k];
                    }
                }
                TestContext.WriteLine(
                    $"texels slid a frame at most, by cascade: {string.Join(" ", worst)} cm; the light {off} degrees off the sun");
                Assert.That(Vector3.Angle(from, sky.SunDir), Is.GreaterThan(0.3f), "the sun moves");
                Assert.That(off, Is.LessThan(0.05f), "the light follows it");
                foreach (float w in worst) Assert.That(w, Is.LessThan(1f), "cm: the texels jump under the shadows");
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= Read;
                urp.shadowCascadeCount = wasCascades;
                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>texels moved, whole ones aside: a map moved by whole texels draws the same edges</summary>
        static float Slid(float d) => Mathf.Abs(d - Mathf.Round(d));

        /// <summary>where the point falls in each cascade's map, in texels, and a texel's side (m), as URP asks for it (ShadowUtils)</summary>
        static void Texels(ScriptableRenderContext context, Camera cam, UniversalRenderPipelineAsset urp, Vector3 point, Vector2[] texels,
            float[] size)
        {
            Assert.That(cam.TryGetCullingParameters(out var p), Is.True);
            p.shadowDistance = urp.shadowDistance;
            p.conservativeEnclosingSphere = urp.conservativeEnclosingSphere;
            p.numIterationsEnclosingSphere = urp.numIterationsEnclosingSphere;
            var culled = context.Cull(ref p);
            int n = texels.Length, side = n > 1 ? urp.mainLightShadowmapResolution / 2 : urp.mainLightShadowmapResolution;
            Assert.That(culled.visibleLights.Length, Is.EqualTo(1), "the sun is seen");
            for (int k = 0; k < n; k++)
            {
                Assert.That(culled.ComputeDirectionalShadowMatricesAndCullingPrimitives(0, k, n,
                    n > 2 ? urp.cascade4Split : n > 1 ? new Vector3(urp.cascade2Split, 1, 0) : new Vector3(1, 0, 0),
                    side, 0.2f, out var view, out var proj, out _), Is.True);
                // doubles: at 4 km a float's own rounding is a good part of a hundredth of a texel
                double x = (double)view.m00 * point.x + (double)view.m01 * point.y + (double)view.m02 * point.z + view.m03;
                double y = (double)view.m10 * point.x + (double)view.m11 * point.y + (double)view.m12 * point.z + view.m13;
                size[k] = 2 / (proj.m00 * side);
                texels[k] = new Vector2(Part((x * proj.m00 + proj.m03) * side / 2), Part((y * proj.m11 + proj.m13) * side / 2));
            }
        }

        static float Part(double t) => (float)(t - Math.Floor(t));
    }
}
