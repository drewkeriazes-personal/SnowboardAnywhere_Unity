using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// FEAT-306: where the SLOW signs go (TS world/slowSignSites.ts, a direct port), from the pack's runs, lifts and
    /// buildings alone: the bottom end of a green or blue run that merges into another run or comes into a lift's base,
    /// a little uphill of that end, off to one side; a hash of the run's id keeps a share, and sites keep SPACING apart.
    /// The people plan keeps clear of them; the signs themselves are their render port's (it can take this list).
    /// </summary>
    public static class SlowSignSites
    {
        public sealed class Site
        {
            /// <summary>the point on the run's line the sign stands beside, and the direction riders travel there (rad from north)</summary>
            public double cx, cy, cz, heading;
            /// <summary>unit vector across the run toward the sign's side, and the first-guess distance from the line (m)</summary>
            public double sx, sy, offset;
            public int run;
            public string name, difficulty, reason;
            public double along, length;
            internal double h;
            internal bool pair;
            internal Site Copy() => (Site)MemberwiseClone();
        }

        static readonly string[] SLOW_DIFFICULTIES = { "novice", "easy", "intermediate" };
        const double JOIN = 25, MERGE_R = 20, BASE_R = 150, UP_SHARE = 0.12, UP_MIN = 15, UP_MAX = 40, LOWER_SHARE = 0.25, MIN_LENGTH = 80;
        const double PAIR = 0.35, SPACING = 150, OFFSET = 12, LIFT_LINE_CLEAR = 15, CHAIR_BOTTOM_CLEAR = 45, STATION_CLEAR = 20;
        static readonly double MAX_GRADE = Math.Tan(22 * Math.PI / 180);

        sealed class Way { public int i; public string key; public List<double[]> pts; public double len; public double[] top, bot; }

        static double SegDist(double px, double py, double ax, double ay, double bx, double by)
        {
            double ex = bx - ax, ey = by - ay, l2 = ex * ex + ey * ey;
            double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * ex + (py - ay) * ey) / l2)) : 0;
            return Js.hypot(px - ax - ex * t, py - ay - ey * t);
        }

        static double LineDist(double px, double py, IList<double[]> pts)
        {
            double d = double.PositiveInfinity;
            for (int i = 1; i < pts.Count; i++) d = Math.Min(d, SegDist(px, py, pts[i - 1][0], pts[i - 1][1], pts[i][0], pts[i][1]));
            return d;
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

        static List<(double[][] line, double[] bottom, bool chair)> LiftEnds(Features f)
        {
            var o = new List<(double[][], double[], bool)>();
            foreach (var l in f.Lifts)
            {
                var s = l.Stations;
                if (s == null || s.Length < 2) continue;
                double[] a = s[0], b = s[s.Length - 1];
                o.Add((s, a[2] <= b[2] ? a : b, (l.Type ?? "").Contains("chair")));
            }
            return o;
        }

        /// <summary>The sites for a pack: deterministic, the same list as TS on every load.</summary>
        public static List<Site> Sites(Features features, string slug)
        {
            var live = new List<Way>();
            for (int i = 0; i < features.Runs.Count; i++)
            {
                var r = features.Runs[i];
                if (r.Area || r.Points == null || r.Points.Length < 2) continue;
                var pts = new List<double[]>(r.Points);
                if (pts[0][2] < pts[pts.Count - 1][2]) pts.Reverse();
                double len = 0;
                for (int k = 1; k < pts.Count; k++) len += Js.hypot(pts[k][0] - pts[k - 1][0], pts[k][1] - pts[k - 1][1]);
                live.Add(new Way { i = i, key = r.Name ?? $"#{i}", pts = pts, len = len, top = pts[0], bot = pts[pts.Count - 1] });
            }
            var byKey = new Dictionary<string, List<Way>>();
            foreach (var w in live) { if (!byKey.TryGetValue(w.key, out var a)) byKey[w.key] = a = new List<Way>(); a.Add(w); }
            bool Near(double[] a, double[] b) => Js.hypot(a[0] - b[0], a[1] - b[1]) < JOIN;
            var lifts = LiftEnds(features);

            var cands = new List<Site>();
            foreach (var w in live)
            {
                var r = features.Runs[w.i];
                if (Array.IndexOf(SLOW_DIFFICULTIES, r.Difficulty) < 0) continue;
                var kin = byKey[w.key];
                if (kin.Exists(o => o != w && Near(o.top, w.bot))) continue;
                double length = w.len;
                var head = w;
                var used = new HashSet<Way> { w };
                for (;;)
                {
                    var up = kin.Find(o => !used.Contains(o) && Near(o.bot, head.top));
                    if (up == null) break;
                    used.Add(up); length += up.len; head = up;
                }
                if (length < MIN_LENGTH) continue;
                double bx = w.bot[0], by = w.bot[1];
                bool isBase = lifts.Exists(l => Js.hypot(l.bottom[0] - bx, l.bottom[1] - by) < BASE_R);
                bool merge = live.Exists(o => o.key != w.key && LineDist(bx, by, o.pts) < MERGE_R);
                if (!isBase && !merge) continue;
                string reason = isBase ? "base" : "merge";
                string id = $"{slug}:{(r.OsmId.HasValue ? ((long)r.OsmId.Value).ToString(System.Globalization.CultureInfo.InvariantCulture) : $"{w.key}:{w.i}")}";
                double h = Hash.fnv01(id);
                if (h >= (isBase ? 0.5 : 0.25)) continue;
                double upM = Math.Min(Math.Min(UP_MAX, Math.Max(UP_MIN, UP_SHARE * length)), w.len * 0.9);
                if (upM < UP_MIN * 0.6 || upM > LOWER_SHARE * length) continue;
                int k = w.pts.Count - 1;
                double left = upM;
                while (k > 0)
                {
                    double[] a0 = w.pts[k - 1], b0 = w.pts[k];
                    double sg = Js.hypot(b0[0] - a0[0], b0[1] - a0[1]);
                    if (sg >= left) break;
                    left -= sg; k--;
                }
                if (k == 0) continue;
                double[] a = w.pts[k - 1], b = w.pts[k];
                double seg = Math.Max(1e-6, Js.hypot(b[0] - a[0], b[1] - a[1]));
                double t = 1 - left / seg;
                double cx = a[0] + (b[0] - a[0]) * t, cy = a[1] + (b[1] - a[1]) * t, cz = a[2] + (b[2] - a[2]) * t;
                var back = w.pts[Math.Max(0, k - 2)];
                var fwd = w.pts[Math.Min(w.pts.Count - 1, k + 1)];
                double run = Js.hypot(fwd[0] - back[0], fwd[1] - back[1]);
                if (run > 1 && (back[2] - fwd[2]) / run > MAX_GRADE) continue;
                double dx = (b[0] - a[0]) / seg, dy = (b[1] - a[1]) / seg;
                int side = Hash.fnv01(id + ":side") < 0.5 ? -1 : 1;
                cands.Add(new Site
                {
                    cx = cx, cy = cy, cz = cz, heading = Math.Atan2(dx, dy), sx = dy * side, sy = -dx * side, offset = OFFSET, run = w.i,
                    name = r.Name, difficulty = r.Difficulty, reason = reason, along = length - upM, length = length, h = h,
                    pair = isBase && Hash.fnv01(id + ":pair") < PAIR,
                });
            }

            var footprints = features.Buildings.FindAll(b => b.Points != null && b.Points.Length >= 3);
            bool Clear(double x, double y)
            {
                foreach (var l in lifts)
                {
                    if (LineDist(x, y, l.line) < LIFT_LINE_CLEAR || Js.hypot(l.bottom[0] - x, l.bottom[1] - y) < (l.chair ? CHAIR_BOTTOM_CLEAR : STATION_CLEAR)) return false;
                    foreach (var s in l.line) if (Js.hypot(s[0] - x, s[1] - y) < STATION_CLEAR) return false;
                }
                foreach (var f in footprints) if (Inside(x, y, f.Points)) return false;
                return true;
            }

            // sparse: lowest hash first (a stable sort, as JS's), each SPACING from the ones kept
            var order = new List<int>();
            for (int i = 0; i < cands.Count; i++) order.Add(i);
            order.Sort((p, q) => cands[p].h != cands[q].h ? cands[p].h.CompareTo(cands[q].h) : p.CompareTo(q));
            var output = new List<Site>();
            foreach (int ci in order)
            {
                var c = cands[ci];
                if (output.Exists(o => Js.hypot(o.cx - c.cx, o.cy - c.cy) < SPACING)) continue;
                foreach (int s in c.pair ? new[] { 1, -1 } : new[] { 1 })
                {
                    double sx = c.sx * s, sy = c.sy * s;
                    if (!Clear(c.cx + sx * c.offset, c.cy + sy * c.offset)) continue;
                    var e = (Site)c.Copy();
                    e.sx = sx; e.sy = sy;
                    output.Add(e);
                }
            }
            return output;
        }
    }
}
