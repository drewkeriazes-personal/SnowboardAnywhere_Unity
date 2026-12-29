using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The game draws with 4x MSAA as TS's canvas does, the trees switch to alpha to coverage only
    /// where the frame is multisampled, and the atmosphere pass keeps a part-covered pixel's blend with the sky.
    /// </summary>
    public sealed class MsaaTests
    {
        [Test]
        public void StandaloneDrawsWith4xMsaa()
        {
            int pc = Array.IndexOf(QualitySettings.names, "PC");
            Assert.That(pc, Is.GreaterThanOrEqualTo(0), "the PC quality level");
            var urp = QualitySettings.GetRenderPipelineAssetAt(pc) as UniversalRenderPipelineAsset;
            Assert.NotNull(urp, "PC has a URP asset");
            Assert.AreEqual(4, urp.msaaSampleCount);
        }

        [TestCase(4, true, 0, ExpectedResult = true, TestName = "Back buffer, asset 4x")]
        [TestCase(4, true, 4, ExpectedResult = true, TestName = "4x target texture")]
        [TestCase(4, true, 1, ExpectedResult = false, TestName = "1x target texture")]
        [TestCase(4, false, 0, ExpectedResult = false, TestName = "Camera without MSAA")]
        [TestCase(1, true, 4, ExpectedResult = false, TestName = "Asset without MSAA")]
        public bool AlphaToCoverageFollowsTheSampleCount(int assetSamples, bool allowMsaa, int targetSamples)
        {
            var urp = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            var cam = new GameObject("cam").AddComponent<Camera>();
            RenderTexture rt = targetSamples > 0 ? new RenderTexture(8, 8, 24) { antiAliasing = targetSamples } : null;
            try
            {
                urp.msaaSampleCount = assetSamples;
                cam.allowMSAA = allowMsaa;
                cam.targetTexture = rt;
                return TreeRenderer.Multisampled(cam, urp);
            }
            finally
            {
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(cam.gameObject);
                UnityEngine.Object.DestroyImmediate(urp);
                if (rt != null) UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        const int W = 960, H = 540;

        /// <summary>
        /// Mid-Vail Wildwood east (the card's spot) under the sky, at 4x and 1x: the sky and the hazed ground come out
        /// the same, and the 4x frame has soft edges where tree tops and the ridge meet the sky. The pass reads every depth
        /// sample at 4x: URP binds them on D3D and macOS, and a URP that resolves them in hardware there fails here first.
        /// On the GPU, needs packs/vail.
        /// </summary>
        [Test]
        public void TheAtmosphereKeepsEdgesSoftUnderMsaa()
        {
            var cam = Wildwood(out _, out var sky);
            var rt4 = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var rt1 = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            try
            {
                var a = StillCapture.Render(cam, rt4);
                Assert.IsTrue(sky.ReadsDepthSamples, $"the 4x depth samples are bound on {SystemInfo.graphicsDeviceType}"
                    + " (else edges against the sky go hard: the #404 row in docs/port-decisions.md)");
                var b = StillCapture.Render(cam, rt1);
                Assert.IsFalse(sky.ReadsDepthSamples, "1x reads the one depth");
                string dir = Environment.GetEnvironmentVariable("SBA_STILLS");
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, "msaa-4x.png"), a.EncodeToPNG());
                    File.WriteAllBytes(Path.Combine(dir, "msaa-1x.png"), b.EncodeToPNG());
                }
                var p4 = a.GetPixels32(); var p1 = b.GetPixels32();
                // rows are bottom up: the top quarter is mostly sky, the bottom quarter the hazed slope and its trees
                double skyDiff = MeanDiff(p4, p1, H * 3 / 4, H), groundDiff = MeanDiff(p4, p1, 0, H / 4);
                double soft4 = SoftEdges(p4), soft1 = SoftEdges(p1);
                TestContext.WriteLine($"mean difference sky {skyDiff:F2}, ground {groundDiff:F2}; "
                    + $"blended share of the edges against the sky 4x {soft4:F3}, 1x {soft1:F3}");
                Assert.That(skyDiff, Is.LessThan(2.0), "the sky at 4x is the 1x sky");
                Assert.That(groundDiff, Is.LessThan(4.0), "the hazed ground at 4x is the 1x ground");
                // 4x about 0.41, 1x about 0.03. Taking any sky sample as a sky pixel (URP's farthest depth) paints the blended
                // pixels as sky: done to the 4x picture, that leaves 0.18 or less
                Assert.That(soft4, Is.GreaterThan(0.3), "edges against the sky are blended at 4x");
                Assert.That(soft1, Is.LessThan(0.1), "and hard at 1x, or this measures something else");
                UnityEngine.Object.DestroyImmediate(a); UnityEngine.Object.DestroyImmediate(b);
            }
            finally
            {
                rt4.Release(); rt1.Release();
                UnityEngine.Object.DestroyImmediate(rt4); UnityEngine.Object.DestroyImmediate(rt1);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>
        /// Every tree LOD and the shrubs take alpha to coverage from the camera's target each Draw (the only writer; the
        /// shaders' default is the alpha test); the young firs always alpha test, as TS Shrubs.ts. On the GPU, needs packs/vail.
        /// </summary>
        [Test]
        public void EveryTreeLodFollowsTheMsaaRule()
        {
            var cam = Wildwood(out var trees, out _);
            var rt1 = new RenderTexture(64, 64, 24) { antiAliasing = 1 };
            var rt4 = new RenderTexture(64, 64, 24) { antiAliasing = 4 };
            try
            {
                var near = Array.FindAll(Resources.FindObjectsOfTypeAll<Material>(), m => m.shader == trees.nearShader);
                Assert.AreEqual(7, near.Length,
                    "the close trees, LOD0 (shadow casters, full cards, one-quad cards), LOD1, shrub and young conifer materials");
                var far = Array.FindAll(Resources.FindObjectsOfTypeAll<Material>(), m => m.shader == trees.farShader);
                Assert.AreEqual(2, far.Length, "LOD2 and impostor materials");
                foreach (var (rt, a2c) in new[] { (rt1, 0f), (rt4, 1f) })
                {
                    cam.targetTexture = rt;
                    trees.Draw(cam);
                    cam.targetTexture = null;
                    foreach (var m in near.Concat(far))
                        Assert.AreEqual(m.name == "shrubs young conifers" ? 0 : a2c, m.GetFloat("_A2C"),
                            $"{m.name} LOD{m.GetFloat("_Lod")} at {rt.antiAliasing}x");
                }
                // the far switch drops LOD2 and the impostors back to the alpha test, and only them
                trees.farAlphaToCoverage = false;
                cam.targetTexture = rt4;
                trees.Draw(cam);
                cam.targetTexture = null;
                foreach (var m in far) Assert.AreEqual(0, m.GetFloat("_A2C"), $"LOD{m.GetFloat("_Lod")} with the far switch off");
                Assert.AreEqual(6, near.Count(m => m.GetFloat("_A2C") == 1), "the near LODs but the young conifers keep it");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rt1); UnityEngine.Object.DestroyImmediate(rt4);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>
        /// Mid-Vail Wildwood east (the card's spot) in a new scene, its terrain and trees settled; ignored without a pack or
        /// a GPU
        /// </summary>
        static Camera Wildwood(out TreeRenderer trees, out SkyRig sky)
        {
            string vail = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(vail, "meta.json"))) Assert.Ignore($"no vail pack at {vail} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain, out sky);
            trees = StillCapture.MakeTrees(stream.Reader, cam);
            var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = 78.5, pitch = 11.7, fov = 75, eye = 1.7 };
            EyeCamera.Place(cam, pose, terrain.GroundNow);
            StillCapture.Settle(terrain, cam);
            EyeCamera.Place(cam, pose, terrain.GroundNow);
            StillCapture.SettleTrees(trees, cam);
            trees.occlusion = false;
            return cam;
        }

        /// <summary>the mean absolute RGB difference (0 to 255) over rows [y0, y1)</summary>
        static double MeanDiff(Color32[] a, Color32[] b, int y0, int y1)
        {
            double sum = 0;
            for (int i = y0 * W; i < y1 * W; i++) sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return sum / (3.0 * (y1 - y0) * W);
        }

        /// <summary>
        /// Of the pixels with blue sky directly above and a dark surface directly below, the share whose colour lies well
        /// inside the step between them: the blended pixels of an edge against the sky. In blue, where trees stand out from
        /// a deep sky as they do from a pale one; brightness has them nearly level, and counts trees against snow.
        /// </summary>
        static double SoftEdges(Color32[] p)
        {
            int soft = 0, edges = 0;
            for (int y = 1; y < H - 1; y++)
                for (int x = 0; x < W; x++)
                {
                    Color32 up = p[(y + 1) * W + x], down = p[(y - 1) * W + x];
                    if (!IsSky(up) || IsSky(down) || up.b - down.b < 60) continue;
                    edges++;
                    float t = (p[y * W + x].b - down.b) / (float)(up.b - down.b);
                    if (t > 0.2f && t < 0.8f) soft++;
                }
            Assert.That(edges, Is.GreaterThan(300), "the view has trees against blue sky");
            return soft / (double)edges;
        }

        /// <summary>blue sky, not cloud or snow: shaded snow's blue is at most about 50 over its red</summary>
        static bool IsSky(Color32 c) => c.b - c.r >= 80;
    }
}
