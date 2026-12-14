using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the ghost's lasting path rides, under the player's board in a time trial: Fire's singed strip is wet bare
    /// ground (slow, and it scrapes like rock), Ice's strip is glazed (fast, little grip) and its snow piles bog the board
    /// down like deep powder. Set on the player's rider only while a time trial runs a ghost with an ability.
    /// </summary>
    public sealed class GhostPatch : ISnowPatch
    {
        /// <summary>wet bare ground: about 20 times groomed's base drag</summary>
        public static readonly SnowFeel Scorched = new SnowFeel(0.8, 1.4, 0.04, 0.85, 1.3, 0.05);
        /// <summary>glazed ice: a third of groomed's grip, almost no drag</summary>
        public static readonly SnowFeel Glazed = new SnowFeel(0.3, 0.02, 0, 1.0, 0.3, 0.003);
        /// <summary>a heaped pile of loose snow</summary>
        public static readonly SnowFeel Heaped = new SnowFeel(0.85, 1.1, 0.03, 0.7, 1.3, 0.35);
        /// <summary>the share of rock the singed strip reads as (the scrape sound and the rock grip)</summary>
        const double ScorchedRock = 0.6;

        GhostTrail _trail;
        GhostPiles _piles;
        GhostAbility _ability;

        /// <summary>the path to ride: <paramref name="trail"/>'s and <paramref name="piles"/>' for <paramref name="ability"/></summary>
        public void Set(GhostTrail trail, GhostPiles piles, GhostAbility ability)
        {
            _trail = trail; _piles = piles; _ability = ability;
        }

        public void Apply(double x, double y, SnowState snow, SurfaceInfo surface)
        {
            if (_trail == null || !_trail.Visible || _ability == GhostAbility.None) return;
            double w = OnPath(x, y);
            if (_ability == GhostAbility.Melt)
            {
                Scorched.BlendInto(snow, w);
                surface.Rock = Math.Max(surface.Rock, ScorchedRock * w);
            }
            else
            {
                Glazed.BlendInto(snow, w);
                if (_piles != null) Heaped.BlendInto(snow, _piles.InPile(x, y));
            }
        }

        /// <summary>0..1 how far inside the path (x, y) is: 1 inside three quarters of its half width, 0 off it</summary>
        double OnPath(double x, double y)
        {
            var pts = _trail.Points;
            var half = _trail.HalfWidths;
            double best = double.PositiveInfinity;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double reach = Math.Max(half[i - 1], half[i]) + 4;
                if (Math.Abs(x - a.x) > reach + Math.Abs(b.x - a.x) || Math.Abs(y - a.y) > reach + Math.Abs(b.y - a.y)) continue;
                double dx = b.x - a.x, dy = b.y - a.y, len2 = dx * dx + dy * dy;
                double t = len2 > 1e-9 ? Math.Clamp(((x - a.x) * dx + (y - a.y) * dy) / len2, 0, 1) : 0;
                double cx = a.x + dx * t - x, cy = a.y + dy * t - y;
                double h = half[i - 1] + (half[i] - half[i - 1]) * t;
                if (h <= 0) continue;
                best = Math.Min(best, Math.Sqrt(cx * cx + cy * cy) / h);
            }
            double k = Math.Clamp((best - 0.75) / 0.25, 0, 1);
            return 1 - k * k * (3 - 2 * k);
        }
    }

    /// <summary>
    /// Ice's snow piles: small heaps beside its glazed path, one every <see cref="Every"/> m on alternate sides, each
    /// building up over <see cref="Grow"/> s after the ghost passes.
    /// </summary>
    public sealed class GhostPiles
    {
        public const double Every = 7, Radius = 0.9, Height = 0.45, Grow = 1.5, Out = 0.5;
        const int Rings = 4, Segments = 10;

        readonly IGround _ground;
        readonly UnityEngine.Transform _root;
        readonly UnityEngine.Mesh _mesh;
        readonly List<(double x, double y, double t)> _piles = new List<(double, double, double)>();
        /// <summary>the ground height under each pile's vertices, read once per pile</summary>
        readonly List<double[]> _bases = new List<double[]>();
        readonly List<UnityEngine.Vector3> _verts = new List<UnityEngine.Vector3>();
        readonly List<UnityEngine.Vector2> _uv = new List<UnityEngine.Vector2>();
        readonly List<UnityEngine.Color> _colours = new List<UnityEngine.Color>();
        readonly List<int> _tris = new List<int>();
        double _time;

        public UnityEngine.Material Material { get; }
        public bool Visible => _root.gameObject.activeSelf;

        public GhostPiles(UnityEngine.Transform parent, IGround ground, UnityEngine.Shader glow)
        {
            _ground = ground;
            var go = new UnityEngine.GameObject("ghost snow piles", typeof(UnityEngine.MeshFilter), typeof(UnityEngine.MeshRenderer));
            _root = go.transform;
            _root.SetParent(parent, false);
            _mesh = new UnityEngine.Mesh { name = "ghost snow piles", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            go.GetComponent<UnityEngine.MeshFilter>().sharedMesh = _mesh;
            Material = new UnityEngine.Material(glow) { name = "ghost snow piles" };
            Material.SetFloat("_Bare", 3);
            GhostMaterials.Blend(Material, false);
            var r = go.GetComponent<UnityEngine.MeshRenderer>();
            r.sharedMaterial = Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.SetActive(false);
        }

        /// <summary>0..1 how deep into a pile (x, y) is</summary>
        public double InPile(double x, double y)
        {
            if (!Visible) return 0;
            double best = 0;
            foreach (var p in _piles)
            {
                double dx = x - p.x, dy = y - p.y;
                if (Math.Abs(dx) > Radius || Math.Abs(dy) > Radius) continue;
                double grown = Math.Clamp((_time - p.t) / Grow, 0, 1);
                best = Math.Max(best, grown * Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy) / Radius));
            }
            return Math.Min(1, best * 1.6);
        }

        /// <summary>the piles beside <paramref name="trail"/>'s path at run time <paramref name="time"/></summary>
        public void Show(GhostTrail trail, double time)
        {
            if (time < _time) { _piles.Clear(); _bases.Clear(); }
            _time = time;
            var pts = trail.Points;
            var half = trail.HalfWidths;
            // walk the path, dropping a pile every Every m; a pile once placed keeps its spot
            double along = 0, next = Every;
            int placed = 0;
            for (int i = 1; i < pts.Count - 1; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double dx = b.x - a.x, dy = b.y - a.y, len = Math.Sqrt(dx * dx + dy * dy);
                along += len;
                if (along < next || len < 1e-6) continue;
                next += Every;
                if (placed++ < _piles.Count) continue;
                double side = (placed % 2 == 0 ? 1 : -1) * (half[i] + Out + Radius * 0.6);
                double x = b.x - dy / len * side, y = b.y + dx / len * side;
                _piles.Add((x, y, b.t));
                _bases.Add(Bases(x, y));
            }
            if (_piles.Count == 0) { Hide(); return; }
            Build();
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
        }

        double[] Bases(double x, double y)
        {
            var h = new double[Rings * Segments + 1];
            h[0] = _ground.groundHeight(x, y);
            for (int r = 1; r <= Rings; r++)
                for (int s = 0; s < Segments; s++)
                {
                    double a = s * 2 * Math.PI / Segments, d = Radius * r / Rings;
                    h[(r - 1) * Segments + s + 1] = _ground.groundHeight(x + Math.Cos(a) * d, y + Math.Sin(a) * d);
                }
            return h;
        }

        void Build()
        {
            _verts.Clear(); _uv.Clear(); _tris.Clear();
            for (int p = 0; p < _piles.Count; p++)
            {
                var pile = _piles[p];
                var h = _bases[p];
                double grown = Math.Clamp((_time - pile.t) / Grow, 0, 1);
                double top = Height * grown * (0.8 + 0.4 * Frac(pile.x * 0.37 + pile.y * 0.71));
                int o = _verts.Count;
                _verts.Add(Local(pile.x, pile.y, h[0] + top));
                _uv.Add(new UnityEngine.Vector2(0.5f, 0));
                for (int r = 1; r <= Rings; r++)
                    for (int s = 0; s < Segments; s++)
                    {
                        double a = s * 2 * Math.PI / Segments, d = Radius * r / Rings, f = (double)r / Rings;
                        double rise = top * Math.Cos(f * Math.PI / 2) - 0.05 * f; // a dome, its rim tucked under the snow
                        _verts.Add(Local(pile.x + Math.Cos(a) * d, pile.y + Math.Sin(a) * d, h[(r - 1) * Segments + s + 1] + rise));
                        _uv.Add(new UnityEngine.Vector2(0.5f, (float)f));
                    }
                for (int s = 0; s < Segments; s++)
                {
                    int s1 = (s + 1) % Segments;
                    _tris.Add(o); _tris.Add(o + 1 + s1); _tris.Add(o + 1 + s);
                    for (int r = 1; r < Rings; r++)
                    {
                        int a0 = o + 1 + (r - 1) * Segments, b0 = o + 1 + r * Segments;
                        _tris.Add(a0 + s); _tris.Add(a0 + s1); _tris.Add(b0 + s);
                        _tris.Add(a0 + s1); _tris.Add(b0 + s1); _tris.Add(b0 + s);
                    }
                }
            }
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uv);
            _colours.Clear();
            for (int i = 0; i < _verts.Count; i++) _colours.Add(UnityEngine.Color.white);
            _mesh.SetColors(_colours);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        static double Frac(double v) => v - Math.Floor(v);

        UnityEngine.Vector3 Local(double x, double y, double z) =>
            _root.parent.InverseTransformPoint(World.WorldFrame.ToUnity(x, y, z));

        public void Hide()
        {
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
