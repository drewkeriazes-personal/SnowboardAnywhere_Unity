using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>one SLOW sign site (TS world/slowSignSites.ts SlowSignSite), pack metres</summary>
    public sealed class SlowSignSite
    {
        /// <summary>the point on the run's line the sign stands beside</summary>
        public double cx, cy, cz;
        /// <summary>the direction riders travel there, radians clockwise from north (downhill along the run)</summary>
        public double heading;
        /// <summary>unit vector across the run toward the sign's side, and the first-guess distance from the line (m)</summary>
        public double sx, sy, offset;
        public int run;
        public string name, difficulty;
        /// <summary>"merge" or "base"</summary>
        public string reason;
        /// <summary>metres from the top of the named run's chain to the sign, and the chain's whole length</summary>
        public double along, length;

        internal SlowSignSite Side(double s)
        {
            var c = (SlowSignSite)MemberwiseClone();
            c.sx *= s; c.sy *= s;
            return c;
        }
    }

    /// <summary>
    /// U-55: FEAT-306's SLOW sign sites, a line for line port of TS world/slowSignSites.ts (pure: runs and lifts only).
    /// A site is the bottom end of a green or blue run that merges into another run or comes near a lift's bottom, set a
    /// little uphill and off to the side; a hash of the run's id (U-20's Hash.fnv01) keeps a share, SPACING apart.
    /// Distances use DetMath: the sites are seeded placement and PeoplePlan clears people from them, so they stay TS's.
    /// TS read every run; here only those people snowboard count, as a row's own run and as one it merges into.
    /// </summary>
    public static class SlowSignSites
    {
        public static readonly string[] SLOW_DIFFICULTIES = { "novice", "easy", "intermediate" };
        const double JOIN = 25, MERGE_R = 20, BASE_R = 150;
        const double UP_SHARE = 0.12, UP_MIN = 15, UP_MAX = 40;
        public const double LOWER_SHARE = 0.25;
        const double MIN_LENGTH = 80;
        const double PAIR = 0.35, SPACING = 150;
        public const double OFFSET = 12;
        public const double LIFT_LINE_CLEAR = 15;
        const double CHAIR_BOTTOM_CLEAR = 45, STATION_CLEAR = 20;
        static readonly double MAX_GRADE = Math.Tan(22 * Math.PI / 180);

        static double Keep(string reason) => reason == "base" ? 0.5 : 0.25;

        static double LineDist(double px, double py, double[][] pts)
        {
            double d = double.PositiveInfinity;
            for (int i = 1; i < pts.Length; i++)
                d = Math.Min(d, Geom2D.SegDist(px, py, pts[i - 1][0], pts[i - 1][1], pts[i][0], pts[i][1]));
            return d;
        }

        static double PolyLength(double[][] pts)
        {
            double s = 0;
            for (int i = 1; i < pts.Length; i++) s += DetMath.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]);
            return s;
        }

        static bool Inside(double px, double py, double[][] poly)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                double xi = poly[i][0], yi = poly[i][1], xj = poly[j][0], yj = poly[j][1];
                if ((yi > py) != (yj > py) && px < (xj - xi) * (py - yi) / (yj - yi) + xi) c = !c;
            }
            return c;
        }

        sealed class LiftEnd { public double[][] line; public LineBox box; public double[] bottom; public bool chair; }

        static List<LiftEnd> LiftEnds(Features f) => f.Lifts.Where(l => l.Stations != null && l.Stations.Length >= 2).Select(l =>
        {
            var s = l.Stations;
            double[] a = s[0], b = s[s.Length - 1];
            return new LiftEnd { line = s, box = new LineBox(s), bottom = a[2] <= b[2] ? a : b, chair = l.Type != null && l.Type.Contains("chair") };
        }).ToList();

        /// <summary>where a sign may stand: clear of lift lines, chair mazes, stations and building footprints</summary>
        public static Func<double, double, bool> SignClear(Features f)
        {
            var lifts = LiftClear(f, LIFT_LINE_CLEAR);
            var footprints = f.Buildings.Where(b => b.Points != null && b.Points.Length >= 3).Select(b => b.Points).ToList();
            return (x, y) => lifts(x, y) && footprints.All(p => !Inside(x, y, p));
        }

        /// <summary>clear of lift lines (by `line` m), chair mazes and stations</summary>
        public static Func<double, double, bool> LiftClear(Features f, double line)
        {
            var lifts = LiftEnds(f);
            double reach = Math.Max(line, Math.Max(CHAIR_BOTTOM_CLEAR, STATION_CLEAR));
            return (x, y) =>
                lifts.All(l => !l.box.Near(x, y, reach) || LineDist(x, y, l.line) >= line
                    && DetMath.hypot(l.bottom[0] - x, l.bottom[1] - y) >= (l.chair ? CHAIR_BOTTOM_CLEAR : STATION_CLEAR)
                    && l.line.All(s => DetMath.hypot(s[0] - x, s[1] - y) >= STATION_CLEAR));
        }

        sealed class Way { public int i; public string key; public double[][] pts; public double len; public double[] top, bot; }

        sealed class Cand { public SlowSignSite site; public double h; public bool pair; }

        /// <summary>the SLOW sign sites for a pack: deterministic, the same list on every load; `slug` seeds the hash</summary>
        public static List<SlowSignSite> Sites(Features f, string slug)
        {
            var live = new List<Way>();
            for (int i = 0; i < f.Runs.Count; i++)
            {
                var r = f.Runs[i];
                if (!r.Ridden || r.Area || r.Points == null || r.Points.Length < 2) continue;
                var pts = r.Points.Select(p => new[] { p[0], p[1], p.Length > 2 ? p[2] : 0 }).ToArray();
                if (pts[0][2] < pts[pts.Length - 1][2]) Array.Reverse(pts);
                live.Add(new Way { i = i, key = r.Name ?? $"#{i}", pts = pts, len = PolyLength(pts), top = pts[0], bot = pts[pts.Length - 1] });
            }
            var byKey = new Dictionary<string, List<Way>>();
            foreach (var w in live) { if (!byKey.TryGetValue(w.key, out var a)) byKey[w.key] = a = new List<Way>(); a.Add(w); }
            bool Near(double[] a, double[] b) => DetMath.hypot(a[0] - b[0], a[1] - b[1]) < JOIN;
            var lifts = LiftEnds(f);

            var cands = new List<Cand>();
            foreach (var w in live)
            {
                var r = f.Runs[w.i];
                if (Array.IndexOf(SLOW_DIFFICULTIES, r.Difficulty) < 0) continue;
                var kin = byKey[w.key];
                if (kin.Any(o => o != w && Near(o.top, w.bot))) continue;
                double length = w.len;
                var head = w;
                var used = new HashSet<Way> { w };
                for (;;)
                {
                    var upw = kin.FirstOrDefault(o => !used.Contains(o) && Near(o.bot, head.top));
                    if (upw == null) break;
                    used.Add(upw); length += upw.len; head = upw;
                }
                if (length < MIN_LENGTH) continue;
                double bx = w.bot[0], by = w.bot[1];
                bool isBase = lifts.Any(l => DetMath.hypot(l.bottom[0] - bx, l.bottom[1] - by) < BASE_R);
                bool merge = live.Any(o => o.key != w.key && LineDist(bx, by, o.pts) < MERGE_R);
                if (!isBase && !merge) continue;
                string reason = isBase ? "base" : "merge";
                string id = $"{slug}:{r.OsmId ?? $"{w.key}:{w.i}"}";
                double h = Hash.fnv01(id);
                if (h >= Keep(reason)) continue;
                double up = Math.Min(Math.Min(UP_MAX, Math.Max(UP_MIN, UP_SHARE * length)), w.len * 0.9);
                if (up < UP_MIN * 0.6 || up > LOWER_SHARE * length) continue;
                int k = w.pts.Length - 1;
                double left = up;
                while (k > 0)
                {
                    double[] pa = w.pts[k - 1], pb = w.pts[k];
                    double sg = DetMath.hypot(pb[0] - pa[0], pb[1] - pa[1]);
                    if (sg >= left) break;
                    left -= sg; k--;
                }
                if (k == 0) continue;
                double[] a0 = w.pts[k - 1], b0 = w.pts[k];
                double seg = Math.Max(1e-6, DetMath.hypot(b0[0] - a0[0], b0[1] - a0[1]));
                double t = 1 - left / seg;
                double cx = a0[0] + (b0[0] - a0[0]) * t, cy = a0[1] + (b0[1] - a0[1]) * t, cz = a0[2] + (b0[2] - a0[2]) * t;
                {
                    double[] back = w.pts[Math.Max(0, k - 2)], fwd = w.pts[Math.Min(w.pts.Length - 1, k + 1)];
                    double run = DetMath.hypot(fwd[0] - back[0], fwd[1] - back[1]);
                    if (run > 1 && (back[2] - fwd[2]) / run > MAX_GRADE) continue;
                }
                double dx = (b0[0] - a0[0]) / seg, dy = (b0[1] - a0[1]) / seg;
                double side = Hash.fnv01(id + ":side") < 0.5 ? -1 : 1;
                double rx = dy, ry = -dx;
                cands.Add(new Cand
                {
                    site = new SlowSignSite
                    {
                        cx = cx, cy = cy, cz = cz, heading = Math.Atan2(dx, dy), sx = rx * side, sy = ry * side, offset = OFFSET, run = w.i,
                        name = r.Name, difficulty = r.Difficulty, reason = reason, along = length - up, length = length,
                    },
                    h = h, pair = reason == "base" && Hash.fnv01(id + ":pair") < PAIR,
                });
            }

            var clear = SignClear(f);
            // sparse: lowest hash first (a stable sort, as Array.prototype.sort), each SPACING from the ones kept
            var outList = new List<SlowSignSite>();
            foreach (var c in cands.OrderBy(c => c.h))
            {
                var s0 = c.site;
                if (outList.Any(o => DetMath.hypot(o.cx - s0.cx, o.cy - s0.cy) < SPACING)) continue;
                foreach (double sd in c.pair ? new[] { 1.0, -1.0 } : new[] { 1.0 })
                {
                    var s = s0.Side(sd);
                    if (clear(s.cx + s.sx * s.offset, s.cy + s.sy * s.offset)) outList.Add(s);
                }
            }
            return outList;
        }
    }
}
