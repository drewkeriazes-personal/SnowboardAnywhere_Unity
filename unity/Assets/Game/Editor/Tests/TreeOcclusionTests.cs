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
    /// dense forest), the frame with it draws far fewer trees and is the same picture. On the GPU, needs packs/vail.
    /// </summary>
    public sealed class TreeOcclusionTests
    {
        const int W = 960, H = 540;

        [TestCase(78.5, 11.7, 75)]
        [TestCase(357.3, 6.7, 90)]
        public void HiddenTreesAreSkippedAndThePictureHolds(double heading, double pitch, double fov)
        {
            string vail = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(vail, "meta.json"))) Assert.Ignore($"no vail pack at {vail} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = heading, pitch = pitch, fov = fov, eye = 1.7 };
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.SettleTrees(trees, cam);

                trees.occlusion = false;
                var all = Shoot(cam, rt, trees, out long[] drawnAll);
                // the first frame with it on only records its depth; the second is culled by it
                trees.occlusion = true;
                Object.DestroyImmediate(Shoot(cam, rt, trees, out long[] first));
                var culled = Shoot(cam, rt, trees, out long[] drawn);

                var a = all.GetPixels32(); var b = culled.GetPixels32();
                int differ = 0;
                for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) differ++;
                TestContext.WriteLine($"drawn without {string.Join(" ", drawnAll)}, first frame {string.Join(" ", first)}, "
                    + $"with {string.Join(" ", drawn)}; {differ} pixels differ");
                Assert.That(first, Is.EqualTo(drawnAll), "a camera with no depth from a frame before hides nothing");
                Assert.That(drawn[0], Is.LessThan(drawnAll[0] * 0.75), "LOD0 trees behind the stand's front rows are skipped");
                Assert.That(drawn[3], Is.LessThan(drawnAll[3] * 0.75), "impostors behind the near hill are skipped");
                Assert.AreEqual(0, differ, $"pixels that changed of {a.Length}");
                Object.DestroyImmediate(all); Object.DestroyImmediate(culled);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        static Texture2D Shoot(Camera cam, RenderTexture rt, TreeRenderer trees, out long[] drawn)
        {
            var tex = StillCapture.Render(cam, rt);
            drawn = trees.DrawnPerLod();
            return tex;
        }
    }
}
