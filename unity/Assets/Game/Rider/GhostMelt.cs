using System.Collections.Generic;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The Fire ghost's melt: a band along its trail stamped into the snow's deformation window, so the terrain and the
    /// tracks sag there (SnowDeform's soft sag, as the board's tracks make), deepest where the ghost just passed and filling
    /// back in over the trail's window. Drawn only: the sim rides its own ground and never reads the window.
    /// </summary>
    public sealed class GhostMelt : SnowDeform.ISource
    {
        /// <summary>the melted band's width (m) and its depth where the ghost just passed (m)</summary>
        public const float Depth = 0.35f;

        readonly IGround _ground;
        readonly SnowDeform _deform;
        readonly Material _stamp;
        readonly Mesh _mesh = new Mesh { name = "ghost melt stamp" };
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector2> _offset = new List<Vector2>();
        readonly List<int> _tris = new List<int>();
        Bounds _bounds;
        bool _on;
        int _shown;

        /// <param name="stamp">the tracks' stamp material (Hidden/SnowboardAnywhere/SnowStamp: TEXCOORD1 = offset m, packed)</param>
        public GhostMelt(IGround ground, SnowDeform deform, Material stamp)
        {
            _ground = ground;
            _deform = deform;
            _stamp = stamp;
            _mesh.MarkDynamic();
        }

        /// <summary>the band is in the window's stamps</summary>
        public bool On => _on;
        public Mesh Mesh => _mesh;

        /// <summary>
        /// the band under <paramref name="points"/> (pack x, y and the ghost's time there), each point
        /// <paramref name="halfWidths"/> wide either side; fewer than 2 points takes it out
        /// </summary>
        public void Show(IReadOnlyList<(double x, double y, double t)> points, IReadOnlyList<double> halfWidths)
        {
            // the last point is the ghost's pose, which moves every frame: the band is rebuilt only as a point is added
            int count = points.Count - 1;
            if (count < 2) { Hide(); return; }
            if (_on && count == _shown) return;
            _shown = count;
            _verts.Clear(); _offset.Clear(); _tris.Clear();
            for (int i = 0; i < count; i++)
            {
                var a = points[i > 0 ? i - 1 : i];
                var b = points[i < count - 1 ? i + 1 : i];
                double dx = b.x - a.x, dy = b.y - a.y, len = System.Math.Sqrt(dx * dx + dy * dy);
                double half = halfWidths[i];
                double px = len > 1e-6 ? -dy / len * half : half, py = len > 1e-6 ? dx / len * half : 0;
                var p = points[i];
                float depth = Depth; // melted to the ground for the whole run
                foreach (int side in new[] { -1, 1 })
                {
                    double x = p.x + side * px, y = p.y + side * py;
                    _verts.Add(WorldFrame.ToUnity(x, y, _ground.groundHeight(x, y)));
                    _offset.Add(new Vector2(-depth, 0));
                }
                if (i == 0) continue;
                int k = i * 2;
                _tris.Add(k - 2); _tris.Add(k); _tris.Add(k - 1);
                _tris.Add(k - 1); _tris.Add(k); _tris.Add(k + 1);
            }
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(1, _offset);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
            _bounds = _mesh.bounds;
            if (!_on) { _deform.sources.Add(this); _on = true; }
            SnowDeform.MarkDirty();
        }

        /// <summary>out of the window's stamps (the snow fills back in at the next capture)</summary>
        public void Hide()
        {
            if (!_on) return;
            _on = false;
            _deform.sources.Remove(this);
            SnowDeform.MarkDirty();
        }

        public void Stamp(CommandBuffer cmd, Rect window)
        {
            if (!_on) return;
            var b = new Rect(_bounds.min.x, _bounds.min.z, _bounds.size.x, _bounds.size.z);
            if (b.Overlaps(window)) cmd.DrawMesh(_mesh, Matrix4x4.identity, _stamp);
        }

        public void Destroy()
        {
            Hide();
            RiderRig.Gone(_mesh);
        }
    }
}
