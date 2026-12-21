using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's shot of the view (P in the replay viewer and in the eye camera)</summary>
    public sealed partial class RideScene
    {
        /// <summary>
        /// the camera's view next frame as a PNG at <paramref name="path"/> (the UI is laid over the camera, so the caller
        /// hides the HUD first), and the same frame as a JPEG 90 at <paramref name="jpg"/> when given (the copy committed beside
        /// a compare spot); <paramref name="done"/> gets null, or the error that stopped the save
        /// </summary>
        public void SaveShot(string path, Action<Exception> done, string jpg = null) => StartCoroutine(Shot(_cam, path, jpg, done));

        /// <summary>a render request into a texture, as StillCapture does: it renders in batchmode too, where the screen does not</summary>
        static IEnumerator Shot(Camera cam, string path, string jpg, Action<Exception> done)
        {
            yield return null; // the HUD's hidden state reaches the UI's texture
            var rt = RenderTexture.GetTemporary(cam.pixelWidth, cam.pixelHeight, 24);
            Texture2D tex = null;
            Exception error = null;
            var prev = RenderTexture.active;
            try
            {
                var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                RenderTexture.active = rt;
                tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                if (jpg != null) File.WriteAllBytes(jpg, tex.EncodeToJPG(90));
            }
            catch (Exception e) { error = e; }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (tex != null) Destroy(tex);
            }
            done(error);
        }
    }
}
