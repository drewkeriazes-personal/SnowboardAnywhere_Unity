using System.Collections.Generic;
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
    /// LOD0's one-quad cards past the mid edge (TreeRenderer.midCards): at Mid-Vail Wildwood looking east, the LOD0 trees
    /// past 300 m move to the mid draws, the picture barely changes, and the rocks after the trees' draws still draw. On
    /// the GPU, needs packs/vail.
    /// The scene keeps StillCapture's flat light: the test compares renders of one scene, so the light is not under test.
    /// </summary>
    public sealed class TreeMidCardsTests
    {
        const int W = 960, H = 540;

        [Test]
        public void PastTheMidEdgeLod0DrawsOneQuadCards()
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
                var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = 78.5, pitch = 11.7, fov = 75, eye = 1.7 };
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.SettleTrees(trees, cam); // a rock waits for the tree kit to be up
                var rocks = new Rocks(stream, terrain.Moguls.Ground, trees, null);
                for (int i = 0; i < 20000; i++)
                {
                    stream.Apply();
                    rocks.Update(pose.x, pose.y, pose.x, pose.y);
                    if (rocks.Pending == 0 && rocks.PlacedCells > 0) break;
                    System.Threading.Thread.Sleep(1);
                }
                StillCapture.SettleTrees(trees, cam);

                trees.midCards = 2000;
                var full = Shoot(cam, rt, trees, out long[] drawnFull);
                trees.midCards = 300;
                var mid = Shoot(cam, rt, trees, out long[] drawnMid);
                var (rocksMain, rocksShadow) = trees.DrawnExtras();

                var a = full.GetPixels32(); var b = mid.GetPixels32();
                int differ = 0;
                for (int i = 0; i < a.Length; i++)
                    if (Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)) > 16) differ++;
                TestContext.WriteLine($"drawn without the mid cards {string.Join(" ", drawnFull)}, with {string.Join(" ", drawnMid)}; "
                    + $"rocks live {trees.LiveIn(InstanceLayer.Rock).count} in {rocks.PlacedCells} cells, pending {rocks.Pending}, "
                    + $"drawn {rocksMain}, casting {rocksShadow}; {differ} of {a.Length} pixels moved more than 16");
                Assert.AreEqual(0, drawnFull[4], "with the mid edge past LOD0's reach, no tree takes the one-quad cards");
                Assert.That(drawnMid[4], Is.GreaterThan(drawnMid[0] / 2), "most LOD0 trees in view are past 300 m");
                Assert.That(drawnMid[0], Is.GreaterThanOrEqualTo(drawnFull[0]),
                    "every LOD0 tree still drawn (the crossfade draws some twice)");
                Assert.That(differ, Is.LessThan(a.Length / 50), "pixels that moved");
                Assert.That(rocksMain, Is.GreaterThan(0), "rocks after the trees' draws still draw");
                Assert.That(rocksShadow, Is.GreaterThan(0), "and cast");
                Object.DestroyImmediate(full); Object.DestroyImmediate(mid);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>
        /// two frames, so the occlusion test runs on the second as it does while riding; drawn: per LOD, then the one-quad LOD0
        /// </summary>
        static Texture2D Shoot(Camera cam, RenderTexture rt, TreeRenderer trees, out long[] drawn)
        {
            trees.Tick(cam.transform.position);
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            var tex = StillCapture.Render(cam, rt);
            drawn = new List<long>(trees.DrawnPerLod()) { trees.DrawnMid() }.ToArray();
            return tex;
        }
    }
}
