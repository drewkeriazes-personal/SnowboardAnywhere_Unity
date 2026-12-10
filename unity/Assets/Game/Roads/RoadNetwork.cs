using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>
    /// FEAT-443 (U-54): the road ribbons of TS Roads.ts (FEAT-013), before draping. Each way is densified to a point every
    /// 12 m or so and widened to a flat ribbon of two vertices per point; a vertex keeps its pack x, y, the way's own z
    /// (the height when no terrain answers) and its colour, and <see cref="Drape"/> puts it on the drawn terrain.
    ///
    /// On the mountain (within 40 m of a run, or 60 m above the lowest run point, BUG-014 and BUG-026) every road is a
    /// snow-covered catwalk drawn as packed snow, and only with the "Roads and trails on snow" setting (BUG-042, off by
    /// default); summer-only trails are never drawn there. Town roads always draw, asphalt by kind.
    /// </summary>
    public sealed class RoadNetwork
    {
        const double SNOW_R = 40, SNOW_ABOVE_BASE = 60, CELL = 20;
        /// <summary>m above the ground</summary>
        public const double LIFT = 0.25;
        static readonly Color SNOW = new Color(0.9f, 0.92f, 0.96f);
        static readonly HashSet<string> SUMMER = new HashSet<string> { "path", "footway", "cycleway", "steps", "bridleway", "track" };

        struct Kind
        {
            public double width; public Color color; public bool minor;
            public Kind(double w, float r, float g, float b, bool minor) { width = w; color = new Color(r, g, b); this.minor = minor; }
        }

        static readonly Dictionary<string, Kind> KINDS = new Dictionary<string, Kind>
        {
            ["motorway"] = new Kind(22, 0.22f, 0.22f, 0.24f, false),
            ["motorway_link"] = new Kind(9, 0.22f, 0.22f, 0.24f, false),
            ["primary"] = new Kind(10, 0.26f, 0.26f, 0.28f, false),
            ["secondary"] = new Kind(8, 0.3f, 0.3f, 0.32f, false),
            ["tertiary"] = new Kind(7, 0.32f, 0.32f, 0.34f, false),
            ["tertiary_link"] = new Kind(6, 0.32f, 0.32f, 0.34f, false),
            ["residential"] = new Kind(6, 0.42f, 0.42f, 0.45f, false),
            ["unclassified"] = new Kind(5, 0.42f, 0.42f, 0.45f, false),
            ["service"] = new Kind(4, 0.5f, 0.5f, 0.53f, true),
            ["pedestrian"] = new Kind(5, 0.62f, 0.6f, 0.6f, true),
            ["track"] = new Kind(3, 0.86f, 0.88f, 0.92f, true),
            ["path"] = new Kind(1.5, 0.84f, 0.86f, 0.9f, true),
            ["cycleway"] = new Kind(2, 0.84f, 0.86f, 0.9f, true),
            ["footway"] = new Kind(1.5, 0.84f, 0.86f, 0.9f, true),
            ["steps"] = new Kind(1.5, 0.7f, 0.7f, 0.72f, true),
        };

        /// <summary>TS splits the network by `!KINDS[kind]?.minor`: a kind it does not list goes with the major roads</summary>
        public static bool IsMinor(string kind) => kind != null && KINDS.TryGetValue(kind, out var k) && k.minor;

        /// <summary>the ribbon vertices (two per densified point, left then right) and their triangles</summary>
        public sealed class Ribbons
        {
            public readonly List<double> x = new List<double>(), y = new List<double>(), z = new List<double>();
            public readonly List<Color> color = new List<Color>();
            public readonly List<int> index = new List<int>();
            public int Count => x.Count;
        }

        readonly HashSet<long> onMountain = new HashSet<long>();
        readonly double snowLine = double.PositiveInfinity;

        static long Cell(double x, double y) => ((long)Math.Floor(x / CELL) << 32) ^ (uint)(int)Math.Floor(y / CELL);

        /// <summary>the cells of the run network (with a SNOW_R halo) and the snow line, from every run</summary>
        public RoadNetwork(Features features)
        {
            int r = (int)Math.Ceiling(SNOW_R / CELL);
            foreach (var run in features.Runs)
            {
                var pts = run.Points;
                foreach (var p in pts) if (p.Length > 2 && p[2] + SNOW_ABOVE_BASE < snowLine) snowLine = p[2] + SNOW_ABOVE_BASE;
                for (int i = 0; i < pts.Length; i++)
                {
                    double[] a = pts[i], b = pts[Math.Min(pts.Length - 1, i + 1)];
                    int n = Math.Max(1, (int)Math.Ceiling(Geom2D.Length(b[0] - a[0], b[1] - a[1]) / CELL));
                    for (int k = 0; k <= n; k++)
                    {
                        long cx = (long)Math.Floor((a[0] + (b[0] - a[0]) * k / n) / CELL), cy = (long)Math.Floor((a[1] + (b[1] - a[1]) * k / n) / CELL);
                        for (long j = -r; j <= r; j++)
                            for (long ii = -r; ii <= r; ii++) onMountain.Add(((cx + ii) << 32) ^ (uint)(int)(cy + j));
                    }
                }
            }
        }

        /// <summary>the ribbons of `roads` (TS Roads.build with its kind filter applied by the caller)</summary>
        public Ribbons Build(IEnumerable<RoadFeature> roads, bool onSnow)
        {
            var o = new Ribbons();
            foreach (var r in roads) Ribbon(r, onSnow, o);
            return o;
        }

        void Ribbon(RoadFeature r, bool onSnow, Ribbons o)
        {
            // an unknown kind: the road's own width, or 4 m when it has none (0 or NaN)
            double width = r.Width != 0 && !double.IsNaN(r.Width) ? r.Width : 4;
            var spec = r.Kind != null && KINDS.TryGetValue(r.Kind, out var k) ? k : new Kind(width, 0.5f, 0.5f, 0.53f, true);
            double w = (r.Width > 0 ? Math.Max(r.Width, spec.width * 0.6) : spec.width) / 2;
            // densify long segments so the ribbon follows the terrain
            var pts = new List<double[]>();
            for (int i = 0; i < r.Points.Length; i++)
            {
                var p = r.Points[i];
                if (i > 0)
                {
                    var q = r.Points[i - 1];
                    double d = Geom2D.Length(p[0] - q[0], p[1] - q[1]);
                    int n = Math.Min(40, (int)Math.Floor(d / 12));
                    for (int s = 1; s < n; s++)
                    {
                        double t = (double)s / n;
                        pts.Add(new[] { q[0] + (p[0] - q[0]) * t, q[1] + (p[1] - q[1]) * t, Z(q) + (Z(p) - Z(q)) * t });
                    }
                }
                pts.Add(new[] { p[0], p[1], Z(p) });
            }
            if (pts.Count < 2) return;
            int baseIdx = o.Count;
            // slight colour variation per road so long highways are not one flat tone
            float v = (float)(0.9 + 0.2 * ((Math.Abs(Math.Sin(pts[0][0] * 0.013 + pts[0][1] * 0.007)) * 10) % 1));
            bool summer = r.Kind != null && SUMMER.Contains(r.Kind), keptPrev = false;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                // on the mountain: near a run (BUG-014), or well above the base area (BUG-026: Belle's Camp's cat track)
                bool snow = onMountain.Contains(Cell(p[0], p[1])) || p[2] > snowLine;
                Color c = snow ? SNOW : spec.color * v;
                c.a = 1;
                bool kept = !snow || (onSnow && !summer); // on the mountain: only with the setting, never summer trails
                double[] a = pts[Math.Max(0, i - 1)], b = pts[Math.Min(pts.Count - 1, i + 1)];
                double dx = b[0] - a[0], dy = b[1] - a[1];
                double len = Geom2D.Length(dx, dy), dl = len > 0 ? len : 1; dx /= dl; dy /= dl;
                double lx = -dy, ly = dx;
                for (int side = -1; side <= 1; side += 2)
                {
                    o.x.Add(p[0] + lx * w * side); o.y.Add(p[1] + ly * w * side); o.z.Add(p[2]);
                    o.color.Add(c);
                }
                bool both = kept && keptPrev;
                keptPrev = kept;
                if (i > 0 && both)
                {
                    int q = baseIdx + (i - 1) * 2, n = baseIdx + i * 2;
                    // skip the quad across a long jump (disconnected pieces in the same way)
                    if (Geom2D.Length(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]) > 200) continue;
                    o.index.Add(q); o.index.Add(n); o.index.Add(q + 1);
                    o.index.Add(q + 1); o.index.Add(n); o.index.Add(n + 1);
                }
            }
        }

        static double Z(double[] p) => p.Length > 2 ? p[2] : double.NaN;
    }
}
