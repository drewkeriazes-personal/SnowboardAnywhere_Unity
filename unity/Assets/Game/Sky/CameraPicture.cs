using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// A camera's view drawn into a texture as the screen shows it. URP takes a target texture's format for its own working
    /// colour and ignores the HDR setting (UniversalRenderPipelineCore CreateRenderTextureDescriptor), so an 8-bit target
    /// cuts the light off at 1 before the atmosphere pass tone maps it: sunlit snow goes flat white in the picture and not
    /// on the screen. This draws into the format the screen's frame uses, then copies.
    /// </summary>
    public static class CameraPicture
    {
        public static void Render(Camera cam, RenderTexture target)
        {
            if (GraphicsFormatUtility.IsHDRFormat(target.graphicsFormat))
            {
                Draw(cam, target);
                return;
            }
            var desc = target.descriptor;
            desc.graphicsFormat = GraphicsFormat.B10G11R11_UFloatPack32; // PC_RPAsset's 32-bit HDR colour
            var hdr = RenderTexture.GetTemporary(desc);
            try
            {
                Draw(cam, hdr);
                Graphics.Blit(hdr, target);
            }
            finally { RenderTexture.ReleaseTemporary(hdr); }
        }

        /// <summary>a render request where the pipeline takes one: it draws in batchmode too, where the screen does not</summary>
        static void Draw(Camera cam, RenderTexture target)
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = target; cam.Render(); cam.targetTexture = null; }
        }
    }
}
