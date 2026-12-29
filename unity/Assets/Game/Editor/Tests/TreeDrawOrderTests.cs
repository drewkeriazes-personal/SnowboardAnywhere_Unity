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
    /// The tree draws go near first (TreeRenderer.nearFirst): the close trees, the near cards, the one-quad cards, LOD1, LOD2, then the
    /// impostors, and at Mid-Vail Wildwood looking east, on a 4x MSAA target as the game's frame is, the picture is the same
    /// to the pixel as in the shader's own order. On the GPU, needs packs/vail.
    /// The scene keeps StillCapture's flat light: the test compares renders of one scene, so the light is not under test.
    /// </summary>
    public sealed class TreeDrawOrderTests
    {
        const int W = 960, H = 540;

        [Test]
        public void NearDrawsGoFirstAndThePictureHolds()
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

                trees.nearFirst = false;
                var own = Shoot(cam, rt);
                trees.nearFirst = true;
                var ordered = Shoot(cam, rt);
                int[] nearToFar = 
                {
                    TreeDrawMap.CloseDraws, 0, TreeDrawMap.MidDraws, TreeDrawMap.NearKits, 2 * TreeDrawMap.NearKits,
                    2 * TreeDrawMap.NearKits + 1,
                };
                var queues = System.Array.ConvertAll(nearToFar, d => trees.DrawMaterial(d).renderQueue);

                var a = own.GetPixels32(); var b = ordered.GetPixels32();
                int differ = 0;
                for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) differ++;
                TestContext.WriteLine($"queues near to far {string.Join(" ", queues)}; {differ} pixels differ");
                for (int k = 1; k < queues.Length; k++)
                    Assert.That(queues[k], Is.GreaterThan(queues[k - 1]), $"draw {nearToFar[k]} goes after draw {nearToFar[k - 1]}");
                Assert.That(queues[queues.Length - 1], Is.LessThanOrEqualTo((int)RenderQueue.GeometryLast), "the trees stay in the opaque pass");
                Assert.AreEqual(0, differ, $"pixels that changed of {a.Length}");
                Object.DestroyImmediate(own); Object.DestroyImmediate(ordered);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>three frames, so the occlusion runs on a depth drawn under the order being shot</summary>
        static Texture2D Shoot(Camera cam, RenderTexture rt)
        {
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            return StillCapture.Render(cam, rt);
        }
    }
}
