using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>StillCapture -treedump: the forest's atlases as PNGs, a look at the bakes</summary>
    public static class TreeDump
    {
        /// <summary>the card atlas, its detail map, the impostor atlases and, once baked, the clump atlases</summary>
        public static void Write(TreeRenderer trees, string dir)
        {
            Directory.CreateDirectory(dir);
            var kit = trees.Kit;
            if (kit != null)
            {
                Save(kit.Atlas, dir, "tree-atlas", true); Save(kit.Detail, dir, "tree-atlas-detail", false);
                Save(kit.ImpAlbedo, dir, "impostor-albedo", true); Save(kit.ImpNormal, dir, "impostor-normal", false);
                Save(kit.ImpSnow, dir, "impostor-snow", false);
            }
            var c = trees.Clumps;
            if (c?.Albedo != null)
            {
                Save(c.Albedo, dir, "clump-albedo", true); Save(c.Normal, dir, "clump-normal", false);
                Save(c.Snow, dir, "clump-snow", false);
            }
        }

        /// <summary>a texture's level 0 as a PNG</summary>
        static void Save(Texture t, string dir, string name, bool srgb)
        {
            var format = srgb ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm;
            byte[] png = ImageConversion.EncodeArrayToPNG(Pixels(t, srgb, 0), format, (uint)t.width, (uint)t.height);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), png);
        }

        /// <summary>
        /// One mip of any texture, compressed or not, as RGBA32 bytes from the GPU (an sRGB one stays encoded), row 0 at
        /// the bottom. A blit to the level's size samples exactly that level: the footprint is 2^mip texels on both axes.
        /// </summary>
        public static byte[] Pixels(Texture t, bool srgb, int mip)
        {
            int w = System.Math.Max(1, t.width >> mip), h = System.Math.Max(1, t.height >> mip);
            var space = srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, space);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgb);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            byte[] o = tex.GetRawTextureData();
            Object.DestroyImmediate(tex);
            return o;
        }
    }
}
