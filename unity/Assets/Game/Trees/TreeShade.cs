using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Sky;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The tree shade map on the GPU (port of game/src/world/TreeShade.ts): every loaded tree's shadow drawn from above into an
    /// array's R, one layer per nested square round the camera, which the terrain reads past the real shadow map
    /// (Terrain/Shaders/TerrainTreeShade.hlsl), and in the finest layer's G the sky its crown hides from the
    /// snow round it (Terrain/Shaders/SkyShade.hlsl). <see cref="TreeShadeLayers"/> decides what to redraw; this holds a buffer per
    /// cell and draws. Globals: _TerrainShade, _TerrainShadeRect (centre x, y, half-width, 1 once drawn) and _TerrainShadeTexel.
    /// </summary>
    public sealed class TreeShade : IDisposable
    {
        static readonly int ShadeId = Shader.PropertyToID("_TerrainShade"), RectId = Shader.PropertyToID("_TerrainShadeRect"),
            TexelId = Shader.PropertyToID("_TerrainShadeTexel"), TreesId = Shader.PropertyToID("_ShadeTrees"),
            SunId = Shader.PropertyToID("_ShadeSun"), LevelId = Shader.PropertyToID("_ShadeLevel");
        /// <summary>a layer the terrain ignores (w 0), with a non-zero half-width so nothing divides by zero</summary>
        static readonly Vector4 OffRect = new Vector4(0, 0, 1, 0);

        readonly TreeShadeLayers _layers;
        readonly RenderTexture _target;
        readonly Material _material;
        readonly CommandBuffer _cmd = new CommandBuffer { name = "tree shade" };
        readonly Dictionary<(int, int), (GraphicsBuffer trees, int count, MaterialPropertyBlock props)> _cells =
            new Dictionary<(int, int), (GraphicsBuffer, int, MaterialPropertyBlock)>();
        readonly Vector4[] _rects = new Vector4[3];

        public TreeShadeLayers Layers => _layers;
        public RenderTexture Target => _target;

        /// <param name="size">px per side of each layer</param>
        public TreeShade(int size, Shader shader)
        {
            _layers = new TreeShadeLayers(size);
            var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.RG16, 0)
            {
                dimension = TextureDimension.Tex2DArray, volumeDepth = TreeShadeLayers.Halves.Length, useMipMap = false,
                sRGB = false, msaaSamples = 1,
            };
            _target = new RenderTexture(desc)
            {
                name = "tree shade", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _target.Create();
            _material = new Material(shader) { name = "tree shade", hideFlags = HideFlags.DontSave };
            var crownBase = new float[16];
            var dark = new float[16];
            for (int s = 0; s < TreeSpecies.All.Length; s++)
            {
                crownBase[s] = (float)TreeSpecies.All[s].CrownBase;
                dark[s] = TreeShadeLayers.Darkness(TreeSpecies.All[s].Form);
            }
            _material.SetFloatArray("_ShadeBase", crownBase);
            _material.SetFloatArray("_ShadeDark", dark);
            _material.SetVector("_ShadeCrown", new Vector4((float)SkyShade.CrownDark, (float)SkyShade.CrownReach));
            Bind();
        }

        /// <summary>
        /// a cell's trees (<see cref="TreeShadeLayers.Instances"/>) under <paramref name="key"/>, replacing what it held
        /// </summary>
        public void Add((int, int) key, double minX, double minY, double size, float[] instances)
        {
            Release(key);
            int n = instances.Length / TreeShadeLayers.Floats;
            if (!_layers.Add(key, minX, minY, size, n)) return;
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n * 2, 16) { name = "tree shade cell" };
            buffer.SetData(instances);
            var props = new MaterialPropertyBlock();
            props.SetBuffer(TreesId, buffer);
            _cells[key] = (buffer, n, props);
        }

        public void Remove((int, int) key)
        {
            Release(key);
            _layers.Remove(key);
        }

        void Release((int, int) key)
        {
            if (!_cells.TryGetValue(key, out var c)) return;
            c.trees.Release();
            _cells.Remove(key);
        }

        /// <summary>per tick: the camera (pack x, y) and the unit vector toward the sun (pack frame); redraws at most one layer</summary>
        public void Update(double x, double y, Vector3 sun)
        {
            if (!_target.IsCreated())
            {
                _target.Create();
                _layers.Invalidate();
                Bind();
            }
            int i = _layers.Update(x, y, sun.x, sun.y, sun.z);
            if (i >= 0) Draw(i);
        }

        void Draw(int i)
        {
            var l = _layers.Layers[i];
            var (sx, sy, sz) = _layers.Sun;
            _material.SetVector(SunId, new Vector4((float)sx, (float)sy, (float)sz, 0));
            _material.SetVector(LevelId, new Vector4((float)l.Cx, (float)l.Cy, (float)l.Half, (float)l.Texel));
            _cmd.Clear();
            _cmd.SetRenderTarget(_target, 0, CubemapFace.Unknown, i);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            bool sun = !double.IsNaN(sx); // not once up yet: only the sky's
            foreach (var key in _layers.CellsIn(i))
            {
                var c = _cells[key];
                if (sun) _cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 6, c.count, c.props);
                if (i == 0) _cmd.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 6, c.count, c.props);
            }
            Graphics.ExecuteCommandBuffer(_cmd);
            Bind();
        }

        void Bind()
        {
            for (int i = 0; i < _rects.Length; i++)
            {
                var l = _layers.Layers[i];
                _rects[i] = l.Drawn ? new Vector4((float)l.Cx, (float)l.Cy, (float)l.Half, 1) : OffRect;
            }
            Shader.SetGlobalTexture(ShadeId, _target);
            Shader.SetGlobalVectorArray(RectId, _rects);
            Shader.SetGlobalFloat(TexelId, (float)_layers.Layers[0].Texel);
        }

        /// <summary>the terrain reads no shade map: every layer off (TS Terrain.setTreeShade(null))</summary>
        public static void Off()
        {
            Shader.SetGlobalVectorArray(RectId, new[] { OffRect, OffRect, OffRect });
            Shader.SetGlobalFloat(TexelId, 0.5f);
        }

        public void Dispose()
        {
            foreach (var c in _cells.Values) c.trees.Release();
            _cells.Clear();
            _layers.Clear();
            Off();
            _cmd.Release();
            UnityEngine.Object.DestroyImmediate(_material);
            _target.Release();
            UnityEngine.Object.DestroyImmediate(_target);
        }
    }
}
