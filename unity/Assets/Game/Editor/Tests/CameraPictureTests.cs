using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// A still is drawn with the screen's HDR colour: an 8-bit working colour cuts sunlit snow off at 1 before the tone curve
    /// </summary>
    public sealed class CameraPictureTests
    {
        [TestCase(1), TestCase(4)]
        public void AnEightBitPictureIsDrawnInHdr(int samples)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            var cam = new GameObject("cam").AddComponent<Camera>();
            var rt = new RenderTexture(16, 16, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = samples };
            GraphicsFormat? drawn = null;
            int drawnSamples = 0;
            void Look(ScriptableRenderContext _, Camera c)
            {
                if (c != cam || c.targetTexture == null) return;
                drawn = c.targetTexture.graphicsFormat;
                drawnSamples = c.targetTexture.antiAliasing;
            }
            RenderPipelineManager.beginCameraRendering += Look;
            try
            {
                CameraPicture.Render(cam, rt);
                Assert.IsTrue(drawn.HasValue, "the camera drew");
                Assert.IsTrue(GraphicsFormatUtility.IsHDRFormat(drawn.Value), $"drawn in {drawn}");
                Assert.AreEqual(samples, drawnSamples, "the picture's MSAA");
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= Look;
                Object.DestroyImmediate(cam.gameObject);
                Object.DestroyImmediate(rt);
            }
        }
    }
}
