using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The time trial ghost's trail, fanning out as a cone off the tail of its board. Heavenly and Shadow leave a glowing
    /// ribbon along the ghost's last <see cref="GhostLine.Window"/> seconds, fading with age. Fire and Ice lay a path that stays for
    /// the whole run: Fire's burns for a second, then lies as a singed strip of bare ground; Ice's is glazed. Where it lies
    /// is a <see cref="GhostLine"/> on the drawn clock; how the paths ride is <see cref="GhostPatch"/>, on the ride's steps.
    /// </summary>
    public sealed class GhostTrail
    {
        /// <summary>a glowing trail's width unless its style sets one, and every trail's height over the ground (m)</summary>
        const float Width = 0.5f, Lift = 0.04f;
        /// <summary>vertices across a lasting path, each on the ground, so the wide band follows the slope across</summary>
        const int PathColumns = 7;
        /// <summary>after this age (s) a row of a lasting path no longer changes (its width and heat are final)</summary>
        const double Settled = 4;

        readonly IGround _ground;
        readonly Transform _root;
        readonly Mesh _mesh;
        readonly List<Vector3> _verts = new List<Vector3>(GhostLine.MaxPoints * 2);
        readonly List<Color> _colours = new List<Color>(GhostLine.MaxPoints * 2);
        readonly List<Vector2> _uv = new List<Vector2>(GhostLine.MaxPoints * 2);
        readonly List<int> _tris = new List<int>(GhostLine.MaxPoints * 6);
        /// <summary>the vertices of settled rows of a lasting path, by point index (their ground reads are done once)</summary>
        readonly List<Vector3[]> _rows = new List<Vector3[]>();
        /// <summary>a row's vertices until it settles into <see cref="_rows"/></summary>
        readonly Vector3[] _row = new Vector3[PathColumns];
        Color _colour = Color.white;
        GhostLine _line = new GhostLine(GhostAbility.None, Width);

        public Material Material { get; }
        /// <summary>the ribbon drawn (its vertex colours carry the fade)</summary>
        public Mesh Mesh => _mesh;
        /// <summary>the points drawn this frame (pack x, y and the ghost's time there)</summary>
        public IReadOnlyList<(double x, double y, double t)> Points => _line.Points;
        /// <summary>the path's half width at each point (m)</summary>
        public IReadOnlyList<double> HalfWidths => _line.HalfWidths;
        public bool Visible => _root.gameObject.activeSelf;
        /// <summary>the path stays for the whole run (a style with an ability)</summary>
        public bool Lasting => _line.Lasting;
        /// <summary>the run time the trail was last shown at (s)</summary>
        public double Time => _line.Time;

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
            _line = new GhostLine(look.Ability, look.TrailWidth > 0 ? look.TrailWidth : Width);
            _rows.Clear();
            bool burn = look.Ability == GhostAbility.Melt;
            GhostMaterials.Blend(Material, look.Additive && !Lasting); // a lasting path covers the snow
            Material.SetFloat("_OnSnow", burn ? 1 : 0); // the burned ground lies down in its own melt
            Material.SetFloat("_Bare", burn ? 1 : Lasting ? 2 : 0);
        }

        /// <summary>
        /// the trail of <paramref name="best"/>'s ghost at run time <paramref name="time"/>, ending at
        /// <paramref name="now"/>; null hides it
        /// </summary>
        public void Show(Best best, double time, GhostSample now)
        {
            if (best == null || now == null) { Hide(); return; }
            if (_line.Show(best.samples, time, now)) _rows.Clear();
            if (Points.Count < 2) { Hide(); return; }
            Build(time);
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            _line.Clear();
            if (_root.gameObject.activeSelf) _root.gameObject.SetActive(false);
        }

        /// <summary>
        /// vertices across the path at each point, on the ground. A glowing trail fades by age; a lasting path carries its
        /// age in uv.y (the shader burns, singes or glazes by it), and its settled rows are read from the ground once.
        /// </summary>
        void Build(double time)
        {
            _verts.Clear(); _colours.Clear(); _uv.Clear(); _tris.Clear();
            int n = Points.Count, cols = Lasting ? PathColumns : 2;
            for (int i = 0; i < n; i++)
            {
                var p = Points[i];
                double age = time - p.t;
                var c = _colour;
                if (Lasting) c = Color.white;
                else c.a *= (float)System.Math.Max(0, 1 - age / GhostLine.Window);
                var row = Lasting && i < _rows.Count ? _rows[i] : null;
                if (row == null)
                {
                    row = Row(i, cols);
                    if (Lasting && age > Settled && i == _rows.Count) _rows.Add((Vector3[])row.Clone());
                }
                float v = (float)System.Math.Min(age, Settled + 1);
                for (int j = 0; j < cols; j++)
                {
                    _verts.Add(row[j]);
                    _uv.Add(new Vector2((float)j / (cols - 1), Lasting ? v : 0.5f));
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

        /// <summary>the <paramref name="cols"/> vertices across point <paramref name="i"/>, on the ground (in a shared buffer)</summary>
        Vector3[] Row(int i, int cols)
        {
            int n = Points.Count;
            var a = Points[i > 0 ? i - 1 : i];
            var b = Points[i < n - 1 ? i + 1 : i];
            double dx = b.x - a.x, dy = b.y - a.y, len = System.Math.Sqrt(dx * dx + dy * dy);
            double half = HalfWidths[i];
            double px = len > 1e-6 ? -dy / len * half : half, py = len > 1e-6 ? dx / len * half : 0;
            var p = Points[i];
            var row = _row;
            for (int j = 0; j < cols; j++)
            {
                double side = 2.0 * j / (cols - 1) - 1;
                double x = p.x + side * px, y = p.y + side * py;
                row[j] = _root.parent.InverseTransformPoint(WorldFrame.ToUnity(x, y, _ground.groundHeight(x, y) + Lift));
            }
            return row;
        }

        public void Destroy()
        {
            RiderRig.Gone(_mesh);
            RiderRig.Gone(Material);
            RiderRig.Gone(_root.gameObject);
        }
    }
}
