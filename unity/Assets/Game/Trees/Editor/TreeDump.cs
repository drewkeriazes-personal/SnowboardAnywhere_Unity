using System.IO;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>StillCapture -treedump: the forest's atlases as PNGs, a look at the bakes</summary>
    static class TreeDump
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
            var space = srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, space);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, !srgb);
            tex.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
