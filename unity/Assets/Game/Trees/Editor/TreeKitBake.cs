using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees.EditorTools
{
    /// <summary>
    /// Bakes the tree kit into Trees/Resources/TreeKit.treekit, which the game loads (<see cref="TreeKitAssets"/>): the card
    /// atlas (<see cref="TreeAtlas"/>) and its detail map (<see cref="CardMaps"/>, <see cref="SnowCatch"/>), the LOD meshes
    /// for the shipped contract's species (<see cref="TreeShapes"/>, <see cref="ShrubShapes"/>), and the
    /// impostor atlases rendered from LOD0 on the
    /// GPU (TS TreeKit.bake): 8 views a species round its trunk at 6 degrees up, a row per species, 128 px tiles, albedo
    /// (sRGB), normal and snow mask, each with its GPU mips, the albedo's alpha rebuilt so each tile keeps its coverage at the
    /// far shader's cut (<see cref="CoverageMips"/>). Bake again after a change to any of those or to the contract's
    /// crown ratios; TreeKitAssetTests fails until then. The same code bakes the same bytes.
    ///   Menu: Game > Trees > Bake tree kit
    ///   Batchmode: Unity.exe -batchmode -quit -projectPath unity
    ///     -executeMethod SnowboardAnywhere.Game.Trees.EditorTools.TreeKitBake.Run -logFile -
    /// </summary>
    public static class TreeKitBake
    {
        public const string AssetPath = "Assets/Game/Trees/Resources/TreeKit.treekit";
        const string BakeShaderPath = "Assets/Game/Trees/Shaders/TreeBake.shader";
        const int Angles = TreeKitGpu.Angles, Tile = TreeKitGpu.Tile;
        // TreeFar.shader's cut (alpha 0.4), the share the impostor albedo's mips keep per tile down to tiles of 2 px
        public const byte FarCut = 102;
        public const int FarMinTile = 2;

        [MenuItem("Game/Trees/Bake tree kit")]
        public static void Menu() => Write();

        /// <summary>batchmode: bake, write, import; exit 1 on a failure or a broken budget (<see cref="TreeKitBudget"/>)</summary>
        public static void Run()
        {
            try { EditorApplication.Exit(Write().Count == 0 ? 0 : 1); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>bake, write and import the kit, log its budget table; the budgets it breaks (it is written all the same)</summary>
        public static List<string> Write()
        {
            var t0 = DateTime.UtcNow;
            var kit = Bake(ShippedContract.Value.Species);
            var bytes = kit.Write();
            File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), AssetPath), bytes);
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate);
            Debug.Log($"TreeKitBake: {AssetPath}, {bytes.Length / 1048576.0:F1} MB in {(DateTime.UtcNow - t0).TotalSeconds:F1} s\n"
                + TreeKitBudget.Table(kit));
            var breaks = TreeKitBudget.Breaks(kit);
            foreach (var b in breaks) Debug.LogError($"TreeKitBake: budget broken: {b}");
            return breaks;
        }

        /// <summary>the whole kit for these species rules: the CPU parts, then the impostors on the GPU</summary>
        public static KitFile Bake(SpeciesRule species)
        {
            var atlas = TreeAtlas.Build();
            var detail = CardMaps.Mips(CardMaps.Build(atlas.Mips[0]));
            SnowCatch.Lay(detail, atlas);
            var (l0, l1) = TreeShapes.Build(species, atlas.CellMean, atlas.BarkMean);
            var f = new KitFile
            {
                Atlas = new KitFile.Image { Width = TreeAtlas.Size, Height = TreeAtlas.Size, Srgb = true, Mips = atlas.Mips },
                Detail = new KitFile.Image { Width = TreeAtlas.Size, Height = TreeAtlas.Size, Mips = detail },
                Lod0 = l0.SelectMany(v => v).ToArray(),
                Lod0Mid = TreeShapes.Lod0Chords(species, atlas.CellMean, atlas.BarkMean).SelectMany(v => v).ToArray(),
                Lod1 = l1.SelectMany(v => v).ToArray(),
                Close = TreeShapes.CloseUp(species, atlas.CellMean, atlas.BarkMean).SelectMany(v => v).ToArray(),
                Shrubs = ShrubShapes.Build(atlas.CellMean, atlas.BarkMean),
                HalfW = TreeShapes.HalfWidths(l0),
                CrownRatio = species.CrownRatio.ToArray(),
            };
            Impostors(f, atlas.CellMean);
            return f;
        }

        /// <summary>each species' LOD0 variant 0 from the 8 angles into the albedo, normal and snow atlases</summary>
        static void Impostors(KitFile f, double[] cellMean)
        {
            int n = TreeSpecies.Count;
            var made = new List<UnityEngine.Object>();
            T Made<T>(T o) where T : UnityEngine.Object { o.hideFlags = HideFlags.DontSave; made.Add(o); return o; }
            try
            {
                var mat = Made(new Material(AssetDatabase.LoadAssetAtPath<Shader>(BakeShaderPath)));
                mat.SetTexture("_TreeAtlas", Made(TreeKitImporter.ToTexture(f.Atlas, "tree atlas", 4)));
                var dst = new[]
                {
                    Rt(true, 0, true, "impostor albedo"), Rt(false, 0, true, "impostor normal"), Rt(false, 0, true, "impostor snow"),
                };
                var tiles = new[] { Rt(true, 24, false, "bake tile"), Rt(false, 24, false, "bake tile") };
                foreach (var rt in dst.Concat(tiles)) Made(rt);
                var lod0 = new Mesh[n];
                for (int s = 0; s < n; s++) lod0[s] = Made(TreeKitImporter.ToMesh(f.Lod0[s * TreeSpecies.Variants], "bake lod0"));
                using (var cmd = new CommandBuffer { name = "tree impostor bake" })
                {
                    Draw(cmd, mat, dst, tiles, lod0, f, cellMean);
                    Graphics.ExecuteCommandBuffer(cmd);
                }
                f.ImpAlbedo = Read(dst[0], true); f.ImpNormal = Read(dst[1], false); f.ImpSnow = Read(dst[2], false);
                KeepCoverage(f.ImpAlbedo);
            }
            finally
            {
                foreach (var o in made)
                {
                    if (o is RenderTexture rt) rt.Release();
                    UnityEngine.Object.DestroyImmediate(o);
                }
            }
        }

        /// <summary>the albedo's alpha past level 0 rebuilt so each view keeps its share at the far cut; colour stays the GPU's</summary>
        static void KeepCoverage(KitFile.Image a)
        {
            var views = CoverageMips.Grid(a.Width, a.Height, Tile);
            var cover = CoverageMips.Build(a.Mips[0], a.Width, a.Height, views, FarCut, FarMinTile, exact: true);
            CoverageMips.KeepAlpha(a.Mips, cover, "impostor albedo");
        }

        static void Draw(
            CommandBuffer cmd, Material mat, RenderTexture[] dst, RenderTexture[] tiles, Mesh[] lod0, KitFile f, double[] cellMean)
        {
            var props = new MaterialPropertyBlock();
            float el = 6 * Mathf.Deg2Rad;
            for (int pass = 0; pass < 3; pass++)
            {
                var tile = tiles[pass == 0 ? 0 : 1];
                for (int s = 0; s < lod0.Length; s++)
                {
                    var km = f.Lod0[s * TreeSpecies.Variants];
                    float r = (float)f.CrownRatio[s], hw = (float)f.HalfW[s] * r;
                    Vector4 fill = pass == 1 ? new Vector4(0.5f, 1, 0.5f, 0)
                        : pass == 2 ? new Vector4(0.3f, 0.6f, 0.8f, 0)
                        : MeanColour(km, cellMean[TreeSpecies.All[s].Cells[0]]);
                    var proj = Matrix4x4.Ortho(-hw, hw, -0.54f, 0.54f, 0.1f, 40);
                    for (int i = 0; i < Angles; i++)
                    {
                        float a = i / (float)Angles * Mathf.PI * 2;
                        var eye = new Vector3(Mathf.Sin(a) * 12, 0.5f + 12 * Mathf.Tan(el), -Mathf.Cos(a) * 12);
                        var target = new Vector3(0, 0.5f, 0);
                        var look = Matrix4x4.TRS(eye, Quaternion.LookRotation(target - eye, Vector3.up), Vector3.one);
                        var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * look.inverse;
                        cmd.SetRenderTarget(tile);
                        cmd.ClearRenderTarget(true, false, Color.clear);
                        cmd.SetViewProjectionMatrices(view, proj);
                        props.SetVector("_Fill", fill);
                        props.SetFloat("_R", r);
                        props.SetVector("_BakeView", (eye - target).normalized);
                        cmd.DrawProcedural(Matrix4x4.identity, mat, 3, MeshTopology.Triangles, 3, 1, props);
                        cmd.DrawMesh(lod0[s], Matrix4x4.Scale(new Vector3(r, 1, r)), mat, 0, pass, props);
                        cmd.CopyTexture(tile, 0, 0, 0, 0, Tile, Tile, dst[pass], 0, 0, i * Tile, s * Tile);
                    }
                }
                cmd.GenerateMips(dst[pass]);
            }
        }

        /// <summary>the tree's mean colour under the cutout, so the mips do not fringe (linear)</summary>
        static Vector4 MeanColour(KitMesh km, double cellMean)
        {
            double r = 0, g = 0, b = 0;
            for (int i = 0; i < km.Col.Length; i += 3) { r += km.Col[i]; g += km.Col[i + 1]; b += km.Col[i + 2]; }
            double k = (cellMean > 0 ? cellMean : 0.5) / km.VertexCount;
            return new Vector4((float)(r * k), (float)(g * k), (float)(b * k), 0);
        }

        static RenderTexture Rt(bool srgb, int depth, bool atlas, string name)
        {
            int w = atlas ? Angles * Tile : Tile, h = atlas ? TreeSpecies.Count * Tile : Tile;
            var space = srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
            var rt = new RenderTexture(w, h, depth, RenderTextureFormat.ARGB32, space)
            { useMipMap = atlas, autoGenerateMips = false, wrapMode = TextureWrapMode.Clamp, name = "tree " + name };
            rt.Create();
            return rt;
        }

        /// <summary>every mip of an atlas back from the GPU, as stored (an sRGB one stays encoded)</summary>
        static KitFile.Image Read(RenderTexture rt, bool srgb)
        {
            var img = new KitFile.Image { Width = rt.width, Height = rt.height, Srgb = srgb };
            for (int m = 0; m < rt.mipmapCount; m++)
            {
                var req = AsyncGPUReadback.Request(rt, m, TextureFormat.RGBA32);
                req.WaitForCompletion();
                if (req.hasError) throw new InvalidOperationException($"reading back {rt.name} mip {m} failed");
                img.Mips.Add(req.GetData<byte>().ToArray());
            }
            return img;
        }
    }
}
