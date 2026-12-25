using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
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
    /// Drawn as one mesh in the built surfaces' material (<see cref="BridgeKit"/>): one draw call for every bridge, where TS
    /// had three meshes per bridge. The mesh is made again when a bridge is added.
    /// </summary>
    public sealed class Bridges : MonoBehaviour
    {
        const double MIN_SAG = 4, MAX_SPAN = 120, SCAN_R = 600, DIP_REACH = 40, DIP_STEEP = 0.12;

        sealed class Candidate { public double[] a, b; public double hw, cx, cy, steep; public bool road; }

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
        readonly BuiltMesh built = new BuiltMesh();
        MeshFilter filter;
        double acc;
        bool dirty;

        /// <summary>an sRGB hex colour as the linear vertex colour three.js makes of it</summary>
        internal static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f).linear;

        /// <summary>the tagged bridges now, the dips and (with `guess`) chords queued for when their fine tiles are in</summary>
        public void Init(PackReader pack, bool guess = false)
        {
            this.pack = pack;
            var go = new GameObject("bridges", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            filter = go.GetComponent<MeshFilter>();
            go.GetComponent<MeshRenderer>().sharedMaterial = BuiltLook.Material;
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
                    if (!double.IsNaN(a[2]) && !double.IsNaN(b[2])) AddBridge(a, b, w.hw, !w.run);
                    continue;
                }
                if (w.run) AddDips(w.pts, w.hw);
                if (!guess) continue;
                for (int i = 0; i + 1 < w.pts.Length; i++)
                {
                    double[] a = w.pts[i], b = w.pts[i + 1];
                    double l = Geom2D.Length(b[0] - a[0], b[1] - a[1]);
                    if (l < 6 || l > MAX_SPAN) continue;
                    pending.Add(new Candidate { a = a, b = b, hw = w.hw, cx = (a[0] + b[0]) / 2, cy = (a[1] + b[1]) / 2, steep = 0.06, road = !w.run });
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
                if (maxSag >= MIN_SAG && maxSag >= c.steep * l && gap >= 0.25 * n) AddBridge(c.a, c.b, c.hw, c.road);
            }
        }

        static string SpanKey(double a, double b, double c, double d) =>
            $"{Math.Floor(a + 0.5)},{Math.Floor(b + 0.5)},{Math.Floor(c + 0.5)},{Math.Floor(d + 0.5)}";

        void AddBridge(double[] a, double[] b, double hw, bool road)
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
            Build(d, road);
        }

        void Build(Deck d, bool road)
        {
            double dx = d.bx - d.ax, dy = d.by - d.ay, dz = d.bz - d.az;
            double lh = Geom2D.Length(dx, dy);
            if (!BridgeKit.Add(built, d, road)) return; // no direction, so no railings either
            dirty = true;
            // railings stop the rider (5 m pieces so each wall's z band follows the deck slope)
            double lx = -dy / lh, ly = dx / lh;
            int n = Math.Max(1, (int)Math.Ceiling(lh / 5));
            for (int side = -1; side <= 1; side += 2)
            {
                double ox = lx * side * (d.hw - BridgeKit.RailIn), oy = ly * side * (d.hw - BridgeKit.RailIn);
                for (int i = 0; i < n; i++)
                {
                    double t0 = (double)i / n, t1 = (double)(i + 1) / n;
                    double z0 = d.az + dz * t0, z1 = d.az + dz * t1;
                    var w = new[] { d.ax + dx * t0 + ox, d.ay + dy * t0 + oy, d.ax + dx * t1 + ox, d.ay + dy * t1 + oy, Math.Min(z0, z1) - 0.3, Math.Max(z0, z1) + BridgeKit.RailHigh };
                    Walls.Add(w);
                    feed?.Wall(w[0], w[1], w[2], w[3], w[4], w[5]);
                }
            }
        }

        void Flush()
        {
            if (!dirty) return;
            dirty = false;
            Free();
            Mesh = BuiltLook.ToMesh(built, "bridges");
            filter.sharedMesh = Mesh;
        }

        void OnDestroy() => Free();

        void Free()
        {
            if (Application.isPlaying) Destroy(Mesh); else DestroyImmediate(Mesh);
        }
    }
}
