using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The trail signs of a resort: which it needs is <see cref="TrailSignSites"/>' rule, where each stands
    /// <see cref="TrailSignPlace"/>'s, and how it looks <see cref="TrailSignKit"/>'s. Only those the hand file shows are drawn
    /// until the rest have been looked at. A sign is stood once the ground and the mask under it are loaded, and again on finer
    /// ground. Its padded posts are solid near the rider; the panels are over his head or let him through.
    /// </summary>
    public sealed class TrailSigns
    {
        /// <summary>drawn within this of the streaming focus, where a panel is still two pixels high; posts are solid within PostNear
        /// (m)</summary>
        const double Near = 1500, PostNear = 200;
        const double PostR = 0.17, PostHigh = 2.2;

        public sealed class Sign
        {
            public TrailSignSite Site;
            public TrailSignKit Kit;
            /// <summary>null until the ground is in, and for good (with Done) when there is no place for it</summary>
            public TrailSignSpot? Spot;
            public bool Done;
            /// <summary>the ground at its left and right posts (pack metres), and the terrain it came from (infinity: not seated)</summary>
            public double Left = double.NaN, Right = double.NaN, Res = double.PositiveInfinity;
            public bool Solid;
            public GameObject Drawn;
            internal readonly List<Mesh> Meshes = new List<Mesh>();
        }

        public readonly GameObject root = new GameObject("trail signs");
        public readonly List<Sign> Signs = new List<Sign>();
        readonly SignFont _font;
        readonly Material _print;
        readonly IPropGround _ground;
        readonly ColliderFeed _feed;
        readonly TrailSignPlace _place;
        readonly TrailSignBook _book;
        readonly double _size;
        bool _shown = true;

        public TrailSigns(Features features, string slug, IPropGround ground, ColliderFeed feed,
            IEnumerable<(double x, double y, double r)> keepOut, TrailSignSwitch asked)
        {
            _ground = ground; _feed = feed; _size = asked.Size;
            if (asked.Off) return;
            _book = TrailSignBook.For(Resources.Load<TextAsset>("TrailSigns")?.text, slug, Debug.LogWarning);
            if (!asked.All && _book.Shown.Count == 0) return; // a resort with none yet costs nothing
            var sites = TrailSignSites.Of(features);
            foreach (string id in _book.Unknown(sites.Select(s => s.Id).ToList()))
                Debug.LogWarning($"TrailSigns.json: {slug} has no sign \"{id}\"; was a run renamed?");
            sites.RemoveAll(s => (!asked.All && !_book.Shown.Contains(s.Id)) || Fix(s)?.Hide == true);
            if (sites.Count == 0) return;
            _font = SignFont.Parse(Resources.Load<TextAsset>("SignFont").text);
            _print = Resources.Load<Material>("SignPrint");
            _place = new TrailSignPlace(features, slug, ground, keepOut);
            foreach (var site in sites)
                Signs.Add(new Sign { Site = site, Kit = new TrailSignKit(site.Panels, site.Stations[0].Heading, _font, _size) });
        }

        TrailSignFix Fix(TrailSignSite site) => _book.Fixes.TryGetValue(site.Id, out var fix) ? fix : null;

        /// <summary>drawn, with their posts in the collider (default); false hides every sign and lets the board through</summary>
        public bool Visible
        {
            get => _shown;
            set
            {
                if (value == _shown) return;
                _shown = value;
                root.SetActive(value);
                if (!value) foreach (var s in Signs) SetSolid(s, false);
            }
        }

        /// <summary>each frame: stand the signs near the streaming focus (fx, fy), posts near the rider (pack metres)</summary>
        public void Maintain(double fx, double fy, double rx, double ry)
        {
            if (!_shown) return;
            foreach (var s in Signs)
            {
                bool near = Geom2D.Length(fx - s.Site.X, fy - s.Site.Y) < Near;
                if (near && !s.Done) Stand(s);
                if (!(s.Spot is TrailSignSpot at)) continue;
                if (near && s.Res > 1 && Seat(s, at)) Draw(s, at);
                if (s.Drawn != null && s.Drawn.activeSelf != near) s.Drawn.SetActive(near);
                SetSolid(s, s.Drawn != null && Geom2D.Length(rx - at.X, ry - at.Y) < PostNear);
            }
        }

        void Stand(Sign s)
        {
            var fix = Fix(s.Site);
            double? turned = fix?.Heading * Math.PI / 180;
            if (fix?.X != null && fix.Y != null)
            {
                s.Spot = new TrailSignSpot(fix.X.Value, fix.Y.Value, turned ?? s.Site.Stations[0].Heading);
                _place.Take(s.Spot.Value);
                s.Done = true;
            }
            else
            {
                s.Done = _place.Find(s.Site, s.Kit.Wide, out s.Spot);
                if (s.Spot is TrailSignSpot at && turned != null) s.Spot = new TrailSignSpot(at.X, at.Y, turned.Value);
            }
            // further up a bend the reader faces another way, and the arrows with him
            if (s.Spot is TrailSignSpot found) s.Kit = new TrailSignKit(s.Site.Panels, found.Heading, _font, _size);
        }

        /// <summary>take the ground at both posts from the finest terrain loaded; true when either moved</summary>
        bool Seat(Sign s, TrailSignSpot at)
        {
            var (lx, ly) = at.Across(-s.Kit.PostAside);
            var (rx, ry) = at.Across(s.Kit.PostAside);
            double left = _ground.Height(lx, ly), right = _ground.Height(rx, ry);
            if (double.IsNaN(left) || double.IsNaN(right)) return false;
            s.Res = Math.Max(_ground.FinestRes(lx, ly), _ground.FinestRes(rx, ry));
            if (Math.Abs(left - s.Left) < 0.01 && Math.Abs(right - s.Right) < 0.01) return false;
            (s.Left, s.Right) = (left, right);
            return true;
        }

        void Draw(Sign s, TrailSignSpot at)
        {
            SetSolid(s, false);
            if (s.Drawn != null) PropMaterial.Destroy(s.Drawn);
            foreach (var old in s.Meshes) PropMaterial.Destroy(old);
            s.Meshes.Clear();
            double top = Math.Max(s.Left, s.Right);
            var go = s.Drawn = new GameObject(s.Site.Id);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = WorldFrame.ToUnity(at.X, at.Y, top);
            go.transform.localRotation = Quaternion.Euler(0, WorldFrame.Yaw(at.Heading), 0);
            var prints = new List<SignPrint>();
            var levels = BuiltDetail.Make(finest =>
            {
                var (mesh, print) = s.Kit.Build(s.Left - top, s.Right - top, finest);
                prints.Add(print);
                return mesh;
            });
            var meshes = BuiltLook.ToMeshes(levels, "trail sign");
            var drawn = BuiltLook.Show(go, meshes);
            s.Meshes.AddRange(meshes);
            var lettering = ToMesh(prints[0]);
            s.Meshes.Add(lettering);
            var group = go.GetComponent<LODGroup>();
            var lods = group.GetLODs();
            for (int i = 0; i < lods.Length; i++)
                if (prints[i] != null)
                    lods[i].renderers = new Renderer[]
                    {
                        drawn[i], PropMaterial.Part(drawn[i].transform, "print", lettering, false, _print).GetComponent<MeshRenderer>(),
                    };
            group.SetLODs(lods);
        }

        static Mesh ToMesh(SignPrint print)
        {
            var mesh = new Mesh
            {
                name = "trail sign print", vertices = print.Pos.Select(p => p.ToVector3()).ToArray(),
                normals = Enumerable.Repeat(Vector3.back, print.Pos.Count).ToArray(),
                uv = print.Uv.Select(p => new Vector2(p.u, p.v)).ToArray(),
                colors = print.Col.Select(c => new Color(c.r, c.g, c.b)).ToArray(),
            };
            mesh.SetTriangles(print.Tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        void SetSolid(Sign s, bool solid)
        {
            if (_feed == null || solid == s.Solid) return;
            s.Solid = solid;
            if (!solid) { _feed.Drop(s); return; }
            foreach (var (side, z) in new[] { (-1, s.Left), (1, s.Right) })
            {
                var (x, y) = s.Spot.Value.Across(side * s.Kit.PostAside);
                _feed.Cylinder(s, x, y, PostR, z - 1, z + PostHigh);
            }
        }
    }
}
