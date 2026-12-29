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
            var wildwood = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = 78.5, pitch = 11.7, fov = 75, eye = 1.7 };
            InVail(wildwood, (trees, cam, rt) =>
            {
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
                TestContext.WriteLine($"queues near to far {string.Join(" ", queues)}");
                for (int k = 1; k < queues.Length; k++)
                    Assert.That(queues[k], Is.GreaterThan(queues[k - 1]), $"draw {nearToFar[k]} goes after draw {nearToFar[k - 1]}");
                Assert.That(queues[queues.Length - 1], Is.LessThanOrEqualTo((int)RenderQueue.GeometryLast), "the trees stay in the opaque pass");
                Same(own, ordered);
            });
        }

        /// <summary>
        /// in a dense stand: a close tree's near parts first (TreeRenderer.closeOrder) gives the picture its one order does, and the
        /// limit on the close trees (TreeRenderer.closeMost) holds in the cull's own count
        /// </summary>
        [Test]
        public void CloseTreesDrawTheirNearPartsFirstAndStayUnderTheirLimit()
        {
            InVail(new EyePose { id = "glade", x = -2055.0, y = 1621.0, h = 148.0, pitch = -3, fov = 68, eye = 2.5 }, (trees, cam, rt) =>
            {
                trees.closeMost = 0;
                trees.closeOrder = false;
                var one = Shoot(cam, rt);
                long all = trees.DrawnClose();
                trees.closeOrder = true;
                var two = Shoot(cam, rt);
                Assert.That(all, Is.GreaterThan(15), "a dense stand");
                Assert.AreEqual(all, trees.DrawnClose(), "each in one of its two orders");
                Same(one, two);
                trees.closeMost = 8;
                Object.DestroyImmediate(Shoot(cam, rt));
                TestContext.WriteLine($"{all} close trees, {trees.DrawnClose()} under the limit, to {trees.CloseEdge:F1} m");
                Assert.That(trees.DrawnClose(), Is.InRange(4, 11), "about the nearest 8");
            });
        }

        static void InVail(EyePose pose, System.Action<TreeRenderer, Camera, RenderTexture> test)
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
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.SettleTrees(trees, cam);

                test(trees, cam, rt);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        static void Same(Texture2D one, Texture2D other)
        {
            var a = one.GetPixels32(); var b = other.GetPixels32();
            Object.DestroyImmediate(one); Object.DestroyImmediate(other);
            int differ = 0;
            for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b) differ++;
            Assert.AreEqual(0, differ, $"pixels that changed of {a.Length}");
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
