using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The trees take the shade of what stands between them and the sun (TreeNear.shader StandSun): at Mid-Vail Wildwood a wall
    /// put up toward the sun darkens them, and with the sun's shadows off, as on Low, it changes nothing. On the GPU, needs
    /// packs/vail.
    /// </summary>
    public sealed class TreeStandShadeTests
    {
        const int W = 640, H = 360;

        [Test]
        public void AWallTowardTheSunShadesTheTrees()
        {
            string vail = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(vail, "meta.json"))) Assert.Ignore($"no vail pack at {vail} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain, out var sky);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = 78.5, pitch = 11.7, fov = 75, eye = 1.7 };
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.SettleTrees(trees, cam);
                var toSun = -sky.Sun.transform.forward;
                wall.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * 60 + toSun * 150,
                    Quaternion.LookRotation(toSun));
                wall.transform.localScale = new Vector3(300, 300, 1);
                wall.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;

                sky.Sun.shadows = LightShadows.Soft;
                wall.SetActive(false);
                var open = Shoot(cam, rt);
                trees.drawTrees = false;
                var bare = Shoot(cam, rt);
                trees.drawTrees = true;
                wall.SetActive(true);
                var shaded = Shoot(cam, rt);
                sky.Sun.shadows = LightShadows.None;
                var low = Shoot(cam, rt);
                wall.SetActive(false);
                var lowOpen = Shoot(cam, rt);

                // the trees' own pixels: where hiding them shows something else
                double lit = 0, dark = 0, off = 0, offOpen = 0;
                int n = 0;
                for (int i = 0; i < open.Length; i++)
                {
                    if (Mathf.Abs(open[i].g - bare[i].g) + Mathf.Abs(open[i].b - bare[i].b) < 40) continue;
                    lit += open[i].g; dark += shaded[i].g; off += low[i].g; offOpen += lowOpen[i].g;
                    n++;
                }
                TestContext.WriteLine($"{n} tree pixels, mean green {lit / n:F1} in the open, {dark / n:F1} behind the wall; "
                    + $"no shadows: {offOpen / n:F1}, {off / n:F1}");
                Assert.That(n, Is.GreaterThan(5000), "the trees are in view");
                Assert.That(dark, Is.LessThan(0.85 * lit), "shaded behind the wall");
                Assert.That(off, Is.EqualTo(offOpen).Within(0.005 * offOpen), "no sun shadows, no shade");
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>three frames, so the occlusion runs on a depth drawn with what is being shot</summary>
        static Color32[] Shoot(Camera cam, RenderTexture rt)
        {
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            Object.DestroyImmediate(StillCapture.Render(cam, rt));
            var tex = StillCapture.Render(cam, rt);
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }
    }
}
