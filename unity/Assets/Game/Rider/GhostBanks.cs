using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// Ice's banks of snow, drawn: two walls along its glazed path, each <see cref="GhostPatch.Profile"/> high across
    /// its width, built up behind the ghost (the same heights the board rides).
    /// </summary>
    public sealed class GhostBanks
    {
        /// <summary>vertices across one bank</summary>
        const int Across = 7;

        readonly IGround _ground;
        readonly Transform _root;
        readonly Mesh _mesh;
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<Color> _colours = new List<Color>();
        readonly List<int> _tris = new List<int>();
        /// <summary>the ground height under each settled point's bank vertices, read once</summary>
        readonly List<double[]> _bases = new List<double[]>();
        /// <summary>an unsettled point's ground heights, read again at each build</summary>
        readonly double[] _scratch = new double[2 * Across];
        int _built = -1;

        public Material Material { get; }
        public bool Visible => _root.gameObject.activeSelf;

        public GhostBanks(Transform parent, IGround ground, Shader glow)
        {
            _ground = ground;
            var go = new GameObject("ghost snow banks", typeof(MeshFilter), typeof(MeshRenderer));
            _root = go.transform;
            _root.SetParent(parent, false);
            _mesh = new Mesh { name = "ghost snow banks", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            go.GetComponent<MeshFilter>().sharedMesh = _mesh;
            Material = new Material(glow) { name = "ghost snow banks" };
            Material.SetFloat("_Bare", 3);
            GhostMaterials.Blend(Material, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Material;
            r.shadowCastingMode = ShadowCastingMode.On;
            go.SetActive(false);
        }

        /// <summary>the banks along <paramref name="trail"/>'s path; rebuilt as a point is added (about 10 times a second)</summary>
        public void Show(GhostTrail trail)
        {
            var pts = trail.Points;
            int n = pts.Count;
            if (n < 2) { Hide(); return; }
            if (n < _built) _bases.Clear(); // a new run
            if (n != _built) Build(trail);
            _built = n;
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
        }

        void Build(GhostTrail trail)
        {
            var pts = trail.Points;
            var half = trail.HalfWidths;
            int n = pts.Count;
            _verts.Clear(); _uv.Clear(); _colours.Clear(); _tris.Clear();
            int row = 2 * Across;
            for (int i = 0; i < n; i++)
            {
                var a = pts[i > 0 ? i - 1 : i];
                var b = pts[i < n - 1 ? i + 1 : i];
                double dx = b.x - a.x, dy = b.y - a.y, len = Math.Sqrt(dx * dx + dy * dy);
                double ux = len > 1e-6 ? -dy / len : 1, uy = len > 1e-6 ? dx / len : 0;
                var p = pts[i];
                double age = trail.Time - p.t, h = half[i];
                bool settled = age > GhostPatch.BankBuilt + GhostTrail.ConeAge;
                double[] bases = settled && i < _bases.Count ? _bases[i] : null;
                if (bases == null)
                {
                    bases = _scratch;
                    for (int side = 0; side < 2; side++)
                        for (int j = 0; j < Across; j++)
                        {
                            double off = (side == 0 ? -1 : 1) * (h + GhostPatch.BankWidth * j / (Across - 1));
                            bases[side * Across + j] = _ground.groundHeight(p.x + ux * off, p.y + uy * off);
                        }
                    if (settled && i == _bases.Count) _bases.Add((double[])bases.Clone());
                }
                for (int side = 0; side < 2; side++)
                    for (int j = 0; j < Across; j++)
                    {
                        double outw = GhostPatch.BankWidth * j / (Across - 1);
                        double off = (side == 0 ? -1 : 1) * (h + outw);
                        double z = bases[side * Across + j] + GhostPatch.Profile(outw, age) - (j == 0 || j == Across - 1 ? 0.05 : 0);
                        _verts.Add(Local(p.x + ux * off, p.y + uy * off, z));
                        _uv.Add(new Vector2((float)j / (Across - 1), 0));
                        _colours.Add(Color.white);
                    }
                if (i == 0) continue;
                int k = i * row, prev = k - row;
                for (int side = 0; side < 2; side++)
                    for (int j = 0; j < Across - 1; j++)
                    {
                        int o = side * Across + j;
                        _tris.Add(prev + o); _tris.Add(k + o); _tris.Add(prev + o + 1);
                        _tris.Add(prev + o + 1); _tris.Add(k + o); _tris.Add(k + o + 1);
                    }
            }
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uv);
            _mesh.SetColors(_colours);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        Vector3 Local(double x, double y, double z) =>
            _root.parent.InverseTransformPoint(WorldFrame.ToUnity(x, y, z));

        public void Hide()
        {
            _built = -1;
            _bases.Clear(); // the next run may follow a new best
            if (_root.gameObject.activeSelf) _root.gameObject.SetActive(false);
        }

        public void Destroy()
        {
            RiderRig.Gone(_mesh);
            RiderRig.Gone(Material);
            RiderRig.Gone(_root.gameObject);
        }
    }
}
