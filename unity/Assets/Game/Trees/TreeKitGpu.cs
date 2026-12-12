using System;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-45: the tree kit on the GPU. The atlas texture (Kit.TreeAtlas's own mip chain, alpha coverage kept), the 80 LOD0 and
    /// LOD1 meshes (Kit.TreeShapes with z flipped from three.js to Unity, winding reversed), the LOD2 and impostor quads, and
    /// the impostor atlases baked from LOD0 (TS TreeKit.bake): 8 views a species round its trunk at 6 degrees up, a row per
    /// species, 128 px tiles, albedo (sRGB), normal and snow mask, each with its own mips.
    /// </summary>
    public sealed class TreeKitGpu : IDisposable
    {
        public const int Angles = 8, Tile = 128;
        /// <summary>LOD2 and impostor quads: x -1..1, y -0.04..1.04 (the bake frame's 0.5 +- 0.54)</summary>
        const float Y0 = -0.04f, Y1 = 1.04f;

        public Texture2D Atlas;
        /// <summary>[species * 4 + variant]; Lod0Mid: LOD0 with one quad a branch card, drawn from mid distance</summary>
        public Mesh[] Lod0, Lod0Mid, Lod1;
        public Mesh Crossed, Billboard;
        /// <summary>the shrub meshes by ShrubKit's mesh index; the young conifers' are the spruce and fir <see cref="Lod1"/></summary>
        public Mesh[] Shrubs;
        public RenderTexture ImpAlbedo, ImpNormal, ImpSnow;
        /// <summary>the impostor frame's half-width per species, in crown radii</summary>
        public float[] HalfW;
        public float HalfWMax;

        /// <summary>the kit's CPU parts, built off the main thread</summary>
        public sealed class Cpu
        {
            public TreeAtlas Atlas;
            public KitMesh[][] Lod0, Lod0Mid, Lod1;
            public KitMesh[] Shrubs;
            public double[] HalfW;
            public SpeciesRule Species;
            public static Cpu Build(SpeciesRule species)
            {
                var a = TreeAtlas.Build();
                var (l0, l1) = TreeShapes.Build(species, a.CellMean, a.BarkMean);
                var shrubs = ShrubKit.Build(a.CellMean, a.BarkMean);
                return new Cpu
                {
                    Atlas = a, Lod0 = l0, Lod0Mid = TreeShapes.Lod0Chords(species, a.CellMean, a.BarkMean), Lod1 = l1, Shrubs = shrubs,
                    HalfW = TreeShapes.HalfWidths(l0), Species = species,
                };
            }
        }

        public static TreeKitGpu Create(Cpu cpu, Shader bake)
        {
            var k = new TreeKitGpu();
            var mips = cpu.Atlas.Mips;
            k.Atlas = new Texture2D(TreeAtlas.Size, TreeAtlas.Size, TextureFormat.RGBA32, mips.Count, false)
            { name = "tree atlas", filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int m = 0; m < mips.Count; m++) k.Atlas.SetPixelData(mips[m], m);
            k.Atlas.Apply(false, true);
            int n = TreeSpecies.Count;
            int kits = n * TreeShapes.Variants;
            k.Lod0 = new Mesh[kits]; k.Lod0Mid = new Mesh[kits]; k.Lod1 = new Mesh[kits];
            for (int s = 0; s < n; s++)
                for (int v = 0; v < TreeShapes.Variants; v++)
                {
                    k.Lod0[s * 4 + v] = ToMesh(cpu.Lod0[s][v], $"tree lod0 {s}.{v}");
                    k.Lod0Mid[s * 4 + v] = ToMesh(cpu.Lod0Mid[s][v], $"tree lod0 mid {s}.{v}");
                    k.Lod1[s * 4 + v] = ToMesh(cpu.Lod1[s][v], $"tree lod1 {s}.{v}");
                }
            k.Shrubs = new Mesh[ShrubKit.MeshCount];
            for (int m = 0; m < k.Shrubs.Length; m++)
            {
                int young = ShrubKit.YoungMesh(m);
                k.Shrubs[m] = young < 0 ? ToMesh(cpu.Shrubs[m], $"shrub {m}")
                    : k.Lod1[ShrubKit.YoungSpecies[young / TreeShapes.Variants] * TreeShapes.Variants + young % TreeShapes.Variants];
            }
            k.HalfW = Array.ConvertAll(cpu.HalfW, x => (float)x);
            k.HalfWMax = Mathf.Max(k.HalfW);
            k.Crossed = Quads(true); k.Billboard = Quads(false);
            k.Bake(cpu, bake);
            return k;
        }

        /// <summary>a kit mesh in Unity's frame: z flipped (positions, normals, the core's lean), winding reversed</summary>
        static Mesh ToMesh(KitMesh km, string name)
        {
            int n = km.VertexCount;
            var pos = new Vector3[n]; var nor = new Vector3[n]; var uv = new Vector2[n]; var col = new Color[n]; var hr = new Vector2[n]; var core = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(km.Pos[i * 3], km.Pos[i * 3 + 1], -km.Pos[i * 3 + 2]);
                nor[i] = new Vector3(km.Nor[i * 3], km.Nor[i * 3 + 1], -km.Nor[i * 3 + 2]);
                uv[i] = new Vector2(km.Uv[i * 2], km.Uv[i * 2 + 1]);
                col[i] = new Color(km.Col[i * 3], km.Col[i * 3 + 1], km.Col[i * 3 + 2], 1);
                hr[i] = new Vector2(km.Hold[i], km.Root[i]);
                core[i] = new Vector4(km.Core[i * 4], km.Core[i * 4 + 1], km.Core[i * 4 + 2], -km.Core[i * 4 + 3]);
            }
            var idx = new int[km.Idx.Length];
            for (int i = 0; i < idx.Length; i += 3) { idx[i] = km.Idx[i]; idx[i + 1] = km.Idx[i + 2]; idx[i + 2] = km.Idx[i + 1]; }
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.SetVertices(pos); m.SetNormals(nor); m.SetUVs(0, uv); m.SetColors(col); m.SetUVs(1, hr); m.SetUVs(2, core);
            m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.bounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(3, 1.2f, 3));
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>LOD2's crossed quads (A in x-y seen from -z: view 0; B in z-y seen from +x: view 2) or the billboard; uv z is the view</summary>
        static Mesh Quads(bool crossed)
        {
            var m = new Mesh { name = crossed ? "tree lod2" : "tree impostor", hideFlags = HideFlags.DontSave };
            var p = new System.Collections.Generic.List<Vector3> { new Vector3(-1, Y0, 0), new Vector3(1, Y0, 0), new Vector3(1, Y1, 0), new Vector3(-1, Y1, 0) };
            var uv = new System.Collections.Generic.List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0) };
            var idx = new System.Collections.Generic.List<int> { 0, 2, 1, 0, 3, 2 };
            if (crossed)
            {
                p.AddRange(new[] { new Vector3(0, Y0, -1), new Vector3(0, Y0, 1), new Vector3(0, Y1, 1), new Vector3(0, Y1, -1) });
                uv.AddRange(new[] { new Vector3(0, 0, 2), new Vector3(1, 0, 2), new Vector3(1, 1, 2), new Vector3(0, 1, 2) });
                idx.AddRange(new[] { 4, 6, 5, 4, 7, 6 });
            }
            m.SetVertices(p); m.SetUVs(0, uv); m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 4);
            return m;
        }

        static RenderTexture Rt(int w, int h, bool srgb, int depth, bool mips, string name)
        {
            var rt = new RenderTexture(w, h, depth, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear)
            { useMipMap = mips, autoGenerateMips = false, filterMode = mips ? FilterMode.Trilinear : FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name, hideFlags = HideFlags.DontSave };
            rt.Create();
            return rt;
        }

        /// <summary>each species' LOD0 variant 0 from the 8 angles into the albedo, normal and snow atlases</summary>
        void Bake(Cpu cpu, Shader bakeShader)
        {
            int n = TreeSpecies.Count;
            var mat = new Material(bakeShader) { hideFlags = HideFlags.DontSave };
            mat.SetTexture("_TreeAtlas", Atlas);
            ImpAlbedo = Rt(Angles * Tile, n * Tile, true, 0, true, "tree impostor albedo");
            ImpNormal = Rt(Angles * Tile, n * Tile, false, 0, true, "tree impostor normal");
            ImpSnow = Rt(Angles * Tile, n * Tile, false, 0, true, "tree impostor snow");
            var tileSrgb = Rt(Tile, Tile, true, 24, false, "tree bake tile");
            var tileLin = Rt(Tile, Tile, false, 24, false, "tree bake tile");
            using var cmd = new CommandBuffer { name = "tree impostor bake" };
            var props = new MaterialPropertyBlock();
            float el = 6 * Mathf.Deg2Rad;
            for (int pass = 0; pass < 3; pass++)
            {
                var dst = pass == 0 ? ImpAlbedo : pass == 1 ? ImpNormal : ImpSnow;
                var tile = pass == 0 ? tileSrgb : tileLin;
                for (int s = 0; s < n; s++)
                {
                    var sp = TreeSpecies.All[s];
                    var km = cpu.Lod0[s][0];
                    float R = (float)cpu.Species.CrownRatio[s], hw = HalfW[s] * R;
                    Vector4 fill;
                    if (pass == 1) fill = new Vector4(0.5f, 1, 0.5f, 0);
                    else if (pass == 2) fill = new Vector4(0.3f, 0.6f, 0.8f, 0);
                    else
                    {
                        // the tree's mean colour under the cutout, so the mips do not fringe (linear)
                        double r = 0, g = 0, b = 0;
                        for (int i = 0; i < km.Col.Length; i += 3) { r += km.Col[i]; g += km.Col[i + 1]; b += km.Col[i + 2]; }
                        double k = (cpu.Atlas.CellMean[sp.Cells[0]] is double cm && cm > 0 ? cm : 0.5) / km.VertexCount;
                        fill = new Vector4((float)(r * k), (float)(g * k), (float)(b * k), 0);
                    }
                    var proj = Matrix4x4.Ortho(-hw, hw, -0.54f, 0.54f, 0.1f, 40);
                    for (int i = 0; i < Angles; i++)
                    {
                        float a = i / (float)Angles * Mathf.PI * 2;
                        var eye = new Vector3(Mathf.Sin(a) * 12, 0.5f + 12 * Mathf.Tan(el), -Mathf.Cos(a) * 12);
                        var target = new Vector3(0, 0.5f, 0);
                        var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, Quaternion.LookRotation(target - eye, Vector3.up), Vector3.one).inverse;
                        cmd.SetRenderTarget(tile);
                        cmd.ClearRenderTarget(true, false, Color.clear);
                        cmd.SetViewProjectionMatrices(view, proj);
                        props.SetVector("_Fill", fill);
                        props.SetFloat("_R", R);
                        props.SetVector("_BakeView", (eye - target).normalized);
                        cmd.DrawProcedural(Matrix4x4.identity, mat, 3, MeshTopology.Triangles, 3, 1, props);
                        cmd.DrawMesh(Lod0[s * 4], Matrix4x4.Scale(new Vector3(R, 1, R)), mat, 0, pass, props);
                        cmd.CopyTexture(tile, 0, 0, 0, 0, Tile, Tile, dst, 0, 0, i * Tile, s * Tile);
                    }
                }
                cmd.GenerateMips(dst);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            tileSrgb.Release(); tileLin.Release();
            UnityEngine.Object.DestroyImmediate(tileSrgb); UnityEngine.Object.DestroyImmediate(tileLin); UnityEngine.Object.DestroyImmediate(mat);
        }

        /// <summary>the card atlas and the three impostor atlases as PNGs in dir (a look at the bake)</summary>
        public void Dump(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            Save(Atlas, dir, "tree-atlas", true); Save(ImpAlbedo, dir, "impostor-albedo", true); Save(ImpNormal, dir, "impostor-normal", false); Save(ImpSnow, dir, "impostor-snow", false);
        }

        /// <summary>a texture's level 0 as a PNG (a look at a bake)</summary>
        public static void Save(Texture t, string dir, string name, bool srgb)
        {
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, !srgb);
            tex.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        public void Dispose()
        {
            foreach (var rt in new[] { ImpAlbedo, ImpNormal, ImpSnow }) if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            foreach (var m in Lod0) UnityEngine.Object.DestroyImmediate(m);
            foreach (var m in Lod0Mid) UnityEngine.Object.DestroyImmediate(m);
            foreach (var m in Shrubs) if (Array.IndexOf(Lod1, m) < 0) UnityEngine.Object.DestroyImmediate(m);
            foreach (var m in Lod1) UnityEngine.Object.DestroyImmediate(m);
            UnityEngine.Object.DestroyImmediate(Crossed); UnityEngine.Object.DestroyImmediate(Billboard); UnityEngine.Object.DestroyImmediate(Atlas);
        }
    }
}
