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
    /// The far trees kept out of the SSAO prepass (TreeRenderer.ssaoReach): at Mid-Vail Wildwood looking east, on a 4x MSAA
    /// target as the game's frame is, the picture is the same to the pixel, and the occlusion, which reads the frame's own
    /// samples, hides as many trees as with every tree in the prepass. On the GPU, needs packs/vail.
    /// The scene keeps StillCapture's flat light: the test compares renders of one scene, so the light is not under test.
    /// </summary>
    public sealed class TreeSsaoPrepassGpuTests
    {
        const int W = 960, H = 540;

        [Test]
        public void FarTreesLeaveThePrepassAndNothingElseMoves()
        {
            string vail = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(vail, "meta.json"))) Assert.Ignore($"no vail pack at {vail} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            try
            {
                var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = 78.5, pitch = 11.7, fov = 75, eye = 1.7 };
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.SettleTrees(trees, cam);

                trees.ssaoReach = 1e8f;
                var all = Shoot(cam, rt, trees, out long[] drawnAll);
                trees.ssaoReach = TreeBands.PrepassReach;
                var trimmed = Shoot(cam, rt, trees, out long[] drawn);

                var a = all.GetPixels32(); var b = trimmed.GetPixels32();
                int differ = 0;
                for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) differ++;
                TestContext.WriteLine($"drawn with every tree in the prepass {string.Join(" ", drawnAll)}, "
                    + $"with the far ones out {string.Join(" ", drawn)}; {differ} pixels differ");
                Assert.AreEqual(0, differ, $"pixels that changed of {a.Length}");
                for (int l = 0; l < 4; l++)
                    Assert.That(drawn[l], Is.LessThanOrEqualTo(drawnAll[l] * 1.02 + 10),
                        $"LOD {l}: the trees out of the prepass still hide the ones behind them");
                Object.DestroyImmediate(all); Object.DestroyImmediate(trimmed);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>three frames, so the occlusion runs on a depth drawn under the setting being shot</summary>
        internal static Texture2D Shoot(Camera cam, RenderTexture rt, TreeRenderer trees, out long[] drawn)
        {
            trees.Tick(cam.transform.position);
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            var tex = StillCapture.Render(cam, rt);
            drawn = trees.DrawnPerLod();
            return tex;
        }
    }
}
