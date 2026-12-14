using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The time trial ghost's trail: a glowing ribbon on the snow along the ghost's last <see cref="Window"/> seconds,
    /// fading with age, so a rider within that time of the ghost can see its line and one further back can't. It is
    /// drawn over the snow, not into it: no dent and no <c>SnowTracks</c>.
    /// </summary>
    public sealed class GhostTrail
    {
        /// <summary>how far back the trail reaches (s of the ghost's run), its width (m) and its height over the ground (m)</summary>
        public const double Window = 8;
        const float Width = 0.5f, Lift = 0.04f;
        /// <summary>a melting style's burned path is as wide as its melted band</summary>
        const float MeltWidth = GhostMelt.Width;
        /// <summary>a 10 Hz ghost over the window, the current pose and room for faster old ghosts</summary>
        const int MaxPoints = 128;
        /// <summary>a burned path keeps the whole run, one point every BurnStep m, at most BurnPoints</summary>
        const int BurnPoints = 4096;
        const double BurnStep = 1.5;
        /// <summary>vertices across a burned path, each on the ground, so the wide band follows the slope across</summary>
        const int BurnColumns = 7;

        readonly IGround _ground;
        readonly Transform _root;
        readonly Mesh _mesh;
        readonly List<Vector3> _verts = new List<Vector3>(MaxPoints * 2);
        readonly List<Color> _colours = new List<Color>(MaxPoints * 2);
        readonly List<Vector2> _uv = new List<Vector2>(MaxPoints * 2);
        readonly List<int> _tris = new List<int>(MaxPoints * 6);
        readonly List<(double x, double y, double t)> _points = new List<(double, double, double)>(MaxPoints);
        Color _colour = Color.white;
        float _width = Width;
        bool _burn;
        int _built = -1;

        public Material Material { get; }
        /// <summary>the ribbon drawn (its vertex colours carry the fade)</summary>
        public Mesh Mesh => _mesh;
        /// <summary>the points drawn this frame (pack x, y and the ghost's time there)</summary>
        public IReadOnlyList<(double x, double y, double t)> Points => _points;
        public bool Visible => _root.gameObject.activeSelf;

        public GhostTrail(Transform parent, IGround ground, Shader glow)
        {
            _ground = ground;
            _root = new GameObject("ghost trail", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            _root.SetParent(parent, false);
            _mesh = new Mesh { name = "ghost trail" };
            _mesh.MarkDynamic();
            _root.GetComponent<MeshFilter>().sharedMesh = _mesh;
            Material = new Material(glow) { name = "ghost trail" };
            var r = _root.GetComponent<MeshRenderer>();
            r.sharedMaterial = Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _root.gameObject.SetActive(false);
        }

        public void Apply(GhostLook look)
        {
            _colour = look.Trail;
            bool melts = look.Ability == GhostAbility.Melt;
            _burn = melts;
            _built = -1;
            _width = melts ? MeltWidth : Width;
            GhostMaterials.Blend(Material, look.Additive && !melts); // the burned ground covers the snow
            Material.SetFloat("_OnSnow", melts ? 1 : 0); // the bare ground lies down in its own melt
            Material.SetFloat("_Bare", melts ? 1 : 0);
        }

        /// <summary>
        /// the trail of <paramref name="best"/>'s ghost at run time <paramref name="time"/>, ending at
        /// <paramref name="now"/>; null hides it
        /// </summary>
        public void Show(Best best, double time, GhostSample now)
        {
            _points.Clear();
            if (best == null || now == null) { Hide(); return; }
            double window = _burn ? double.PositiveInfinity : Window;
            int max = _burn ? BurnPoints : MaxPoints;
            foreach (var s in best.samples)
            {
                if (s.t <= time - window) continue;
                if (s.t >= now.t || _points.Count == max - 1) break;
                if (_burn && _points.Count > 0 && Dist(_points[_points.Count - 1], s.x, s.y) < BurnStep) continue;
                Add(s.x, s.y, s.t);
            }
            // the pose's own time: a finished ghost stands at its last sample, and its trail fades out behind it
            // a burned path ends at its last kept point, so it is rebuilt only when a point is added
            if (!_burn && now.t > time - window) Add(now.x, now.y, now.t);
            if (_points.Count < 2) { Hide(); _built = -1; return; }
            if (!_burn || _points.Count != _built) Build(time);
            _built = _burn ? _points.Count : -1;
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
        }

        static double Dist((double x, double y, double t) p, double x, double y) =>
            System.Math.Sqrt((p.x - x) * (p.x - x) + (p.y - y) * (p.y - y));

        void Add(double x, double y, double t)
        {
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y)) return;
            _points.Add((x, y, t));
        }

        public void Hide()
        {
            _points.Clear();
            _built = -1;
            if (_root.gameObject.activeSelf) _root.gameObject.SetActive(false);
        }

        /// <summary>vertices across the path at each point, on the ground, faded by the point's age (a burned path never fades)</summary>
        void Build(double time)
        {
            _verts.Clear(); _colours.Clear(); _uv.Clear(); _tris.Clear();
            int n = _points.Count, cols = _burn ? BurnColumns : 2;
            for (int i = 0; i < n; i++)
            {
                var a = _points[i > 0 ? i - 1 : i];
                var b = _points[i < n - 1 ? i + 1 : i];
                double dx = b.x - a.x, dy = b.y - a.y, len = System.Math.Sqrt(dx * dx + dy * dy);
                double px = len > 1e-6 ? -dy / len * _width / 2 : _width / 2, py = len > 1e-6 ? dx / len * _width / 2 : 0;
                var p = _points[i];
                var c = _colour;
                if (_burn) c = Color.white;
                else c.a *= (float)System.Math.Max(0, 1 - (time - p.t) / Window);
                for (int j = 0; j < cols; j++)
                {
                    double side = 2.0 * j / (cols - 1) - 1;
                    double x = p.x + side * px, y = p.y + side * py;
                    _verts.Add(_root.parent.InverseTransformPoint(WorldFrame.ToUnity(x, y, _ground.groundHeight(x, y) + Lift)));
                    _uv.Add(new Vector2((float)j / (cols - 1), 0.5f));
                    _colours.Add(c);
                }
                if (i == 0) continue;
                int k = i * cols, prev = k - cols;
                for (int j = 0; j < cols - 1; j++)
                {
                    _tris.Add(prev + j); _tris.Add(k + j); _tris.Add(prev + j + 1);
                    _tris.Add(prev + j + 1); _tris.Add(k + j); _tris.Add(k + j + 1);
                }
            }
            _mesh.Clear();
            _mesh.indexFormat = _verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(_verts);
            _mesh.SetColors(_colours);
            _mesh.SetUVs(0, _uv);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
        }

        public void Destroy()
        {
            RiderRig.Gone(_mesh);
            RiderRig.Gone(Material);
            RiderRig.Gone(_root.gameObject);
        }
    }
}
