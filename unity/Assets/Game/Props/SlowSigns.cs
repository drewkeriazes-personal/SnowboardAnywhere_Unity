using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: FEAT-306's SLOW signs (TS world/SlowSigns.ts): a yellow panel with SLOW in black on a grey post, facing
    /// riders coming down, at each <see cref="SlowSignSites"/> site. All of them are one mesh with one material, rebuilt
    /// when a sign moves (TS: one InstancedMesh). A sign first stands OFFSET m off the run's line, moves to the groomed
    /// edge once the mask under it is in, and re-seats on the finest terrain as it streams. Posts are collider trunks
    /// within POST_NEAR of the rider, each sign its own ColliderFeed owner (so TS's BUG-082 re-add is not needed).
    /// </summary>
    public sealed class SlowSigns
    {
        const float PANEL_W = 1.1f, PANEL_H = 0.75f, PANEL_D = 0.03f, PANEL_Y = 1.35f;
        const float POST_W = 0.1f, POST_TOP = PANEL_Y + PANEL_H - 0.05f, SINK = 1.2f;
        const double POST_R = 0.12;
        const double EDGE_IN = 1.5, OFFSET_MIN = 5, OFFSET_MAX = 30;
        const double GROOMED_MIN = 0.35, CANOPY_MAX = 0.5;
        const double NEAR = 500, POST_NEAR = 200;
        const int TEX_W = 256, TEX_H = 192;
        const float TEX_FACE = 160f / 192;

        public sealed class Sign
        {
            public SlowSignSite site;
            /// <summary>where it stands now (pack metres) and the ground under it</summary>
            public double x, y, z;
            /// <summary>the terrain resolution its ground came from (Infinity before it is seated)</summary>
            public double res = double.PositiveInfinity;
            public bool edged;
            public float[] post;
        }

        public readonly GameObject root = new GameObject("slow signs");
        public readonly List<Sign> signs = new List<Sign>();
        public readonly Material material;
        readonly IPropGround ground;
        readonly ColliderFeed feed;
        readonly Func<double, double, bool> clear;
        readonly Geo sign;
        readonly Mesh mesh;
        readonly double[] px = new double[4];
        bool shown = true, dirty;

        public SlowSigns(Features features, string slug, IPropGround ground, ColliderFeed feed)
        {
            this.ground = ground; this.feed = feed;
            clear = SlowSignSites.SignClear(features);
            foreach (var site in SlowSignSites.Sites(features, slug))
                signs.Add(new Sign { site = site, x = site.cx + site.sx * site.offset, y = site.cy + site.sy * site.offset, z = site.cz });
            if (signs.Count == 0) return; // nothing to draw: no mesh, no draw call
            var map = SignTexture();
            // a little emissive so the yellow still reads in the shade and against the light, as reflective sign paint does
            material = PropMaterial.Lit("slow signs", "#ffffff", 0.6f, 0.1f, map, "#3a3a3a", map);
            sign = SignGeometry();
            mesh = new Mesh { name = "slow signs" };
            PropMaterial.Part(root.transform, "slow signs", mesh, true, material);
            for (int i = 0; i < signs.Count; i++) Seat(i, true);
            Rebuild();
        }

        static Texture2D SignTexture()
        {
            var g = new Canvas2D(TEX_W, TEX_H);
            float fh = TEX_H * TEX_FACE;
            Color32 black = Canvas2D.Hex("#141414");
            g.FillRect(0, 0, TEX_W, fh, Canvas2D.Hex("#f4c21a"));
            g.StrokeRect(12, 12, TEX_W - 24, fh - 24, 10, black);
            var font = Canvas2D.Family("Arial Black", "Helvetica Neue", "Arial");
            float w = Canvas2D.Measure(font, 92, FontStyle.Bold, "SLOW");
            g.Text(font, 92, FontStyle.Bold, "SLOW", TEX_W / 2f, fh / 2 + 4, black, "center", "middle", Math.Min(1, (TEX_W - 56) / w));
            g.FillRect(0, fh, TEX_W, TEX_H - fh, Canvas2D.Hex("#8a8d90"));
            return g.ToTexture("slow sign", 4);
        }

        static void GreyUVs(Geo g)
        {
            for (int i = 0; i < g.uv.Count; i++) g.uv[i] = new Vector2(0.5f, (1 - TEX_FACE) / 2);
        }

        /// <summary>one sign in three's frame: y up, the face toward +z (riders come from +z), ground at y = 0</summary>
        public static Geo SignGeometry()
        {
            var post = Geo.Box(POST_W, POST_TOP + SINK, POST_W).Translate(0, (POST_TOP - SINK) / 2, -PANEL_D / 2 - POST_W / 2);
            GreyUVs(post);
            var panel = Geo.Box(PANEL_W, PANEL_H, PANEL_D).Translate(0, PANEL_Y + PANEL_H / 2, 0);
            // the +z face (the fifth of six, four vertices each) shows the panel, the rest are grey
            for (int i = 0; i < panel.uv.Count; i++)
                panel.uv[i] = i / 4 == 4 ? new Vector2(panel.uv[i].x, 1 - TEX_FACE + panel.uv[i].y * TEX_FACE) : new Vector2(0.5f, (1 - TEX_FACE) / 2);
            return Geo.Merge(new[] { post, panel });
        }

        /// <summary>shown, with their posts in the collider (default); false hides every sign and lets the board through</summary>
        public bool Visible
        {
            get => shown;
            set
            {
                if (value == shown) return;
                shown = value;
                root.SetActive(value);
                if (!value) foreach (var s in signs) DropPost(s);
            }
        }

        /// <summary>stand sign i on the finest terrain loaded under it; true when it moved</summary>
        bool Seat(int i, bool force = false)
        {
            var s = signs[i];
            double z = ground.Height(s.x, s.y);
            bool fin = !double.IsNaN(z) && !double.IsInfinity(z);
            if (fin) s.res = ground.FinestRes(s.x, s.y);
            if (!force && (!fin || Math.Abs(z - s.z) < 0.01)) return false;
            if (fin) s.z = z;
            if (s.post != null) { s.post[3] = (float)(s.z - 1); s.post[4] = (float)(s.z + POST_TOP); }
            dirty = true;
            return true;
        }

        /// <summary>out to the groomed edge of its run once the mask under it is in: walk out until the snow is not groomed (or trees start), stand EDGE_IN m inside</summary>
        bool Edge(Sign s)
        {
            if (!ground.HasMask) return true;
            var t = s.site;
            if (!ground.MaskHas(t.cx, t.cy) || !ground.MaskHas(t.cx + t.sx * OFFSET_MAX, t.cy + t.sy * OFFSET_MAX)) return false;
            double d = OFFSET_MIN;
            for (; d <= OFFSET_MAX; d += 1)
            {
                var v = ground.MaskSample(t.cx + t.sx * d, t.cy + t.sy * d, px);
                if (v[2] <= GROOMED_MIN || v[3] >= CANOPY_MAX) break;
            }
            double off = d > OFFSET_MAX ? t.offset : Math.Max(OFFSET_MIN, d - EDGE_IN);
            double x = t.cx + t.sx * off, y = t.cy + t.sy * off;
            if (clear(x, y)) { s.x = x; s.y = y; }
            return true;
        }

        void DropPost(Sign s)
        {
            if (s.post != null) feed?.Drop(s);
            s.post = null;
        }

        /// <summary>each frame: place and seat the signs near the streaming focus (fx, fy), posts for those near the rider (pack metres)</summary>
        public void Maintain(double fx, double fy, double rx, double ry)
        {
            if (mesh == null || !shown) return;
            for (int i = 0; i < signs.Count; i++)
            {
                var s = signs[i];
                if (Math.Sqrt((fx - s.x) * (fx - s.x) + (fy - s.y) * (fy - s.y)) > NEAR) continue;
                double d = Math.Sqrt((rx - s.x) * (rx - s.x) + (ry - s.y) * (ry - s.y));
                if (!s.edged && Edge(s)) { s.edged = true; Seat(i, true); DropPost(s); }
                else if (s.res > 1) Seat(i);
                if (feed != null && d < POST_NEAR && s.post == null) s.post = feed.Cylinder(s, s.x, s.y, POST_R, s.z - 1, s.z + POST_TOP);
            }
            if (dirty) Rebuild();
        }

        void Rebuild()
        {
            dirty = false;
            var all = new List<Geo>(signs.Count);
            foreach (var s in signs)
            {
                // three: position (x, z, -y), turned -heading about y; built straight into three's frame here
                double c = Math.Cos(-s.site.heading), sn = Math.Sin(-s.site.heading);
                var o = WorldFrame.ToUnity(s.x, s.y, s.z);
                var one = Geo.Merge(new[] { sign });
                for (int k = 0; k < one.Count; k++)
                {
                    Vector3 p = one.pos[k], n = one.nrm[k];
                    one.pos[k] = new Vector3((float)(p.x * c + p.z * sn) + o.x, p.y + o.y, (float)(-p.x * sn + p.z * c) - o.z);
                    one.nrm[k] = new Vector3((float)(n.x * c + n.z * sn), n.y, (float)(-n.x * sn + n.z * c));
                }
                all.Add(one);
            }
            var m = Geo.Merge(all).ToMesh("slow signs");
            mesh.Clear();
            mesh.indexFormat = m.indexFormat;
            mesh.SetVertices(m.vertices); mesh.SetNormals(m.normals); mesh.SetUVs(0, m.uv); mesh.SetTriangles(m.triangles, 0);
            mesh.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(m);
        }
    }
}
