using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>
    /// FEAT-443 (U-54): TS Bridges.ts in Unity. The terrain is bare-earth lidar with no bridges, so a run or road over a
    /// gully would drop into it. Ways tagged bridge=* become decks at once; ski runs whose node sits in a creek bed
    /// (banks 4 m higher within 40 m each side, a gully-shaped sag between) get a rim-to-rim deck once the fine tiles
    /// under them are in (BUG-013, BUG-022); `guess` adds TS's `?bridgeguess` segment chords. Each deck goes into
    /// <see cref="Decks"/> (the rider's ground over it, through <see cref="DeckGround"/>) and its railings into the
    /// collider as walls, 5 m pieces whose z band follows the slope.
    ///
    /// Drawn as one mesh with vertex colours (snow deck, steel girders, wooden railings): one draw call for every bridge,
    /// where TS had three meshes per bridge. The mesh is rebuilt when a bridge is added.
    /// </summary>
    public sealed class Bridges : MonoBehaviour
    {
        const double MIN_SAG = 4, MAX_SPAN = 120, SCAN_R = 600, RAIL_H = 1.1, DIP_REACH = 40, DIP_STEEP = 0.12;
        // TS MeshStandardMaterial colours (sRGB hex), as linear vertex colours
        static readonly Color DeckCol = Hex(0xf2f5f8), WoodCol = Hex(0x5a4636), SteelCol = Hex(0x3d4248);

        sealed class Candidate { public double[] a, b; public double hw, cx, cy, steep; }

        [Tooltip("Roads.shader (a reference keeps it in a player build); empty: found by name")]
        public Shader shader;
        [Tooltip("The transform whose position picks the dips to test; empty: the main camera")]
        public Transform focus;

        public readonly BridgeDecks Decks = new BridgeDecks();
        /// <summary>the railing walls given to the collider, five numbers each (x1, y1, x2, y2 and the z band's base, top)</summary>
        public readonly List<double[]> Walls = new List<double[]>();
        public int Count => Decks.all.Count;
        public Mesh Mesh { get; private set; }

        /// <summary>the collider the railings go into (set before Init); none: drawn only</summary>
        public ColliderFeed feed;

        PackReader pack;
        readonly List<Candidate> pending = new List<Candidate>();
        readonly HashSet<string> seen = new HashSet<string>();
        readonly List<Vector3> verts = new List<Vector3>(), nors = new List<Vector3>();
        readonly List<Color> cols = new List<Color>();
        readonly List<int> tris = new List<int>();
        double acc;
        bool dirty;

        /// <summary>an sRGB hex colour as the linear vertex colour three.js makes of it</summary>
        internal static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f).linear;

        /// <summary>the tagged bridges now, the dips and (with `guess`) chords queued for when their fine tiles are in</summary>
        public void Init(PackReader pack, bool guess = false)
        {
            this.pack = pack;
            var material = new Material(shader != null ? shader : Shader.Find(Roads.ShaderName)) { name = "Bridges" };
            material.SetFloat("_Cull", (float)CullMode.Back);
            material.SetFloat("_OffsetFactor", 0);
            material.SetFloat("_OffsetUnits", 0);
            Mesh = new Mesh { name = "bridges", indexFormat = IndexFormat.UInt32 };
            var go = new GameObject("bridges", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = Mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            transform.position = Drape.Anchor;

            var ways = new List<(double[][] pts, double hw, bool bridge, bool run)>();
            foreach (var r in pack.Features.Runs) if (!r.Area && r.Points.Length >= 2) ways.Add((Xyz(r.Points), 3, r.Bridge, true));
            foreach (var r in pack.Features.Roads) if (r.Points.Length >= 2) ways.Add((Xyz(r.Points), Math.Max(2.5, r.Width / 2 + 0.5), r.Bridge, false));
            foreach (var w in ways)
            {
                if (w.bridge)
                {
                    // tagged bridge: one straight deck between the abutments (inner nodes may sit over the gap)
                    double[] a = w.pts[0], b = w.pts[w.pts.Length - 1];
                    if (!double.IsNaN(a[2]) && !double.IsNaN(b[2])) AddBridge(a, b, w.hw);
                    continue;
                }
                if (w.run) AddDips(w.pts, w.hw);
                if (!guess) continue;
                for (int i = 0; i + 1 < w.pts.Length; i++)
                {
                    double[] a = w.pts[i], b = w.pts[i + 1];
                    double l = Geom2D.Length(b[0] - a[0], b[1] - a[1]);
                    if (l < 6 || l > MAX_SPAN) continue;
                    pending.Add(new Candidate { a = a, b = b, hw = w.hw, cx = (a[0] + b[0]) / 2, cy = (a[1] + b[1]) / 2, steep = 0.06 });
                }
            }
            Flush();
        }

        /// <summary>points as [x, y, z], a missing z NaN (as TS's undefined): no dip, chord or deck is made from it</summary>
        static double[][] Xyz(double[][] pts) =>
            Array.TrueForAll(pts, p => p.Length > 2) ? pts : Array.ConvertAll(pts, p => p.Length > 2 ? p : new[] { p[0], p[1], double.NaN });

        /// <summary>
        /// Dip vertices (local lows with a node 4 m higher within DIP_REACH on both sides) queue their rim-to-rim chord for
        /// the same terrain test as a segment.
        /// </summary>
        void AddDips(double[][] pts, double hw)
        {
            int Rim(int k, int dir)
            {
                double dist = 0;
                for (int i = k + dir; i >= 0 && i < pts.Length; i += dir)
                {
                    dist += Geom2D.Length(pts[i][0] - pts[i - dir][0], pts[i][1] - pts[i - dir][1]);
                    if (dist > DIP_REACH) break;
                    if (pts[i][2] - pts[k][2] >= MIN_SAG) return i;
                }
                return -1;
            }
            for (int k = 1; k + 1 < pts.Length; k++)
            {
                if (!(pts[k][2] <= pts[k - 1][2] && pts[k][2] < pts[k + 1][2])) continue;
                int i = Rim(k, -1), j = Rim(k, 1);
                if (i < 0 || j < 0) continue;
                double[] a = pts[i], b = pts[j];
                double l = Geom2D.Length(b[0] - a[0], b[1] - a[1]);
                if (l < 6 || l > 2 * DIP_REACH) continue;
                pending.Add(new Candidate { a = a, b = b, hw = hw, cx = (a[0] + b[0]) / 2, cy = (a[1] + b[1]) / 2, steep = DIP_STEEP });
            }
        }

        void Update()
        {
            using var mark = FrameMarks.Of("bridges");
            var f = focus != null ? focus : Camera.main != null ? Camera.main.transform : null;
            if (pack == null || f == null) return;
            transform.position = Drape.Anchor;
            var (x, y, _) = World.WorldFrame.ToPack(f.position);
            Maintain(Time.deltaTime, x, y);
        }

        /// <summary>every half second: test the queued spans within 600 m of (rx, ry) whose fine terrain is in</summary>
        public void Maintain(double dt, double rx, double ry)
        {
            acc += dt;
            if (acc < 0.5 || pending.Count == 0) return;
            acc = 0;
            var fine = pack.Fine;
            if (fine == null) return;
            // rim-to-rim dip spans first: where one fits, a plain segment ending on the gully node is a ramp into it
            Evaluate(fine, rx, ry, true);
            Evaluate(fine, rx, ry, false);
            Flush();
        }

        void Evaluate(HeightSet fine, double rx, double ry, bool dips)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var c = pending[i];
                if ((c.steep == DIP_STEEP) != dips) continue;
                if (Geom2D.Length(c.cx - rx, c.cy - ry) > SCAN_R) continue;
                double l = Geom2D.Length(c.b[0] - c.a[0], c.b[1] - c.a[1]);
                int n = (int)Math.Ceiling(l);
                double maxSag = 0; int gap = 0; bool loaded = true;
                for (int k = 0; k <= n; k++)
                {
                    double t = (double)k / n, x = c.a[0] + (c.b[0] - c.a[0]) * t, y = c.a[1] + (c.b[1] - c.a[1]) * t;
                    double h = fine.Contains(x, y) ? fine.Sample(x, y) : double.NaN;
                    if (double.IsNaN(h)) { loaded = false; break; }
                    double sag = c.a[2] + (c.b[2] - c.a[2]) * t - h;
                    if (sag > maxSag) maxSag = sag;
                    if (sag > 1.5) gap++;
                }
                if (!loaded) continue;
                pending.RemoveAt(i);
                // a real gap: deep, and a good part of the segment hangs over it (not a long gentle dip)
                if (maxSag >= MIN_SAG && maxSag >= c.steep * l && gap >= 0.25 * n) AddBridge(c.a, c.b, c.hw);
            }
        }

        static string SpanKey(double a, double b, double c, double d) =>
            $"{Math.Floor(a + 0.5)},{Math.Floor(b + 0.5)},{Math.Floor(c + 0.5)},{Math.Floor(d + 0.5)}";

        void AddBridge(double[] a, double[] b, double hw)
        {
            string key = SpanKey(a[0], a[1], b[0], b[1]), rev = SpanKey(b[0], b[1], a[0], a[1]);
            if (seen.Contains(key) || seen.Contains(rev)) return;
            seen.Add(key);
            // one deck per crossing: skip a span that lands on a deck already built (run and road copies, dip vs segment)
            foreach (double t in new[] { 0.25, 0.5, 0.75 })
                if (Decks.Height(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t) > double.NegativeInfinity) return;
            const double lift = 0.15; // snow on the deck
            var d = new Deck { ax = a[0], ay = a[1], az = a[2] + lift, bx = b[0], by = b[1], bz = b[2] + lift, hw = hw };
            Decks.Add(d);
            Build(d);
        }

        void Build(Deck d)
        {
            double dx = d.bx - d.ax, dy = d.by - d.ay, dz = d.bz - d.az;
            double lh = Geom2D.Length(dx, dy), l3 = Geom2D.Length(lh, dz);
            // the span's frame in pack metres: u along the deck, s across it (TS local +z), v its up
            var mid = new Vector3d((d.ax + d.bx) / 2, (d.ay + d.by) / 2, (d.az + d.bz) / 2);
            var u = new Vector3d(dx / l3, dy / l3, dz / l3);
            var s = new Vector3d(dy / lh, -dx / lh, 0);
            var v = new Vector3d(-dx * dz / (lh * l3), -dy * dz / (lh * l3), lh / l3);
            void Piece(double w, double h, double depth, double x, double y, double z, Color col) => Box(mid, u, v, s, w, h, depth, x, y, z, col);
            // snow-covered deck and steel girders underneath, a little longer than the span to bite into the banks
            double len = l3 + 4;
            Piece(len, 0.3, d.hw * 2, 0, -0.15, 0, DeckCol);
            Piece(len, 1.2, 0.4, 0, -0.9, d.hw - 0.6, SteelCol);
            Piece(len, 1.2, 0.4, 0, -0.9, -(d.hw - 0.6), SteelCol);
            // wooden railings: posts every 2.5 m and a top rail on each side
            for (int side = -1; side <= 1; side += 2)
            {
                double z = side * (d.hw - 0.1);
                Piece(l3, 0.12, 0.12, 0, RAIL_H, z, WoodCol);
                Piece(l3, 0.1, 0.08, 0, RAIL_H * 0.5, z, WoodCol);
                for (double p = -l3 / 2; p <= l3 / 2 + 0.01; p += 2.5) Piece(0.14, RAIL_H, 0.14, p, RAIL_H / 2, z, WoodCol);
            }
            dirty = true;
            // railings stop the rider (5 m pieces so each wall's z band follows the deck slope)
            double lx = -dy / lh, ly = dx / lh;
            int n = Math.Max(1, (int)Math.Ceiling(lh / 5));
            for (int side = -1; side <= 1; side += 2)
            {
                double ox = lx * side * (d.hw - 0.1), oy = ly * side * (d.hw - 0.1);
                for (int i = 0; i < n; i++)
                {
                    double t0 = (double)i / n, t1 = (double)(i + 1) / n;
                    double z0 = d.az + dz * t0, z1 = d.az + dz * t1;
                    var w = new[] { d.ax + dx * t0 + ox, d.ay + dy * t0 + oy, d.ax + dx * t1 + ox, d.ay + dy * t1 + oy, Math.Min(z0, z1) - 0.3, Math.Max(z0, z1) + RAIL_H };
                    Walls.Add(w);
                    feed?.Wall(w[0], w[1], w[2], w[3], w[4], w[5]);
                }
            }
        }

        struct Vector3d
        {
            public double x, y, z;
            public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        }

        static readonly int[][] Faces = { new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 } };

        /// <summary>a box of size (w along, h up, depth across) centred at local (x, y, z) in the span's frame</summary>
        void Box(Vector3d o, Vector3d u, Vector3d v, Vector3d s, double w, double h, double depth, double x, double y, double z, Color col)
        {
            var c = new Vector3[8];
            for (int k = 0; k < 8; k++)
            {
                double a = x + ((k & 1) != 0 ? w : -w) / 2, b = y + ((k & 2) != 0 ? h : -h) / 2, e = z + ((k & 4) != 0 ? depth : -depth) / 2;
                // pack metres to mesh space (x east, y up, z north), as Drape's
                c[k] = new Vector3((float)(o.x + u.x * a + v.x * b + s.x * e), (float)(o.z + u.z * a + v.z * b + s.z * e), (float)(o.y + u.y * a + v.y * b + s.y * e));
            }
            var centre = (c[0] + c[7]) / 2;
            foreach (var f in Faces)
            {
                Vector3 p0 = c[f[0]], p1 = c[f[1]], p2 = c[f[2]], p3 = c[f[3]];
                var nor = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                bool flip = Vector3.Dot(nor, (p0 + p2) / 2 - centre) < 0; // outward, and clockwise seen from outside
                if (flip) { nor = -nor; (p1, p3) = (p3, p1); }
                int i0 = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                for (int k = 0; k < 4; k++) { nors.Add(nor); cols.Add(col); }
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3);
            }
        }

        void Flush()
        {
            if (!dirty) return;
            dirty = false;
            Mesh.Clear();
            Mesh.SetVertices(verts);
            Mesh.SetNormals(nors);
            Mesh.SetColors(cols);
            Mesh.SetTriangles(tris, 0);
            Mesh.RecalculateBounds();
        }
    }
}
