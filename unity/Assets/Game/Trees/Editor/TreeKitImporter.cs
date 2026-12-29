using System.IO;
using SnowboardAnywhere.Game.Trees.Kit;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>
    /// Imports a baked tree kit (<see cref="KitFile"/>, written by <see cref="TreeKitBake"/>) as a <see cref="TreeKitAssets"/>
    /// with its textures and meshes as sub-assets, none of them readable, so a player keeps no CPU copy. The meshes turn
    /// from the TS frame to Unity's here: z flipped (positions, normals, the core's lean) and the winding reversed. The
    /// textures go to the GPU as BC7, a quarter of RGBA32's bytes: every atlas carries three or four live channels (albedo
    /// and its cut, the detail map's normal and translucency, the impostors' full normal and four snow masks), which BC5
    /// (two) and BC4 (one) would drop.
    /// </summary>
    [ScriptedImporter(5, "treekit")]
    public sealed class TreeKitImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            KitFile f;
            try { f = KitFile.Read(File.ReadAllBytes(ctx.assetPath)); }
            catch (InvalidDataException e) { ctx.LogImportError($"{ctx.assetPath}: {e.Message}"); return; }
            var kit = ScriptableObject.CreateInstance<TreeKitAssets>();
            kit.name = "TreeKit";
            ctx.AddObjectToAsset("kit", kit);
            ctx.SetMainObject(kit);
            Texture2D Add(Texture2D t)
            {
                t = Compress(ctx, t);
                Unreadable(t);
                ctx.AddObjectToAsset(t.name, t);
                return t;
            }
            kit.Atlas = Add(ToTexture(f.Atlas, "tree atlas", 4));
            kit.Detail = Add(ToTexture(f.Detail, "tree atlas detail", 4));
            kit.ImpAlbedo = Add(ToTexture(f.ImpAlbedo, "tree impostor albedo", 1));
            kit.ImpNormal = Add(ToTexture(f.ImpNormal, "tree impostor normal", 1));
            kit.ImpSnow = Add(ToTexture(f.ImpSnow, "tree impostor snow", 1));
            Mesh[] Meshes(KitMesh[] src, string name, bool ordered = false)
            {
                var o = new Mesh[src.Length];
                for (int i = 0; i < o.Length; i++)
                {
                    if (src[i] == null) continue;
                    o[i] = ToMesh(src[i], $"{name} {i / TreeSpecies.Variants}.{i % TreeSpecies.Variants}", ordered);
                    Unreadable(o[i]);
                    ctx.AddObjectToAsset(o[i].name, o[i]);
                }
                return o;
            }
            kit.Lod0 = Meshes(f.Lod0, "tree lod0");
            kit.Lod0Mid = Meshes(f.Lod0Mid, "tree lod0 mid");
            kit.Lod1 = Meshes(f.Lod1, "tree lod1");
            kit.Close = Meshes(f.Close, "tree close", true);
            var shrubs = Meshes(f.Shrubs, "shrub");
            for (int m = 0; m < shrubs.Length; m++)
            {
                int lod1 = ShrubKit.YoungLod1(m);
                if (lod1 >= 0) shrubs[m] = kit.Lod1[lod1];
            }
            kit.Shrubs = shrubs;
            kit.HalfW = System.Array.ConvertAll(f.HalfW, x => (float)x);
            kit.CrownRatio = f.CrownRatio;
            kit.MeanThrough = (float)CardMaps.MeanThrough(f.Atlas.Mips[0], f.Detail.Mips[0]);
        }

        /// <summary>an RGBA32 image with its own mips, clamped and trilinear</summary>
        public static Texture2D ToTexture(KitFile.Image img, string name, int aniso)
        {
            var t = new Texture2D(img.Width, img.Height, TextureFormat.RGBA32, img.Mips.Count, !img.Srgb)
            { name = name, filterMode = FilterMode.Trilinear, anisoLevel = aniso, wrapMode = TextureWrapMode.Clamp };
            for (int m = 0; m < img.Mips.Count; m++) t.SetPixelData(img.Mips[m], m);
            t.Apply(false, false);
            return t;
        }

        /// <summary>
        /// The texture in BC7 over its own mips, keeping its colour space. Each mip is compressed by itself:
        /// <c>CompressTexture</c> leaves a texture with mips alone unless its sides are powers of two, and the impostors are
        /// 1024 x 1280. One the compressor leaves as it was is an import error, and the kit still draws from the
        /// uncompressed one.
        /// </summary>
        static Texture2D Compress(AssetImportContext ctx, Texture2D t)
        {
            var o = new Texture2D(t.width, t.height, TextureFormat.BC7, t.mipmapCount, !t.isDataSRGB)
            { name = t.name, filterMode = t.filterMode, anisoLevel = t.anisoLevel, wrapMode = t.wrapMode };
            for (int m = 0; m < t.mipmapCount; m++)
            {
                var mip = WholeBlocks(t, m);
                EditorUtility.CompressTexture(mip, TextureFormat.BC7, TextureCompressionQuality.Normal);
                bool done = mip.format == TextureFormat.BC7;
                if (done) o.SetPixelData(mip.GetPixelData<byte>(0), m);
                else ctx.LogImportError($"{ctx.assetPath}: {t.name} mip {m} stayed {mip.format}, not BC7");
                Object.DestroyImmediate(mip);
                if (done) continue;
                Object.DestroyImmediate(o);
                return t;
            }
            o.Apply(false, false);
            Object.DestroyImmediate(t);
            return o;
        }

        /// <summary>one mip as a texture of its own, its last row and column repeated out to a whole 4 x 4 block</summary>
        static Texture2D WholeBlocks(Texture2D t, int m)
        {
            int w = Mathf.Max(1, t.width >> m), h = Mathf.Max(1, t.height >> m), wide = (w + 3) & ~3, high = (h + 3) & ~3;
            var from = t.GetPixelData<Color32>(m);
            var to = new Color32[wide * high];
            for (int y = 0; y < high; y++)
                for (int x = 0; x < wide; x++) to[y * wide + x] = from[Mathf.Min(y, h - 1) * w + Mathf.Min(x, w - 1)];
            var o = new Texture2D(wide, high, TextureFormat.RGBA32, false, !t.isDataSRGB);
            o.SetPixelData(to, 0);
            o.Apply(false, false);
            return o;
        }

        /// <summary>
        /// a kit mesh in Unity's frame: z flipped (positions, normals, the core's lean), winding reversed; with
        /// <paramref name="ordered"/> as two submeshes, its parts nearest +z first and nearest -z first (<see cref="CloseOrder"/>)
        /// </summary>
        public static Mesh ToMesh(KitMesh km, string name, bool ordered = false)
        {
            int n = km.VertexCount;
            var pos = new Vector3[n]; var nor = new Vector3[n]; var uv = new Vector2[n];
            var col = new Color[n]; var hrk = new Vector3[n]; var core = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(km.Pos[i * 3], km.Pos[i * 3 + 1], -km.Pos[i * 3 + 2]);
                nor[i] = new Vector3(km.Nor[i * 3], km.Nor[i * 3 + 1], -km.Nor[i * 3 + 2]);
                uv[i] = new Vector2(km.Uv[i * 2], km.Uv[i * 2 + 1]);
                col[i] = new Color(km.Col[i * 3], km.Col[i * 3 + 1], km.Col[i * 3 + 2], 1);
                hrk[i] = new Vector3(km.Hold[i], km.Root[i], km.Kind != null ? km.Kind[i] : KitMesh.Plain);
                core[i] = new Vector4(km.Core[i * 4], km.Core[i * 4 + 1], km.Core[i * 4 + 2], -km.Core[i * 4 + 3]);
            }
            var m = new Mesh { name = name };
            m.SetVertices(pos); m.SetNormals(nor); m.SetUVs(0, uv); m.SetColors(col); m.SetUVs(1, hrk); m.SetUVs(2, core);
            m.subMeshCount = ordered ? TreeDrawMap.CloseOrders : 1;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                // Unity's +z is the kit's -z
                int[] of = ordered ? CloseOrder.Of(km, front: s == 1) : km.Idx, idx = new int[of.Length];
                for (int i = 0; i < idx.Length; i += 3) { idx[i] = of[i]; idx[i + 1] = of[i + 2]; idx[i + 2] = of[i + 1]; }
                m.SetIndices(idx, MeshTopology.Triangles, s);
            }
            m.bounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(3, 1.2f, 3));
            return m;
        }

        /// <summary>drop the CPU copy a player would keep (the asset still stores the data)</summary>
        static void Unreadable(Object o)
        {
            var so = new SerializedObject(o);
            so.FindProperty("m_IsReadable").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
