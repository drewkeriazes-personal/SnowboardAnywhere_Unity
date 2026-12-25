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
    /// The trees wholly deeper than SSAO reads kept out of its prepass (TreeRenderer.ssaoDepth): at Mid-Vail Wildwood looking
    /// east, on a 4x MSAA target, with two URP Lit walls across the stand for SSAO to show on (the trees take none), one at
    /// 70 m eye depth on the left half and one at 72 m on the right. The picture is the same to the pixel with every tree in
    /// the prepass; trimming at 50 m and at 60 m moves pixels on the left and the right wall, so the walls see the trees round
    /// them. 75 m is about as deep as SSAO shows at all, less than one step of 8 bits under the midday exposure: its
    /// obscurance subtracts kBeta 0.004 times the depth (0.3 m, the Radius, at 75 m) and its result fades by (1 - depth /
    /// Falloff) squared (SSAO.hlsl), so walls at 80 to 99.5 m moved no pixel even with the trees 10 m in front of them
    /// trimmed. On the GPU, needs packs/vail.
    /// </summary>
    public sealed class TreeSsaoDepthGpuTests
    {
        const int W = 960, H = 540;

        [Test]
        public void TreesPastSsaosDepthLeaveThePrepassAndNoPixelMoves()
        {
            string vail = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(vail, "meta.json"))) Assert.Ignore($"no vail pack at {vail} (set SBA_PACKS)");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var trees = StillCapture.MakeTrees(stream.Reader, cam);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var lit = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.6f, 0.6f, 0.6f) };
            try
            {
                var pose = new EyePose { id = "wildwood", x = -1568.4, y = 1608.0, h = 78.5, pitch = 11.7, fov = 75, eye = 1.7 };
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                StillCapture.Settle(terrain, cam);
                EyeCamera.Place(cam, pose, terrain.GroundNow);
                Wall(cam, lit, 70, -1);
                Wall(cam, lit, 72, 1);
                StillCapture.SettleTrees(trees, cam);

                trees.ssaoDepth = 1e8f;
                var all = TreeSsaoPrepassGpuTests.Shoot(cam, rt, trees, out _);
                trees.ssaoDepth = TreeBands.SsaoDepth;
                var trimmed = TreeSsaoPrepassGpuTests.Shoot(cam, rt, trees, out _);
                trees.ssaoDepth = 50;
                var at50 = TreeSsaoPrepassGpuTests.Shoot(cam, rt, trees, out _);
                trees.ssaoDepth = 60;
                var at60 = TreeSsaoPrepassGpuTests.Shoot(cam, rt, trees, out _);

                var (left, right) = Differ(all, trimmed);
                var (left50, _) = Differ(all, at50);
                var (_, right60) = Differ(all, at60);
                TestContext.WriteLine($"pixels that differ from every tree in the prepass (left, right): at {TreeBands.SsaoDepth} m "
                    + $"{left}, {right}; at 50 m {left50} on the 70 m wall; at 60 m {right60} on the 72 m wall");
                Assert.AreEqual(0, left + right, "pixels that changed with the trees past SsaoDepth out of the prepass");
                Assert.Greater(left50, 0, "the 70 m wall shows the AO of trees 50 to 70 m off");
                Assert.Greater(right60, 0, "the 72 m wall shows the AO of trees 60 to 72 m off");
                foreach (var t in new[] { all, trimmed, at50, at60 }) Object.DestroyImmediate(t);
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(lit);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            }
        }

        /// <summary>a Lit quad square to the view at eye depth d, filling the left (side -1) or right (1) half of the frame</summary>
        static void Wall(Camera cam, Material lit, float d, int side)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(wall.GetComponent<Collider>());
            float halfH = d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.1f, halfW = halfH * cam.aspect;
            var t = cam.transform;
            wall.transform.SetPositionAndRotation(t.position + t.forward * d + t.right * (side * halfW * 0.5f), t.rotation);
            wall.transform.localScale = new Vector3(halfW, 2 * halfH, 1);
            var r = wall.GetComponent<MeshRenderer>();
            r.sharedMaterial = lit;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>the pixels that differ, in the left and the right half</summary>
        static (int left, int right) Differ(Texture2D a, Texture2D b)
        {
            var pa = a.GetPixels32(); var pb = b.GetPixels32();
            int left = 0, right = 0;
            for (int i = 0; i < pa.Length; i++)
                if (pa[i].r != pb[i].r || pa[i].g != pb[i].g || pa[i].b != pb[i].b)
                {
                    if (i % a.width < a.width / 2) left++;
                    else right++;
                }
            return (left, right);
        }
    }
}
