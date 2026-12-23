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
            LookId = Shader.PropertyToID("_SA_BuiltLook");

        static Material _material;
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
        }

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
            mesh.SetTriangles(m.Tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
