using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the ghost's lasting path rides, under the player's board in a time trial: Fire's singed strip is wet bare
    /// ground (slow, and it scrapes like rock); Ice's strip is glazed (fast, little grip) between two banks of snow that
    /// build up behind it, solid ground the board rides up, so the path becomes a luge run. Set on the player's rider
    /// only while a time trial runs a ghost with an ability.
    /// </summary>
    public sealed class GhostPatch : ISnowPatch
    {
        /// <summary>wet bare ground: about 20 times groomed's base drag</summary>
        public static readonly SnowFeel Scorched = new SnowFeel(0.8, 1.4, 0.04, 0.85, 1.3, 0.05);
        /// <summary>glazed ice: a third of groomed's grip, almost no drag</summary>
        public static readonly SnowFeel Glazed = new SnowFeel(0.3, 0.02, 0, 1.0, 0.3, 0.003);
        /// <summary>
        /// Heavenly's trail: a little more grip and a push along the board's travel (a negative drag, m/s^2), strongest
        /// where the ghost just passed and gone where its trail has faded (<see cref="GhostTrail.Window"/>)
        /// </summary>
        public static readonly SnowFeel Blessed = new SnowFeel(1.1, -1.8, 0, 1.0, 0.8, 0.02);
        /// <summary>the share of rock the singed strip reads as (the scrape sound and the rock grip)</summary>
        const double ScorchedRock = 0.6;
        /// <summary>a bank's crest height (m), its width from the path's edge outward (m), where its crest sits across that
        /// width, and the ghost's age (s) over which it builds from nothing</summary>
        public const double BankHeight = 0.8, BankWidth = 1.8, BankCrest = 0.45, BankFrom = 0.2, BankBuilt = 1.5;
        /// <summary>the segment grid's cell (m): wider than a half path plus a bank</summary>
        const double Cell = 8;

        GhostTrail _trail;
        GhostAbility _ability;
        readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
        /// <summary>segments 1.._indexed are in the grid; the last segment (to the moving pose) is always checked</summary>
        int _indexed;
        int _seenCount;

        /// <summary>the path to ride: <paramref name="trail"/>'s, for <paramref name="ability"/></summary>
        public void Set(GhostTrail trail, GhostAbility ability)
        {
            _trail = trail; _ability = ability;
            Reset();
        }

        bool On => _trail != null && _trail.Visible && _ability != GhostAbility.None && _trail.Points.Count >= 2;

        public void Apply(double x, double y, SnowState snow, SurfaceInfo surface)
        {
            if (!On) return;
            Sync();
            Nearest(x, y, out double d, out double h, out double age);
            if (double.IsInfinity(d) || h <= 0) return;
            double k = Math.Clamp((d / h - 0.75) / 0.25, 0, 1);
            double w = 1 - k * k * (3 - 2 * k);
            if (_ability == GhostAbility.Boost)
            {
                Blessed.BlendInto(snow, w * Math.Max(0, 1 - age / GhostTrail.Window));
                return;
            }
            if (_ability == GhostAbility.Melt)
            {
                Scorched.BlendInto(snow, w);
                surface.Rock = Math.Max(surface.Rock, ScorchedRock * w);
            }
            else Glazed.BlendInto(snow, w);
        }

        public double Bank(double x, double y)
        {
            if (!On || _ability != GhostAbility.Freeze) return 0;
            Sync();
            // the highest bank of any nearby segment, but none inside the path itself (a tight bend's far bank never
            // pokes into the run)
            double best = 0;
            bool inside = false;
            Visit(x, y, (d, h, age) =>
            {
                if (d < h) inside = true;
                else best = Math.Max(best, Profile(d - h, age));
            });
            return inside ? 0 : best;
        }

        /// <summary>a bank's height <paramref name="out"/> m outside the path's edge, built for <paramref name="age"/> s</summary>
        public static double Profile(double @out, double age)
        {
            double s = @out / BankWidth;
            if (s <= 0 || s >= 1) return 0;
            double grown = Smooth((age - BankFrom) / (BankBuilt - BankFrom));
            double shape = s < BankCrest ? Smooth(s / BankCrest) : 1 - Smooth((s - BankCrest) / (1 - BankCrest));
            return BankHeight * grown * shape;
        }

        static double Smooth(double k)
        {
            k = Math.Clamp(k, 0, 1);
            return k * k * (3 - 2 * k);
        }

        /// <summary>the distance to the path's centre line, its half width and its age there, at the nearest segment</summary>
        void Nearest(double x, double y, out double dist, out double half, out double age)
        {
            double bd = double.PositiveInfinity, bh = 0, ba = 0;
            Visit(x, y, (d, h, a) => { if (d < bd) { bd = d; bh = h; ba = a; } });
            dist = bd; half = bh; age = ba;
        }

        void Visit(double x, double y, Action<double, double, double> each)
        {
            var pts = _trail.Points;
            int n = pts.Count;
            // a glowing trail drops its old points, so its indices move: it is short, read it all
            if (!_trail.Lasting) { for (int i = 1; i < n; i++) Segment(i, x, y, each); return; }
            long key = Key(Math.Floor(x / Cell), Math.Floor(y / Cell));
            if (_grid.TryGetValue(key, out var list)) foreach (int i in list) Segment(i, x, y, each);
            if (n >= 2 && _indexed < n - 1) for (int i = _indexed + 1; i <= n - 1; i++) Segment(i, x, y, each);
        }

        void Segment(int i, double x, double y, Action<double, double, double> each)
        {
            var pts = _trail.Points;
            var half = _trail.HalfWidths;
            var a = pts[i - 1]; var b = pts[i];
            double dx = b.x - a.x, dy = b.y - a.y, len2 = dx * dx + dy * dy;
            double t = len2 > 1e-9 ? Math.Clamp(((x - a.x) * dx + (y - a.y) * dy) / len2, 0, 1) : 0;
            double cx = a.x + dx * t - x, cy = a.y + dy * t - y;
            double h = half[i - 1] + (half[i] - half[i - 1]) * t;
            double tm = a.t + (b.t - a.t) * t;
            each(Math.Sqrt(cx * cx + cy * cy), h, _trail.Time - tm);
        }

        /// <summary>the grid follows the trail: settled segments go in once; a shorter trail (a new run) starts it over</summary>
        void Sync()
        {
            if (!_trail.Lasting) return;
            int n = _trail.Points.Count;
            if (n < _seenCount) Reset();
            _seenCount = n;
            var pts = _trail.Points;
            // every segment but the last, whose end is the moving pose
            for (int i = _indexed + 1; i <= n - 2; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double r = GhostTrail.MaxHalfWidth + BankWidth;
                int x0 = (int)Math.Floor((Math.Min(a.x, b.x) - r) / Cell), x1 = (int)Math.Floor((Math.Max(a.x, b.x) + r) / Cell);
                int y0 = (int)Math.Floor((Math.Min(a.y, b.y) - r) / Cell), y1 = (int)Math.Floor((Math.Max(a.y, b.y) + r) / Cell);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cy = y0; cy <= y1; cy++)
                    {
                        long key = Key(cx, cy);
                        if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = new List<int>();
                        list.Add(i);
                    }
                _indexed = i;
            }
        }

        void Reset()
        {
            _grid.Clear();
            _indexed = 0;
            _seenCount = 0;
        }

        static long Key(double cx, double cy) => ((long)cx << 32) ^ (uint)(int)cy;
    }

    /// <summary>
    /// Ice's banks of snow, drawn: two walls along its glazed path, each <see cref="GhostPatch.Profile"/> high across
    /// its width, built up behind the ghost (the same heights the board rides).
    /// </summary>
    public sealed class GhostBanks
    {
        /// <summary>vertices across one bank</summary>
        const int Across = 7;

        readonly IGround _ground;
        readonly UnityEngine.Transform _root;
        readonly UnityEngine.Mesh _mesh;
        readonly List<UnityEngine.Vector3> _verts = new List<UnityEngine.Vector3>();
        readonly List<UnityEngine.Vector2> _uv = new List<UnityEngine.Vector2>();
        readonly List<UnityEngine.Color> _colours = new List<UnityEngine.Color>();
        readonly List<int> _tris = new List<int>();
        /// <summary>the ground height under each settled point's bank vertices, read once</summary>
        readonly List<double[]> _bases = new List<double[]>();
        int _built = -1;

        public UnityEngine.Material Material { get; }
        public bool Visible => _root.gameObject.activeSelf;

        public GhostBanks(UnityEngine.Transform parent, IGround ground, UnityEngine.Shader glow)
        {
            _ground = ground;
            var go = new UnityEngine.GameObject("ghost snow banks", typeof(UnityEngine.MeshFilter), typeof(UnityEngine.MeshRenderer));
            _root = go.transform;
            _root.SetParent(parent, false);
            _mesh = new UnityEngine.Mesh { name = "ghost snow banks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            go.GetComponent<UnityEngine.MeshFilter>().sharedMesh = _mesh;
            Material = new UnityEngine.Material(glow) { name = "ghost snow banks" };
            Material.SetFloat("_Bare", 3);
            GhostMaterials.Blend(Material, false);
            var r = go.GetComponent<UnityEngine.MeshRenderer>();
            r.sharedMaterial = Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.SetActive(false);
        }

        /// <summary>the banks along <paramref name="trail"/>'s path; rebuilt as a point is added (about 10 times a second)</summary>
        public void Show(GhostTrail trail)
        {
            var pts = trail.Points;
            int n = pts.Count;
            if (n < 2) { Hide(); return; }
            if (n < _built) _bases.Clear();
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
                    bases = new double[row];
                    for (int side = 0; side < 2; side++)
                        for (int j = 0; j < Across; j++)
                        {
                            double off = (side == 0 ? -1 : 1) * (h + GhostPatch.BankWidth * j / (Across - 1));
                            bases[side * Across + j] = _ground.groundHeight(p.x + ux * off, p.y + uy * off);
                        }
                    if (settled && i == _bases.Count) _bases.Add(bases);
                }
                for (int side = 0; side < 2; side++)
                    for (int j = 0; j < Across; j++)
                    {
                        double outw = GhostPatch.BankWidth * j / (Across - 1);
                        double off = (side == 0 ? -1 : 1) * (h + outw);
                        double z = bases[side * Across + j] + GhostPatch.Profile(outw, age) - (j == 0 || j == Across - 1 ? 0.05 : 0);
                        _verts.Add(Local(p.x + ux * off, p.y + uy * off, z));
                        _uv.Add(new UnityEngine.Vector2((float)j / (Across - 1), 0));
                        _colours.Add(UnityEngine.Color.white);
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

        UnityEngine.Vector3 Local(double x, double y, double z) =>
            _root.parent.InverseTransformPoint(World.WorldFrame.ToUnity(x, y, z));

        public void Hide()
        {
            _built = -1;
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
