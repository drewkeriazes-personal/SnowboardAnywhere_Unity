using System;
using System.IO;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The menu's kept still: the frame the menu went live on, saved in the player's folder and shown on later loads ahead
    /// of the shipped still, so it is this player's own quality, window and build. The key is the game build, the pack
    /// build, the shot, its conditions and the Quality preset; any of them changing reads as no still. One still per
    /// shot. Port of game/src/ui/MenuStill.ts (Cache Storage there, a JPEG and its key file here).
    /// </summary>
    public sealed class MenuStillKeep
    {
        /// <summary>TS toBlob's 0.85</summary>
        const int JpegQuality = 85;

        readonly string _build, _slug, _packBuild;
        readonly AttractShot _shot;

        /// <summary>the kept JPEG; its key is in the file beside it</summary>
        public string Jpg { get; }
        string KeyFile => Jpg + ".key";

        /// <summary>`build`: the game build, never empty (the Editor keeps none, <see cref="ForThisBuild"/>)</summary>
        public MenuStillKeep(string profileDir, string build, string slug, string packBuild, AttractShot shot)
        {
            _build = build;
            _slug = slug;
            _packBuild = packBuild;
            _shot = shot;
            Jpg = Path.Combine(profileDir, "menu-still", slug, shot.id + ".jpg");
        }

        /// <summary>
        /// The keep for a player build, or null in the Editor, which has no build id (an edit would show an old frame, as
        /// TS keeps none on its dev server).
        /// </summary>
        public static MenuStillKeep ForThisBuild(string profileDir, string slug, string packBuild, AttractShot shot) =>
            Application.isEditor || string.IsNullOrEmpty(Application.buildGUID) ? null
                : new MenuStillKeep(profileDir, $"{Application.version}-{Application.buildGUID}", slug, packBuild, shot);

        public string Key(string quality) =>
            string.Join("/", _build, _slug, _packBuild ?? "nobuild", _shot.id, _shot.conditions.Key, quality);

        /// <summary>the kept JPEG for this key, or null</summary>
        public string Kept(string quality)
        {
            try
            {
                return File.Exists(Jpg) && File.Exists(KeyFile) && File.ReadAllText(KeyFile) == Key(quality) ? Jpg : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Keep what `cam` draws now: one more render of it into an sRGB target the window's size (the same renderer, post
        /// and lens as the screen, without the menu over it), read back without a stall and encoded on a worker.
        /// </summary>
        public void Save(Camera cam, string quality)
        {
            var rt = Shoot(cam);
            int w = rt.width, h = rt.height;
            var format = rt.graphicsFormat;
            string key = Key(quality);
            AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, r =>
            {
                RenderTexture.ReleaseTemporary(rt);
                if (r.hasError)
                {
                    Debug.LogWarning("Menu still: the frame could not be read back; none kept");
                    return;
                }
                var px = r.GetData<byte>().ToArray();
                _ = Task.Run(() => Write(px, format, w, h, key)).ContinueWith(
                    t => Debug.LogWarning($"Menu still: not kept ({t.Exception?.GetBaseException().Message})"),
                    TaskContinuationOptions.OnlyOnFaulted);
            });
        }

        /// <summary>one render of `cam` into a temporary sRGB target the window's size, which the caller releases</summary>
        public static RenderTexture Shoot(Camera cam)
        {
            int w = Math.Max(1, Screen.width), h = Math.Max(1, Screen.height);
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            return rt;
        }

        /// <summary>the pixels as the kept JPEG and its key, each through a temp file so a crash never leaves half of one</summary>
        public void Write(byte[] pixels, GraphicsFormat format, int w, int h, string key)
        {
            try
            {
                byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, format, (uint)w, (uint)h, 0, JpegQuality);
                Directory.CreateDirectory(Path.GetDirectoryName(Jpg));
                Replace(Jpg, jpg);
                Replace(KeyFile, System.Text.Encoding.UTF8.GetBytes(key));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Menu still: not kept ({e.Message})");
            }
        }

        static void Replace(string path, byte[] bytes)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        /// <summary>a JPEG as a texture for the menu, or null when it is missing or does not decode (the menu does without)</summary>
        public static Texture2D Load(string path)
        {
            if (path == null) return null;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "menu still", wrapMode = TextureWrapMode.Clamp };
            if (tex.LoadImage(bytes, true)) return tex;
            UnityEngine.Object.DestroyImmediate(tex);
            return null;
        }
    }
}
