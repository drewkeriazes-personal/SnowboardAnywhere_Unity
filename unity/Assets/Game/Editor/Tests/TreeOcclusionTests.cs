using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The tree cull's occlusion test hides only trees no pixel showed: at Mid-Vail Wildwood, looking east and north (the
    /// dense forest), the frame with it draws far fewer trees and is the same picture; and with the eye moving, the LOD0
    /// trees' finer test (TreeRenderer.occlusionDetail) leaves out about as few pixels a frame late as the coarse one.
    /// On the GPU, needs packs/vail.
    /// The scene keeps StillCapture's flat light: the test compares renders of one scene, so the light is not under test.
    /// </summary>
    public sealed class TreeOcclusionTests
    {
        const int W = 960, H = 540;

        [TestCase(78.5, 11.7, 75)]
        [TestCase(357.3, 6.7, 90)]
        public void HiddenTreesAreSkippedAndThePictureHolds(double heading, double pitch, double fov) =>
            AtWildwood(heading, pitch, fov, (cam, trees, rt) =>
            {
                trees.occlusion = false;
                var all = Shoot(cam, rt, trees, out long[] drawnAll);
                // the first frame with it on only records its depth; the second is culled by it
                trees.occlusion = true;
                Object.DestroyImmediate(Shoot(cam, rt, trees, out long[] first));
                var culled = Shoot(cam, rt, trees, out long[] drawn);
                trees.occlusionDetail = 0;
                Object.DestroyImmediate(Shoot(cam, rt, trees, out long[] coarse));
                trees.occlusionDetail = 2;

                long differ = Differ(all, culled);
                TestContext.WriteLine($"drawn without {string.Join(" ", drawnAll)}, first frame {string.Join(" ", first)}, "
                    + $"with {string.Join(" ", drawn)}, with the coarse test only {string.Join(" ", coarse)}; {differ} pixels differ");
                Assert.That(first, Is.EqualTo(drawnAll), "a camera with no depth from a frame before hides nothing");
                Assert.That(drawn[0], Is.LessThan(drawnAll[0] * 0.75), "LOD0 trees behind the stand's front rows are skipped");
                Assert.That(drawn[3], Is.LessThan(drawnAll[3] * 0.75), "impostors behind the near hill are skipped");
                Assert.That(drawn[0], Is.LessThan(coarse[0] * 0.9), "the finer test skips LOD0 trees the coarse one lets through");
                Assert.AreEqual(coarse[3], drawn[3], "the other LODs keep the coarse test");
                Assert.AreEqual(0, differ, $"pixels that changed of {W * H}");
                Object.DestroyImmediate(all); Object.DestroyImmediate(culled);
            });

        /// <summary>
        /// as the game draws: 4x MSAA, whose samples the occlusion reads itself, and a renderer with no features, so URP runs no
        /// depth and normals prepass (one draws every near tree twice)
        /// </summary>
        [Test]
        public void HiddenTreesAreSkippedUnderMsaaWithNoPrepass()
        {
            var renderer = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>(
                "Assets/Settings/PC_Renderer.asset");
            Assert.That(renderer.rendererFeatures, Is.Empty, "no feature that asks for a prepass");
            AtWildwood(78.5, 11.7, 75, (cam, trees, rt) =>
            {
                trees.occlusion = false;
                var all = Shoot(cam, rt, trees, out long[] drawnAll);
                trees.occlusion = true;
                Object.DestroyImmediate(Shoot(cam, rt, trees, out _));
                var culled = Shoot(cam, rt, trees, out long[] drawn);
                long differ = Differ(all, culled);
                Object.DestroyImmediate(all); Object.DestroyImmediate(culled);
                TestContext.WriteLine($"LOD0 {drawnAll[0]} without the test, {drawn[0]} with it; {differ} pixels differ");
                Assert.That(drawn[0], Is.LessThan(drawnAll[0] * 0.75), "LOD0 trees behind the front rows are skipped");
                Assert.That(differ, Is.LessThanOrEqualTo(W * H / 1000), "at most 0.1% of the pixels");
            }, samples: 4);
        }

        /// <summary>sideways at 15 m/s and 60 fps, then one cut too far to trust the frame before</summary>
        const float Step = 0.25f, Cut = 6;
        const int Frames = 24;

        [TestCase(78.5, 11.7, 75)]
        [TestCase(357.3, 6.7, 90)]
        public void MovingEyeMissesNoMoreWithTheFinerTest(double heading, double pitch, double fov) =>
            AtWildwood(heading, pitch, fov, (cam, trees, rt) =>
            {
                Vector3 start = cam.transform.position, side = cam.transform.right;

                trees.occlusion = false;
                var truth = Ride(cam, rt, start, side);
                trees.occlusion = true;
                trees.occlusionDetail = 0;
                var coarse = Missed(truth, Ride(cam, rt, start, side));
                trees.occlusionDetail = 2;
                var fine = Missed(truth, Ride(cam, rt, start, side));
                foreach (var f in truth) Object.DestroyImmediate(f);

                long sumCoarse = 0, sumFine = 0;
                for (int i = 0; i < Frames; i++) { sumCoarse += coarse[i]; sumFine += fine[i]; }
                TestContext.WriteLine($"pixels missed a frame, coarse {string.Join(" ", coarse)} (sum {sumCoarse}), "
                    + $"finer {string.Join(" ", fine)} (sum {sumFine}), after the cut {coarse[Frames]} and {fine[Frames]}");
                // a quarter more, or a few pixels: the coarse test itself misses a pixel here and there over the path
                Assert.That(sumFine, Is.LessThanOrEqualTo(Mathf.Max(sumCoarse * 1.25f, sumCoarse + 10)),
                    "the finer test leaves out more pixels on the move");
                for (int i = 0; i < Frames; i++)
                    Assert.That(fine[i], Is.LessThanOrEqualTo(W * H / 1000), $"frame {i} leaves out over 0.1% of its pixels");
                Assert.AreEqual(0, fine[Frames], "a camera that jumped tests nothing");
            });

        /// <summary>the eye at Mid-Vail Wildwood looking along heading, the terrain and trees settled, then body</summary>
        internal static void AtWildwood(double heading, double pitch, double fov, System.Action<Camera, TreeRenderer, RenderTexture> body,
            int samples = 1)
        {
            string vail = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(vail, "meta.json"))) Assert.Ignore($"no vail pack at {vail} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = samples };
            try
            {
                var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = heading, pitch = pitch, fov = fov, eye = 1.7 };
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.SettleTrees(trees, cam);
                body(cam, trees, rt);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>the pixels whose colour differs between two frames</summary>
        internal static long Differ(Texture2D x, Texture2D y)
        {
            var a = x.GetPixels32(); var b = y.GetPixels32();
            long n = 0;
            for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) n++;
            return n;
        }

        /// <summary>
        /// a frame at the start (whose depth the first step is culled by, and thrown away), then Frames steps sideways and
        /// one cut further: Frames + 1 frames
        /// </summary>
        static Texture2D[] Ride(Camera cam, RenderTexture rt, Vector3 start, Vector3 side)
        {
            cam.transform.position = start;
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            var frames = new Texture2D[Frames + 1];
            for (int i = 0; i <= Frames; i++)
            {
                cam.transform.position = start + side * (Step * Mathf.Min(i + 1, Frames) + (i == Frames ? Cut : 0));
                frames[i] = StillCapture.Render(cam, rt);
            }
            return frames;
        }

        /// <summary>per frame, the pixels that differ from the frame with no occlusion at the same pose (the frames destroyed)</summary>
        static long[] Missed(Texture2D[] truth, Texture2D[] frames)
        {
            var n = new long[frames.Length];
            for (int f = 0; f < frames.Length; f++) { n[f] = Differ(truth[f], frames[f]); Object.DestroyImmediate(frames[f]); }
            return n;
        }

        static Texture2D Shoot(Camera cam, RenderTexture rt, TreeRenderer trees, out long[] drawn)
        {
            var tex = StillCapture.Render(cam, rt);
            drawn = trees.DrawnPerLod();
            return tex;
        }
    }
}
