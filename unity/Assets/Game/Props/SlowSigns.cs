using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The SLOW banners at each <see cref="SlowSignSites"/> site: yellow mesh with SLOW repeated along it, strung between poles in
    /// <see cref="SlowSets"/>' staggered rows. TS (world/SlowSigns.ts) stands one small yellow panel on a post there; this departs
    /// from it on purpose, after the banners resorts string (skiwhitefish.com/slow-areas, Fall Line's banner fence). The sites, the
    /// groomed edge a row reaches to and the re-seating on finer terrain are TS's. Each set is one mesh, rebuilt when the ground
    /// under it loads finer. The poles are solid within PostNear of the rider; the mesh lets him through, as the parks' nets do.
    /// </summary>
    public sealed class SlowSigns
    {
        const double EdgeIn = 1.5, OffsetMin = 5, OffsetMax = 30, GroomedMin = 0.35, CanopyMax = 0.5;
        const double Near = 500, PostNear = 200, PostR = 0.05;
        /// <summary>the mesh's foot and top over the snow, the poles' top, and how deep they go in (m)</summary>
        const float Foot = 0.25f, Top = 1.35f, PoleTop = 1.65f, Sink = 1.2f, PoleR = 0.022f;
        /// <summary>how far a panel hangs down and bellies down the hill in its middle (m), and its straight pieces</summary>
        const float Sag = 0.09f, Belly = 0.12f;
        const int Pieces = 5;
        /// <summary>the picture: a panel, one pixel to 5 mm, over a strip of the poles' colour</summary>
        const int TexW = 512, TexH = 256, PanelPx = 224;

        public sealed class Pole
        {
            /// <summary>where it stands (pack metres), and the terrain resolution its ground came from (infinity: not seated)</summary>
            public double X, Y, Z, Res = double.PositiveInfinity;
            /// <summary>its place in the collider while the rider is near</summary>
            public float[] Post;
            /// <summary>a panel hangs from it to the next pole</summary>
            public bool Hangs;
        }

        public sealed class Row
        {
            public SlowRow At;
            /// <summary>how far out its run is groomed (m), a first guess until the mask is <see cref="Edged"/> in</summary>
            public double Edge;
            public bool Edged;
            /// <summary>its poles from the run's line out</summary>
            public readonly List<Pole> Poles = new List<Pole>();
            internal Set Set;
        }

        internal sealed class Set
        {
            public readonly List<Row> Rows = new List<Row>();
            public MeshFilter Filter;
            public bool Dirty = true;
        }

        public readonly GameObject root = new GameObject("slow signs");
        public readonly List<Row> Rows = new List<Row>();
        readonly List<Set> _sets = new List<Set>();
        readonly Material _material;
        readonly IPropGround _ground;
        readonly ColliderFeed _feed;
        readonly Func<double, double, bool> _clear;
        readonly double[] _px = new double[4];
        bool _shown = true;

        public SlowSigns(Features features, string slug, IPropGround ground, ColliderFeed feed)
        {
            _ground = ground; _feed = feed;
            _clear = SlowSignSites.SignClear(features);
            var rows = SlowSets.Rows(features, SlowSignSites.Sites(features, slug));
            if (rows.Count == 0) return; // nothing to draw: no mesh, no draw call
            _material = PropMaterial.Banner("slow banners", Picture());
            foreach (var at in rows)
            {
                if (at.First)
                {
                    var part = PropMaterial.Part(root.transform, "slow banners", null, true, _material);
                    _sets.Add(new Set { Filter = part.GetComponent<MeshFilter>() });
                }
                var row = new Row { At = at, Edge = at.Offset, Set = _sets[_sets.Count - 1] };
                row.Set.Rows.Add(row);
                Rows.Add(row);
                String(row);
            }
            foreach (var set in _sets) Rebuild(set);
        }

        /// <summary>yellow mesh, seen through between its threads, and SLOW printed solid across it</summary>
        static Texture2D Picture()
        {
            var g = new Canvas2D(TexW, TexH);
            Color32 yellow = Canvas2D.Hex("#ffe01e"), black = Canvas2D.Hex("#141414"), hole = yellow;
            hole.a = 0;
            g.FillRect(0, 0, TexW, PanelPx, yellow);
            // bands across with the snow between them, threads down: under half open, so far off, where the gaps are too small to
            // draw, it is whole and does not shimmer
            for (int y = 14; y < PanelPx - 14; y += 14)
                for (int x = 0; x < TexW; x += 32) g.FillRect(x + 2, y, 28, 6, hole);
            var font = Canvas2D.Family("Arial Black", "Helvetica Neue", "Arial");
            int size = Canvas2D.CapSize(font, 124, FontStyle.Bold);
            float w = Canvas2D.Measure(font, size, FontStyle.Bold, "SLOW");
            g.Text(font, size, FontStyle.Bold, "SLOW", TexW / 2f, PanelPx / 2f, black, "center", "middle", Mathf.Min(1, (TexW - 72) / w));
            g.FillRect(0, PanelPx, TexW, TexH - PanelPx, Canvas2D.Hex("#3b3d40"));
            return g.ToTexture("slow banner", 8);
        }

        /// <summary>shown, with their poles in the collider (default); false hides every banner and lets the board through</summary>
        public bool Visible
        {
            get => _shown;
            set
            {
                if (value == _shown) return;
                _shown = value;
                root.SetActive(value);
                if (!value) foreach (var row in Rows) DropPosts(row);
            }
        }

        /// <summary>the row's poles for the edge it knows, seated; a banner that would stand by a lift or a building is left out</summary>
        void String(Row row)
        {
            DropPosts(row);
            row.Poles.Clear();
            foreach (var (from, to) in SlowSets.Banners(row.Edge))
            {
                int panels = (int)Math.Round((to - from) / SlowSets.Panel), first = row.Poles.Count;
                for (int i = 0; i <= panels; i++)
                {
                    var (x, y) = row.At.Out(from + i * SlowSets.Panel);
                    if (_clear(x, y)) row.Poles.Add(new Pole { X = x, Y = y, Z = double.NaN, Hangs = i < panels });
                }
                if (row.Poles.Count - first <= panels) row.Poles.RemoveRange(first, row.Poles.Count - first);
            }
            foreach (var pole in row.Poles) Seat(pole);
            row.Set.Dirty = true;
        }

        /// <summary>stand a pole on the finest terrain loaded under it; true when it moved</summary>
        bool Seat(Pole p)
        {
            double z = _ground.Height(p.X, p.Y);
            if (double.IsNaN(z) || double.IsInfinity(z)) return false;
            p.Res = _ground.FinestRes(p.X, p.Y);
            if (Math.Abs(z - p.Z) < 0.01) return false;
            p.Z = z;
            if (p.Post != null) { p.Post[3] = (float)(z - 1); p.Post[4] = (float)z + PoleTop; }
            return true;
        }

        /// <summary>
        /// how far out the row's run is groomed, once the mask under it is in: walk out until the snow is not groomed (or trees
        /// start), and EdgeIn m back in. False while it is not in.
        /// </summary>
        bool Edge(Row row)
        {
            if (!_ground.HasMask) return true;
            var (fx, fy) = row.At.Out(OffsetMax);
            if (!_ground.MaskHas(row.At.X, row.At.Y) || !_ground.MaskHas(fx, fy)) return false;
            double d = OffsetMin;
            for (; d <= OffsetMax; d += 1)
            {
                var (x, y) = row.At.Out(d);
                var v = _ground.MaskSample(x, y, _px);
                if (v[2] <= GroomedMin || v[3] >= CanopyMax) break;
            }
            if (d <= OffsetMax) row.Edge = Math.Max(OffsetMin, d - EdgeIn);
            return true;
        }

        void DropPosts(Row row)
        {
            foreach (var p in row.Poles)
            {
                if (p.Post != null) _feed?.Drop(p);
                p.Post = null;
            }
        }

        /// <summary>each frame: string and seat the rows near the streaming focus (fx, fy), poles near the rider (pack metres)</summary>
        public void Maintain(double fx, double fy, double rx, double ry)
        {
            if (!_shown) return;
            foreach (var row in Rows)
            {
                if (Sim.Geom2D.Length(fx - row.At.X, fy - row.At.Y) > Near) continue;
                if (!row.Edged && Edge(row)) { row.Edged = true; String(row); }
                bool post = _feed != null && Sim.Geom2D.Length(rx - row.At.X, ry - row.At.Y) < PostNear;
                foreach (var p in row.Poles)
                {
                    if (p.Res > 1 && Seat(p)) row.Set.Dirty = true;
                    if (post && p.Post == null && !double.IsNaN(p.Z))
                        p.Post = _feed.Cylinder(p, p.X, p.Y, PostR, p.Z - 1, p.Z + PoleTop);
                }
            }
            foreach (var set in _sets)
                if (set.Dirty) Rebuild(set);
        }

        static void Rebuild(Set set)
        {
            set.Dirty = false;
            var m = new SolidMesh();
            var pole = new Vector2(0.5f, (TexH - PanelPx) / 2f / TexH);
            foreach (var row in set.Rows)
                for (int i = 0; i < row.Poles.Count; i++)
                {
                    var p = row.Poles[i];
                    if (double.IsNaN(p.Z)) continue;
                    var foot = WorldFrame.ToUnity(p.X, p.Y, p.Z);
                    m.Rod(foot - Vector3.up * Sink, foot + Vector3.up * PoleTop, PoleR, 6, pole, true);
                    if (!p.Hangs || double.IsNaN(row.Poles[i + 1].Z)) continue;
                    var next = WorldFrame.ToUnity(row.Poles[i + 1].X, row.Poles[i + 1].Y, row.Poles[i + 1].Z);
                    var down = WorldFrame.Dir(Math.Sin(row.At.Heading), Math.Cos(row.At.Heading), 0);
                    // left to right as a rider coming down reads it
                    if (Vector3.Dot(Vector3.Cross(Vector3.up, down), next - foot) < 0) (foot, next) = (next, foot);
                    Panel(m, foot, next, down);
                }
            var old = set.Filter.sharedMesh;
            set.Filter.sharedMesh = m.ToMesh("slow banners");
            if (old != null) PropMaterial.Destroy(old);
        }

        /// <summary>a panel hung between the poles at `left` and `right`, printed on both sides</summary>
        static void Panel(SolidMesh m, Vector3 left, Vector3 right, Vector3 down)
        {
            const float V0 = 1 - (float)PanelPx / TexH;
            Vector3 At(float u, float high)
            {
                float slack = 4 * u * (1 - u);
                return Vector3.Lerp(left, right, u) + Vector3.up * (high - Sag * slack) + down * (Belly * slack);
            }
            for (int i = 0; i < Pieces; i++)
            {
                float a = (float)i / Pieces, b = (i + 1f) / Pieces;
                Vector3 a0 = At(a, Foot), a1 = At(a, Top), b0 = At(b, Foot), b1 = At(b, Top);
                m.Quad(a0, a1, b1, b0, Rect.MinMaxRect(a, V0, b, 1));
                m.Quad(b0, b1, a1, a0, Rect.MinMaxRect(1 - b, V0, 1 - a, 1)); // from below too it reads the right way round
            }
        }
    }
}
