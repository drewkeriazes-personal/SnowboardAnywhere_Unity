using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The time trial ghost's trail, fanning out as a cone off the tail of its board. Heavenly and Shadow leave a glowing
    /// ribbon along the ghost's last <see cref="Window"/> seconds, fading with age. Fire and Ice lay a path that stays for
    /// the whole run: Fire's burns for a second, then lies as a singed strip of bare ground; Ice's is glazed. How the
    /// paths ride is <see cref="GhostPatch"/>.
    /// </summary>
    public sealed class GhostTrail
    {
        /// <summary>how far back the glowing trail reaches (s of the ghost's run)</summary>
        public const double Window = 8;
        /// <summary>a glowing trail's width unless its style sets one, and every trail's height over the ground (m)</summary>
        const float Width = 0.5f, Lift = 0.04f;
        /// <summary>Fire's burned path's width, and every trail's width at the board's tail (m)</summary>
        public const float BurnWidth = 3.6f, ConeTip = 0.3f;
        /// <summary>the age (s) at which a trail's cone reaches its full width</summary>
        public const double ConeAge = 0.6;
        /// <summary>Ice's glazed strip (m)</summary>
        public const float IceWidth = 2.4f;
        /// <summary>a 10 Hz ghost over the window, the current pose and room for faster old ghosts</summary>
        const int MaxPoints = 128;
        /// <summary>a lasting path keeps the whole run, one point every PathStep m, at most PathPoints</summary>
        const int PathPoints = 4096;
        const double PathStep = 1.5;
        /// <summary>vertices across a lasting path, each on the ground, so the wide band follows the slope across</summary>
        const int PathColumns = 7;
        /// <summary>after this age (s) a row of a lasting path no longer changes (its width and heat are final)</summary>
        const double Settled = 4;

        enum Mode { Glow, Burn, Ice }

        readonly IGround _ground;
        readonly Transform _root;
        readonly Mesh _mesh;
        readonly List<Vector3> _verts = new List<Vector3>(MaxPoints * 2);
        readonly List<Color> _colours = new List<Color>(MaxPoints * 2);
        readonly List<Vector2> _uv = new List<Vector2>(MaxPoints * 2);
        readonly List<int> _tris = new List<int>(MaxPoints * 6);
        readonly List<(double x, double y, double t)> _points = new List<(double, double, double)>(MaxPoints);
        readonly List<double> _half = new List<double>(MaxPoints);
        /// <summary>the vertices of settled rows of a lasting path, by point index (their ground reads are done once)</summary>
        readonly List<Vector3[]> _rows = new List<Vector3[]>();
        double _lastTime = double.NaN;
        /// <summary>the best a lasting path was read from, and the next of its samples not yet read</summary>
        Best _pathBest;
        int _next;
        /// <summary>a row's vertices until it settles into <see cref="_rows"/></summary>
        readonly Vector3[] _row = new Vector3[PathColumns];
        Color _colour = Color.white;
        Mode _mode;
        float _glowWidth = Width;

        public Material Material { get; }
        /// <summary>the ribbon drawn (its vertex colours carry the fade)</summary>
        public Mesh Mesh => _mesh;
        /// <summary>the points drawn this frame (pack x, y and the ghost's time there)</summary>
        public IReadOnlyList<(double x, double y, double t)> Points => _points;
        /// <summary>the path's half width at each point (m)</summary>
        public IReadOnlyList<double> HalfWidths => _half;
        public bool Visible => _root.gameObject.activeSelf;
        /// <summary>the path stays for the whole run (a style with an ability)</summary>
        public bool Lasting => _mode != Mode.Glow;
        /// <summary>the run time the trail was last shown at (s)</summary>
        public double Time => _lastTime;
        /// <summary>the widest half width any path has (m)</summary>
        public const double MaxHalfWidth = BurnWidth / 2;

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
            _glowWidth = look.TrailWidth > 0 ? look.TrailWidth : Width;
            _mode = look.Ability == GhostAbility.Melt ? Mode.Burn : look.Ability == GhostAbility.Freeze ? Mode.Ice : Mode.Glow;
            _rows.Clear();
            _pathBest = null; // the path is read again in the new mode
            GhostMaterials.Blend(Material, look.Additive && _mode == Mode.Glow); // a lasting path covers the snow
            Material.SetFloat("_OnSnow", _mode == Mode.Burn ? 1 : 0); // the burned ground lies down in its own melt
            Material.SetFloat("_Bare", _mode == Mode.Burn ? 1 : _mode == Mode.Ice ? 2 : 0);
        }

        /// <summary>
        /// the trail of <paramref name="best"/>'s ghost at run time <paramref name="time"/>, ending at
        /// <paramref name="now"/>; null hides it
        /// </summary>
        public void Show(Best best, double time, GhostSample now)
        {
            if (best == null || now == null) { Hide(); return; }
            bool newRun = !(time >= _lastTime) || best != _pathBest;
            _lastTime = time;
            if (Lasting) ShowPath(best, time, now, newRun);
            else ShowGlow(best, time, now);
            if (_points.Count < 2) { Hide(); return; }
            Build(time);
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
        }

        /// <summary>the last <see cref="Window"/> s of the run, read afresh each frame (at most <see cref="MaxPoints"/>)</summary>
        void ShowGlow(Best best, double time, GhostSample now)
        {
            _points.Clear();
            _half.Clear();
            var samples = best.samples;
            for (int i = FirstAfter(samples, time - Window); i < samples.Length; i++)
            {
                var s = samples[i];
                if (s.t >= now.t || _points.Count == MaxPoints - 1) break;
                Add(s.x, s.y, s.t, time);
            }
            // the pose's own time: a finished ghost stands at its last sample, and its trail fades out behind it
            if (now.t > time - Window) Add(now.x, now.y, now.t, time);
        }

        /// <summary>
        /// the whole run so far, one point every <see cref="PathStep"/> m: kept from frame to frame, reading only the
        /// samples the ghost passed since the last one (a new run or a new best starts it over), then the pose
        /// </summary>
        void ShowPath(Best best, double time, GhostSample now, bool newRun)
        {
            int last = _points.Count - 1;
            if (newRun)
            {
                _points.Clear(); _half.Clear(); _rows.Clear();
                _next = 0;
                _pathBest = best;
            }
            else if (last >= 0) { _points.RemoveAt(last); _half.RemoveAt(last); } // last frame's pose
            var samples = best.samples;
            for (; _next < samples.Length; _next++)
            {
                var s = samples[_next];
                if (s.t >= now.t || _points.Count == PathPoints - 1) break;
                if (_points.Count > 0 && Dist(_points[_points.Count - 1], s.x, s.y) < PathStep) continue;
                Add(s.x, s.y, s.t, time);
            }
            Add(now.x, now.y, now.t, time);
            // the cone's young end widens with age: back to the first point already at its full width
            for (int i = _points.Count - 1; i >= 0; i--)
            {
                double age = time - _points[i].t, h = HalfWidth(age);
                if (age >= ConeAge && h == _half[i]) break;
                _half[i] = h;
            }
        }

        /// <summary>the first of <paramref name="samples"/> (in time order) later than <paramref name="cut"/> s</summary>
        static int FirstAfter(GhostSample[] samples, double cut)
        {
            int lo = 0, hi = samples.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (samples[mid].t <= cut) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        static double Dist((double x, double y, double t) p, double x, double y) =>
            System.Math.Sqrt((p.x - x) * (p.x - x) + (p.y - y) * (p.y - y));

        void Add(double x, double y, double t, double time)
        {
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y)) return;
            _points.Add((x, y, t));
            _half.Add(HalfWidth(time - t));
        }

        /// <summary>the half width (m) of the path at a point <paramref name="age"/> s old</summary>
        double HalfWidth(double age)
        {
            // every trail fans out as a cone off the tail of the board
            double k = System.Math.Min(1, System.Math.Max(0, age / ConeAge));
            k = k * k * (3 - 2 * k);
            double full = _mode == Mode.Burn ? BurnWidth : _mode == Mode.Ice ? IceWidth : _glowWidth;
            return (ConeTip + (full - ConeTip) * k) / 2;
        }

        public void Hide()
        {
            _points.Clear();
            _half.Clear();
            _pathBest = null;
            if (_root.gameObject.activeSelf) _root.gameObject.SetActive(false);
        }

        /// <summary>
        /// vertices across the path at each point, on the ground. A glowing trail fades by age; a lasting path carries its
        /// age in uv.y (the shader burns, singes or glazes by it), and its settled rows are read from the ground once.
        /// </summary>
        void Build(double time)
        {
            _verts.Clear(); _colours.Clear(); _uv.Clear(); _tris.Clear();
            int n = _points.Count, cols = Lasting ? PathColumns : 2;
            for (int i = 0; i < n; i++)
            {
                var p = _points[i];
                double age = time - p.t;
                var c = _colour;
                if (Lasting) c = Color.white;
                else c.a *= (float)System.Math.Max(0, 1 - age / Window);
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
            int n = _points.Count;
            var a = _points[i > 0 ? i - 1 : i];
            var b = _points[i < n - 1 ? i + 1 : i];
            double dx = b.x - a.x, dy = b.y - a.y, len = System.Math.Sqrt(dx * dx + dy * dy);
            double half = _half[i];
            double px = len > 1e-6 ? -dy / len * half : half, py = len > 1e-6 ? dx / len * half : 0;
            var p = _points[i];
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
