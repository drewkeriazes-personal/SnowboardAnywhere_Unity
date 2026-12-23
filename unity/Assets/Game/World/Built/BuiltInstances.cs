using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// Many copies of one built piece, each drawn at the level its distance asks for: one instanced draw a level, so a whole
    /// lift's towers are a few draws. Between two levels both draw and the shader dithers one out for the other (_Band).
    /// </summary>
    public sealed class BuiltInstances : IDisposable
    {
        /// <summary>instances per draw: the default instance data is two matrices</summary>
        const int MaxPerDraw = 511;
        static readonly int BandId = Shader.PropertyToID("_Band");

        readonly Mesh[] _levels;
        readonly MaterialPropertyBlock[] _bands;
        readonly List<Matrix4x4> _near = new List<Matrix4x4>();

        public BuiltInstances(BuiltMesh[] levels, string name)
        {
            _levels = BuiltLook.ToMeshes(levels, name);
            _bands = Array.ConvertAll(_levels, _ => new MaterialPropertyBlock());
        }

        /// <summary>what it draws with (null: the shared surfaces); its shader fades by `_Band` as Built.shader does</summary>
        public Material Material { get; set; }
        /// <summary>levels that start past this distance (m) cast no shadow</summary>
        public float ShadowReach { get; set; } = float.PositiveInfinity;

        /// <summary>the nearest version's box, about the piece's origin</summary>
        public Bounds Bounds => _levels[0].bounds;

        /// <summary>draw a copy at every pose but `hidden`'s (-1: all) for the camera in `rp`; its material is set here</summary>
        public void Draw(RenderParams rp, IReadOnlyList<Matrix4x4> poses, int hidden = -1)
        {
            var cam = rp.camera;
            // a map's flat view has no near and far: every copy as if this far off, and no fade
            bool flat = cam.orthographic;
            double tan = Math.Tan(cam.fieldOfView * Math.PI / 360);
            var eye = cam.transform.position;
            rp.material = Material != null ? Material : BuiltLook.Material;
            var casts = rp.shadowCastingMode;
            for (int level = 0; level < _levels.Length; level++)
            {
                _near.Clear();
                for (int i = 0; i < poses.Count; i++)
                {
                    if (i == hidden) continue;
                    double d = flat ? cam.orthographicSize / tan : Vector3.Distance(eye, poses[i].GetColumn(3));
                    if (flat ? level == BuiltDetail.At(d, tan) : BuiltDetail.Drawn(level, d, tan)) _near.Add(poses[i]);
                }
                if (_near.Count == 0) continue;
                var (x, y, z, w) = flat ? default : BuiltDetail.Band(level, tan);
                _bands[level].SetVector(BandId, new Vector4(x, y, z, w));
                rp.matProps = _bands[level];
                rp.shadowCastingMode = BuiltDetail.From(level, tan) > ShadowReach ? ShadowCastingMode.Off : casts;
                for (int from = 0; from < _near.Count; from += MaxPerDraw)
                    Graphics.RenderMeshInstanced(rp, _levels[level], 0, _near, Math.Min(MaxPerDraw, _near.Count - from), from);
            }
        }

        public void Dispose()
        {
            foreach (var m in _levels)
                if (Application.isPlaying) UnityEngine.Object.Destroy(m); else UnityEngine.Object.DestroyImmediate(m);
        }
    }
}
