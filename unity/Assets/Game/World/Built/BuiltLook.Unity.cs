using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// The shared surfaces in Unity: the one material every built thing draws with, and the two texture arrays and the table
    /// of <see cref="BuiltSurfaces"/> its shader reads as globals. Nothing is loaded until something asks for the material.
    /// </summary>
    public static class BuiltLook
    {
        const string Folder = "Built/";
        const int Size = 1024;
        static readonly int AlbedoId = Shader.PropertyToID("_SA_BuiltAlbedo"), NormalId = Shader.PropertyToID("_SA_BuiltNormal"),
            LookId = Shader.PropertyToID("_SA_BuiltLook"), PaintId = Shader.PropertyToID("_SA_FacadePaint"),
            PlainId = Shader.PropertyToID("_SA_BuiltPlain");

        static Material _material, _whole;
        static Texture2DArray _albedo, _normal;

        /// <summary>GPU instancing on (Resources/Built/BuiltLit.mat, so a player keeps the instanced variants)</summary>
        public static Material Material
        {
            get
            {
                if (_material == null) _material = Resources.Load<Material>(Folder + "BuiltLit");
                if (_albedo == null || _normal == null) Load();
                return _material;
            }
        }

        /// <summary>the same with no distance band and no gaps between boards, for what fills the picture: with no discard in
        /// it the depth test comes before the shading (Resources/Built/BuiltWhole.mat, so a player keeps the variant)</summary>
        public static Material Whole
        {
            get
            {
                _ = Material; // the textures
                if (_whole == null) _whole = Resources.Load<Material>(Folder + "BuiltWhole");
                return _whole;
            }
        }

        static void Load()
        {
            var looks = new Vector4[BuiltSurfaces.Count];
            for (int i = 0; i < looks.Length; i++)
            {
                var l = BuiltSurfaces.Look((Surface)i);
                looks[i] = new Vector4(1 / l.Repeat, l.Metallic, l.Relief, l.Roughness);
            }
            _albedo = Stack("_albedo", GraphicsFormat.RGBA_BC7_SRGB, looks);
            _normal = Stack("_nrm", GraphicsFormat.RGBA_BC7_UNorm, looks);
            Shader.SetGlobalTexture(AlbedoId, _albedo);
            Shader.SetGlobalTexture(NormalId, _normal);
            Shader.SetGlobalVectorArray(LookId, looks);
            // the shader's own array length: Unity keeps the first length a global array is set with
            var paints = new Vector4[48];
            for (int i = 0; i < Facade.Paints.Length; i++)
            {
                var p = Facade.Paints[i];
                (paints[3 * i], paints[3 * i + 1], paints[3 * i + 2]) = (Colour(p.Trim), Colour(p.Sash), Colour(p.Leaf));
            }
            Shader.SetGlobalVectorArray(PaintId, paints);
        }

        static Vector4 Colour(Coat c) => new Vector4(c.R, c.G, c.B, 1);

        /// <summary>Low: everything built drawn without relief maps, and windows flat on their walls</summary>
        public static bool Plain { set => Shader.SetGlobalFloat(PlainId, value ? 1 : 0); }

        /// <summary>one map of every surface as an array, copied on the GPU, compressed as imported; a bad file's surface is drawn
        /// plain</summary>
        static Texture2DArray Stack(string map, GraphicsFormat format, Vector4[] looks)
        {
            var names = BuiltSurfaces.Textures;
            var array = new Texture2DArray(Size, Size, names.Length, format, TextureCreationFlags.MipChain)
            {
                name = "Built surfaces" + map, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8,
                hideFlags = HideFlags.DontSave,
            };
            for (int i = 0; i < names.Length; i++)
            {
                var t = Resources.Load<Texture2D>(Folder + names[i] + map);
                if (t == null || t.width != Size || t.height != Size || t.graphicsFormat != format || t.mipmapCount != array.mipmapCount)
                {
                    Debug.LogError($"Built surfaces: {names[i]}{map} " + (t == null ? "is missing"
                        : $"is {t.width}x{t.height} {t.graphicsFormat}, not {Size}x{Size} {format}")
                            + "; drawn plain (tools/built/prep_textures.py)");
                    looks[i].x = 0; // the shader's sign for no texture
                    continue;
                }
                Graphics.CopyTexture(t, 0, array, i);
                Resources.UnloadAsset(t);
            }
            return array;
        }

        public static Mesh[] ToMeshes(BuiltMesh[] levels, string name)
        {
            var meshes = new Mesh[levels.Length];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = ToMesh(levels[i], i == 0 ? name : $"{name} far {i}");
            return meshes;
        }

        /// <summary>
        /// One piece as an object: a renderer a level under `go`, and the LODGroup that picks by size on screen and dithers
        /// between them. The meshes are the caller's to free.
        /// </summary>
        public static MeshRenderer[] Show(GameObject go, Mesh[] levels)
        {
            var drawn = new MeshRenderer[levels.Length];
            for (int i = 0; i < levels.Length; i++)
            {
                var g = new GameObject(levels[i].name, typeof(MeshFilter), typeof(MeshRenderer));
                g.transform.SetParent(go.transform, false);
                g.GetComponent<MeshFilter>().sharedMesh = levels[i];
                drawn[i] = g.GetComponent<MeshRenderer>();
                drawn[i].sharedMaterial = Material;
                drawn[i].shadowCastingMode = ShadowCastingMode.On;
            }
            var group = go.AddComponent<LODGroup>();
            var box = levels[0].bounds;
            group.localReferencePoint = box.center;
            group.size = Mathf.Max(box.size.x, box.size.y, box.size.z);
            group.fadeMode = LODFadeMode.CrossFade;
            var lods = new LOD[levels.Length];
            float over = 1;
            for (int i = 0; i < lods.Length; i++)
            {
                // the quality level's bias would move the switch off its pixel, so it is taken back out
                float until = i + 1 < lods.Length ? (float)BuiltDetail.Share(i + 1, group.size) * QualitySettings.lodBias : 0;
                // a big piece can want its switch while it fills more than the picture; Unity takes steps under 1, each lower
                until = Mathf.Min(until, over * 0.99f);
                // Unity gives the fade as a share of the level's own stretch of sizes
                float fade = until * (float)(BuiltDetail.Fade - 1) / (over - until);
                lods[i] = new LOD(until, new Renderer[] { drawn[i] }) { fadeTransitionWidth = Mathf.Clamp01(fade) };
                over = until;
            }
            group.SetLODs(lods);
            return drawn;
        }

        public static Mesh ToMesh(BuiltMesh m, string name)
        {
            int n = m.Pos.Count;
            var pos = new Vector3[n];
            var nrm = new Vector3[n];
            var uv = new Vector2[n];
            var col = new Color[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = m.Pos[i].ToVector3();
                nrm[i] = m.Nrm[i].ToVector3();
                uv[i] = new Vector2(m.Uv[i].u, m.Uv[i].v);
                col[i] = new Color(m.Col[i].r, m.Col[i].g, m.Col[i].b, m.Col[i].a);
            }
            var mesh = new Mesh
            {
                name = name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = pos, normals = nrm, uv = uv,
                    colors = col,
            };
            // the shader reads a wall's windows here, and a mesh without them is not given zeros: whole triangles came out black
            mesh.SetUVs(1, new Vector2[n]);
            mesh.SetTriangles(m.Tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
