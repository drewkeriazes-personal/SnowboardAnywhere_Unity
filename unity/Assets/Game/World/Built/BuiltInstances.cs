using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// Many copies of one built piece, each drawn at the level its distance asks for: one instanced draw a level, so a whole
    /// lift's towers are a few draws. Between two levels both draw and the shader dithers one out for the other (_Band). Each
    /// camera clears it, adds the copies it needs at the levels its <see cref="BuiltView"/> says, and draws them.
    /// </summary>
    public sealed class BuiltInstances : IDisposable
    {
        /// <summary>instances per draw: the default instance data is two matrices</summary>
        public const int MaxPerDraw = 511;
        static readonly int BandId = Shader.PropertyToID("_Band");

        readonly Mesh[] _levels;
        readonly MaterialPropertyBlock[] _bands;
        /// <summary>the poses to draw at each level; the arrays are kept, so a frame makes no garbage</summary>
        readonly Matrix4x4[][] _poses;
        readonly int[] _counts;
        /// <summary>the lens the bands are set for (NaN: none yet)</summary>
        double _tan = double.NaN;
        bool _flat;

        public BuiltInstances(BuiltMesh[] levels, string name)
        {
            _levels = BuiltLook.ToMeshes(levels, name);
            _bands = Array.ConvertAll(_levels, _ => new MaterialPropertyBlock());
            _poses = Array.ConvertAll(_levels, _ => new Matrix4x4[16]);
            _counts = new int[_levels.Length];
            Reach = Bounds.extents.magnitude + Bounds.center.magnitude;
        }

        /// <summary>what it draws with (null: the shared surfaces); its shader fades by `_Band` as Built.shader does</summary>
        public Material Material { get; set; }
        /// <summary>levels that start past this distance (m) cast no shadow</summary>
        public float ShadowReach { get; set; } = float.PositiveInfinity;

        /// <summary>the nearest version's box, about the piece's origin</summary>
        public Bounds Bounds => _levels[0].bounds;

        /// <summary>how far it reaches from its origin, whichever way it is turned (m)</summary>
        public float Reach { get; }

        public void Clear() => Array.Clear(_counts, 0, _counts.Length);

        /// <summary>a copy at `pose`, moved to (x, y, z), at each of `levels` (a bit each) the piece has</summary>
        public void Add(int levels, in Matrix4x4 pose, float x, float y, float z)
        {
            for (int level = 0; level < _levels.Length; level++)
            {
                if ((levels & 1 << level) == 0) continue;
                int n = _counts[level]++;
                if (n == _poses[level].Length) Array.Resize(ref _poses[level], 2 * n);
                ref var m = ref _poses[level][n];
                m = pose;
                (m.m03, m.m13, m.m23) = (x, y, z);
            }
        }

        /// <summary>how many copies are added, one that is fading counted at both its levels</summary>
        public int Count
        {
            get
            {
                int n = 0;
                foreach (int c in _counts) n += c;
                return n;
            }
        }

        /// <summary>draw what was added, for the camera in `rp` that `view` looks from; its material is set here</summary>
        public void Draw(RenderParams rp, BuiltView view)
        {
            if (Count == 0) return;
            SetBands(view);
            rp.material = Material != null ? Material : BuiltLook.Material;
            var casts = rp.shadowCastingMode;
            for (int level = 0; level < _levels.Length; level++)
            {
                if (_counts[level] == 0) continue;
                rp.matProps = _bands[level];
                rp.shadowCastingMode = BuiltDetail.From(level, view.TanHalf) > ShadowReach ? ShadowCastingMode.Off : casts;
                for (int from = 0; from < _counts[level]; from += MaxPerDraw)
                    Graphics.RenderMeshInstanced(rp, _levels[level], 0, _poses[level], Math.Min(MaxPerDraw, _counts[level] - from), from);
            }
        }

        void SetBands(BuiltView view)
        {
            if (view.TanHalf == _tan && view.Flat == _flat) return;
            (_tan, _flat) = (view.TanHalf, view.Flat);
            for (int level = 0; level < _levels.Length; level++)
            {
                var (x, y, z, w) = _flat ? default : BuiltDetail.Band(level, _tan);
                _bands[level].SetVector(BandId, new Vector4(x, y, z, w));
            }
        }

        public void Dispose()
        {
            foreach (var m in _levels)
                if (Application.isPlaying) UnityEngine.Object.Destroy(m); else UnityEngine.Object.DestroyImmediate(m);
        }
    }
}
