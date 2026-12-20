using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Moguls;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS mogul check (game/tools/mogulcheck.mjs, FEAT-059, FEAT-147, FEAT-268): the bump function (size from
    /// the slope, spread, spacing, pattern changes, clamp, creep, fall direction), the tree line pattern (Vail's Steep and
    /// Deep when packs/vail is there), and the rider over a mogul field on exact planes. Same samples and pass criteria.
    /// Not ported: the BUG-065 half (DrawnGround, BumpAbsorb and the chase camera), which is the renderer's and the rider
    /// view's, not the sim's.
    /// </summary>
    public class MogulCheckTests
    {
        const double D2R = Math.PI / 180;

        // mogulcheck's limits are TS's targets for TS's field (the default shape is bigger on purpose), so every evaluation
        // here is on MogulShape.Ported
        static double mogulHeight(double x, double y, double amp, double fallX, double fallY, double creepM, double line = 0) =>
            Moguls.mogulHeight(MogulShape.Ported, x, y, amp, fallX, fallY, creepM, line);

        static double mogulHeightGrad(double x, double y, double amp, double fallX, double fallY, double creepM, double[] o,
            double line = 0) =>
            Moguls.mogulHeightGrad(MogulShape.Ported, x, y, amp, fallX, fallY, creepM, o, line);

        static double mean(IList<double> v) => v.Sum() / v.Count;
        static double corrOf(IList<double> p, IList<double> q)
        {
            double mp = mean(p), mq = mean(q), n = 0, dp = 0, dq = 0;
            for (int i = 0; i < p.Count; i++) { n += (p[i] - mp) * (q[i] - mq); dp += (p[i] - mp) * (p[i] - mp); dq += (q[i] - mq) * (q[i] - mq); }
            return n / Math.Sqrt(dp * dq);
        }
        static double pct(IEnumerable<double> a, double p) { var b = a.OrderBy(x => x).ToArray(); return b[Math.Min(b.Length - 1, (int)Math.Floor(b.Length * p))]; }

        /// <summary>bump crests (local maxima over +-1 m, above 0.15 of the size) in a square patch on a plane falling to -y at
        /// `deg`, field strength `amp`, tree line pattern `line`; 0.25 m grid, a 1 m border left out</summary>
        static List<double> crests(double cx, double cy, double side, double deg, double amp, double line = 0)
        {
            double t = Math.Tan(deg * D2R), px = 0.25;
            int n = (int)DetMath.round(side / px);
            var H = new double[n * n];
            var @out = new List<double>();
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) H[j * n + i] = mogulHeight(cx - side / 2 + i * px, cy - side / 2 + j * px, amp, 0, -t, 0, line);
            double floor = 0.15 * amp * mogulSize(t);
            for (int j = 4; j < n - 4; j++) for (int i = 4; i < n - 4; i++)
            {
                double h = H[j * n + i];
                if (h < floor) continue;
                bool pk = true;
                for (int q = -4; q <= 4 && pk; q++) for (int r = -4; r <= 4; r++) if ((q != 0 || r != 0) && H[(j + q) * n + i + r] > h) { pk = false; break; }
                if (pk) @out.Add(h);
            }
            return @out;
        }

        [Test]
        public void Shape()
        {
            double zero = 0;
            for (double y = 0; y <= 60; y += 0.5) for (double x = 0; x <= 60; x += 0.5) zero += Math.Abs(mogulHeight(x, y, 0, 0, -0.5, 0));
            check("amp 0 is flat", zero == 0, "");
            // FEAT-147: size from the slope. Crests over ten 40 m squares down each slope (several pattern regions)
            List<double> field(double deg) { var c = new List<double>(); for (int k = 0; k < 10; k++) c.AddRange(crests(1234 + (k % 4) * 40, -600 - k * 40, 40, deg, 1)); return c; }
            List<double> steep = field(33), mid = field(22), gentle = field(17);
            check("steep run (33 deg): the biggest bumps reach chest to head height (p95 1.3 to 1.8 m)", pct(steep, 0.95) >= 1.3 && steep.Max() <= MOGUL_MAX_AMP + 1e-9, $"p95 {f(pct(steep, 0.95))}, max {f(steep.Max())} m");
            check("moderate run (22 deg): bumps knee to thigh high (median 0.45 to 0.9 m)", pct(mid, 0.5) >= 0.45 && pct(mid, 0.5) <= 0.9, $"median {f(pct(mid, 0.5))} m");
            check("gentle run (17 deg): small bumps (p95 under 0.8 m)", pct(gentle, 0.95) < 0.8, $"p95 {f(pct(gentle, 0.95))} m");
            check("steeper is bigger", pct(gentle, 0.5) < pct(mid, 0.5) && pct(mid, 0.5) < pct(steep, 0.5), $"medians {f(pct(gentle, 0.5))}, {f(pct(mid, 0.5))}, {f(pct(steep, 0.5))} m");
            check("mogulSize grows with the slope", mogulSize(Math.Tan(15 * D2R)) < 0.6 && mogulSize(Math.Tan(40 * D2R)) * 1.3 <= MOGUL_MAX_AMP + 1e-9, $"{f(mogulSize(Math.Tan(15 * D2R)))} .. {f(mogulSize(Math.Tan(40 * D2R)))} m");
            double ms = mean(steep), cv = Math.Sqrt(mean(steep.Select(h => (h - ms) * (h - ms)).ToList())) / ms;
            check("crest heights vary (coefficient of variation over 0.12)", cv > 0.12, f(cv));
            double dens = steep.Count / (10.0 * 38 * 38) * 100;
            check("3 to 9 bumps per 100 m2", dens >= 3 && dens <= 9, f(dens, 1));
            var counts = new List<int>();
            for (int k = 0; k < 8; k++) counts.Add(crests(1250, -580 - k * 80, 36, 30, 1).Count);
            check("the pattern changes down the run (crests per 80 m section vary by 30% or more)", counts.Max() >= 1.3 * counts.Min(), string.Join(" ", counts));
            double lo = double.PositiveInfinity;
            for (double y = -700; y <= -560; y += 0.25) for (double x = 1200; x <= 1300; x += 0.5) lo = Math.Min(lo, mogulHeight(x, y, 1, 0, -Math.Tan(33 * D2R), 0));
            check("troughs reach the base, at most 0.4 m below it", lo < 0.02 && lo > -0.4, f(lo, 3));
            double big = 0;
            for (double y = 0; y <= 80; y += 0.5) for (double x = 0; x <= 80; x += 0.5) big = Math.Max(big, mogulHeight(x, y, 5, 0, -2, 0));
            check($"amp 5 on a 63 deg face stays under {MOGUL_MAX_AMP} m", big <= MOGUL_MAX_AMP + 1e-9, f(big, 3));
            List<double> prof(double creep, double dy) { var p = new List<double>(); for (double y = -600; y >= -657; y -= 0.1) p.Add(mogulHeight(1251.4, y + dy, 0.8, 0, -0.5, creep)); return p; }
            double c0 = corrOf(prof(0, 0), prof(2, 2));
            check("2 m of creep moves the field 2 m uphill", c0 > 0.9, f(c0));

            // BUG-064: a small change in the fall direction moves the bumps by the same small amount anywhere on the map
            double SL = Math.Tan(28 * D2R);
            List<double> path(double ox, double oy, double deg, double wob)
            {
                double r = deg * D2R, r2 = (deg + wob) * D2R;
                var p = new List<double>();
                for (double s = 0; s < 57; s += 0.1) p.Add(mogulHeight(ox + Math.Cos(r) * s, oy + Math.Sin(r) * s, 0.8, SL * Math.Cos(r2), SL * Math.Sin(r2), 0));
                return p;
            }
            double patchSd(double cx, double cy, double deg)
            {
                double r = deg * D2R;
                var v = new List<double>();
                for (int i = -12; i <= 12; i++) for (int j = -12; j <= 12; j++) v.Add(mogulHeight(cx + i * 0.5, cy + j * 0.5, 0.8, SL * Math.Cos(r), SL * Math.Sin(r), 0));
                double m = mean(v);
                return Math.Sqrt(v.Aggregate(0.0, (t, x) => t + (x - m) * (x - m)) / v.Count);
            }
            foreach (var (ox, oy) in new[] { (3.0, 7.0), (700.0, -700.0), (-2900.0, 1100.0) })
            {
                double worst = 1, ratio = double.PositiveInfinity;
                double kx = DetMath.round(ox / MOGUL_CELL) * MOGUL_CELL, ky = DetMath.round(oy / MOGUL_CELL) * MOGUL_CELL;
                double hc = MOGUL_CELL / 2;
                for (double deg = 0; deg < 360; deg += 7.5)
                {
                    worst = Math.Min(worst, corrOf(path(ox, oy, deg, 0), path(ox, oy, deg, 0.3)));
                    double lone = (patchSd(kx - hc, ky - hc, deg) + patchSd(kx + hc, ky - hc, deg) + patchSd(kx - hc, ky + hc, deg) + patchSd(kx + hc, ky + hc, deg)) / 4;
                    ratio = Math.Min(ratio, patchSd(kx, ky, deg) / lone);
                }
                double d = DetMath.round(DetMath.hypot(ox, oy));
                check($"{d} m from the origin: a 0.3 deg turn of the fall line keeps the same bumps at every heading", worst > 0.95, f(worst, 3));
                check($"{d} m from the origin: bumps where four cells blend keep at least 70% of the lone cells' relief at every heading", ratio > 0.7, f(ratio));
            }
            {
                double worst = 0, t = Math.Tan(30 * D2R);
                for (double x = 1230; x < 1300; x += 0.5) for (double y = -560; y > -960; y -= 0.01)
                    worst = Math.Max(worst, Math.Abs(mogulHeight(x, y, 1, 0, -t, 0) - mogulHeight(x, y - 0.01, 1, 0, -t, 0)));
                check("no steps: under 2 cm of change per 1 cm along the fall line", worst < 0.02, $"{f(worst * 100)} cm");
            }
            {
                var o = new double[3];
                double worst = 0, scale = 0;
                for (int i = 0; i < 4000; i++)
                {
                    double x = -900 + (i * 7.31) % 1800, y = -900 + (i * 13.7) % 1800, r = i * 0.37, e = 1e-3, fx = SL * Math.Cos(r), fy = SL * Math.Sin(r);
                    double h = mogulHeightGrad(x, y, 0.8, fx, fy, 0.4, o);
                    double gx = (mogulHeight(x + e, y, 0.8, fx, fy, 0.4) - mogulHeight(x - e, y, 0.8, fx, fy, 0.4)) / (2 * e);
                    double gy = (mogulHeight(x, y + e, 0.8, fx, fy, 0.4) - mogulHeight(x, y - e, 0.8, fx, fy, 0.4)) / (2 * e);
                    if (Math.Abs(h - mogulHeight(x, y, 0.8, fx, fy, 0.4)) > 1e-12) worst = double.PositiveInfinity;
                    worst = Math.Max(worst, DetMath.hypot(o[1] - gx, o[2] - gy));
                    scale = Math.Max(scale, DetMath.hypot(gx, gy));
                }
                check("analytic slope matches the height within 6% of the steepest bump face", worst < 0.06 * scale, $"{f(worst, 3)} of {f(scale)}");
            }
            var fl = new double[2];
            fallFrom((x, y) => 0.4 * y, 10, 10, fl);
            check("fallFrom on a plane falling to -y", Math.Abs(fl[0]) < 1e-3 && Math.Abs(fl[1] + 1) < 1e-3, $"{f(fl[0], 3)}, {f(fl[1], 3)}");
            fallFrom((x, y) => 100, 10, 10, fl);
            check("fallFrom on flat ground is east", fl[0] == 1 && fl[1] == 0, "");
            downhillFrom((x, y) => 0.4 * y + 0.1 * x, 10, 10, fl);
            check("downhillFrom carries the slope as its length", Math.Abs(fl[0] + 0.1) < 1e-9 && Math.Abs(fl[1] + 0.4) < 1e-9, $"{f(fl[0], 3)}, {f(fl[1], 3)}");
        }

        /// <summary>crest heights over six 40 m squares down a plane</summary>
        static List<double> lineField(double deg, double amp, double line)
        {
            var c = new List<double>();
            for (int k = 0; k < 6; k++) c.AddRange(crests(1234 + k * 40, -600 - k * 40, 40, deg, amp, line));
            return c;
        }

        [Test]
        public void TreeLinePattern()
        {
            const double LM = TreeLines.LINE_MOGUL;
            // a full-strength line against the same amplitude without the tree line pattern, on the steep and on a runout
            (double p95, double main, double share) vsMain(double deg)
            {
                List<double> line = lineField(deg, LM, 1), main = lineField(deg, LM, 0);
                return (pct(line, 0.95), pct(main, 0.95), (double)line.Count(h => h > 0.1) / main.Count(h => h > 0.1));
            }
            var steep = vsMain(27); var flat = vsMain(11);
            check("tree lines (27 deg): the steep keeps main's bumps (p95 crest 0.85 to 1.15 of it)", steep.p95 >= 0.85 * steep.main && steep.p95 <= 1.15 * steep.main, $"p95 {f(steep.p95)} vs {f(steep.main)} m");
            check("tree lines (11 deg): a runout is nearly flat, a few isolated bumps (p95 under 0.35 of main's, under a third of its crests over 0.1 m)",
                flat.p95 < 0.35 * flat.main && flat.share < 1.0 / 3, $"p95 {f(flat.p95)} vs {f(flat.main)} m, {f(flat.share * 100, 0)} % of the crests");

            // the pattern along a line: 40 profiles 160 m down the fall line; crests and their spacings
            (double change, int repeats, double ac, double spacing) along(double line)
            {
                double t = Math.Tan(27 * D2R);
                var change = new List<double>(); var peaks = new List<double>(); var spacing = new List<double>();
                int repeats = 0;
                for (int k = 0; k < 40; k++)
                {
                    var h = new List<double>();
                    for (double s = 0; s < 160; s += 0.1) h.Add(mogulHeight(1000 + k * 7.3, -500 - k * 37 - s, LM, 0, -t, 0, line));
                    double top = h.Max();
                    var at = new List<double>();
                    for (int i = 10; i < h.Count - 10; i++)
                    {
                        if (h[i] < 0.15 * top) continue;
                        bool pk = true;
                        for (int q = -10; q <= 10 && pk; q++) if (q != 0 && h[i + q] > h[i]) pk = false;
                        if (pk) { double d = h[i - 1] - 2 * h[i] + h[i + 1]; at.Add((i + (d < 0 ? 0.5 * (h[i - 1] - h[i + 1]) / d : 0)) * 0.1); }
                    }
                    var sp = at.Skip(1).Select((s, i) => s - at[i]).ToList();
                    spacing.AddRange(sp);
                    int run = 0;
                    for (int i = 1; i < sp.Count; i++)
                    {
                        change.Add(Math.Abs(sp[i] - sp[i - 1]) / ((sp[i] + sp[i - 1]) / 2));
                        run = Math.Abs(sp[i] - sp[i - 1]) <= 0.05 * sp[i - 1] ? run + 1 : 0;
                        repeats = Math.Max(repeats, run);
                    }
                    // autocorrelation of the height along the line: its peak over lags of 3 to 15 m
                    double m = mean(h);
                    var v = h.Select(x => x - m).ToArray();
                    double v0 = v.Aggregate(0.0, (a, x) => a + x * x), best = -1;
                    for (int lag = 30; lag <= 150; lag++) { double c = 0; for (int i = 0; i + lag < v.Length; i++) c += v[i] * v[i + lag]; best = Math.Max(best, c / v0 * v.Length / (v.Length - lag)); }
                    peaks.Add(best);
                }
                return (pct(change, 0.5), repeats, pct(peaks, 0.5), pct(spacing, 0.5));
            }
            var lineP = along(1); var openP = along(0);
            check($"tree line pattern (27 deg): bumps spread out along the line (median spacing over {f(1.1 * LINE_STEEP_SPACING * 0.9)} x the open field's)",
                lineP.spacing > 1.1 * LINE_STEEP_SPACING * 0.9 * openP.spacing, $"{f(lineP.spacing)} vs {f(openP.spacing)} m");
            check("tree line pattern: each bump spacing at least 15 % off the last (median)", lineP.change >= 0.15, $"{f(lineP.change * 100, 0)} %, the open field {f(openP.change * 100, 0)} %");
            check("tree line pattern: no spacing repeats (within 5 %) more than 3 times in a row", lineP.repeats <= 3, $"{lineP.repeats}, the open field {openP.repeats}");
            check("tree line pattern: the height along a line does not repeat (autocorrelation peak under 0.45, median)", lineP.ac < 0.45 && lineP.ac < openP.ac, $"{f(lineP.ac)}, the open field {f(openP.ac)}");
            {
                var o = new double[3];
                double SLx = Math.Tan(20 * D2R), worst = 0, scale = 0, step = 0;
                for (int i = 0; i < 4000; i++)
                {
                    double x = -900 + (i * 7.31) % 1800, y = -900 + (i * 13.7) % 1800, r = i * 0.37, e = 1e-3, fx = SLx * Math.Cos(r), fy = SLx * Math.Sin(r);
                    mogulHeightGrad(x, y, 0.57, fx, fy, 0.4, o, 1);
                    double gx = (mogulHeight(x + e, y, 0.57, fx, fy, 0.4, 1) - mogulHeight(x - e, y, 0.57, fx, fy, 0.4, 1)) / (2 * e);
                    double gy = (mogulHeight(x, y + e, 0.57, fx, fy, 0.4, 1) - mogulHeight(x, y - e, 0.57, fx, fy, 0.4, 1)) / (2 * e);
                    worst = Math.Max(worst, DetMath.hypot(o[1] - gx, o[2] - gy));
                    scale = Math.Max(scale, DetMath.hypot(gx, gy));
                }
                for (double x = 1230; x < 1300; x += 0.5) for (double y = -560; y > -760; y -= 0.01) step = Math.Max(step, Math.Abs(mogulHeight(x, y, 0.57, 0, -SLx, 0, 1) - mogulHeight(x, y - 0.01, 0.57, 0, -SLx, 0, 1)));
                check("tree line pattern: analytic slope matches the height within 6% of the steepest bump face", worst < 0.06 * scale, $"{f(worst, 3)} of {f(scale)}");
                check("tree line pattern: no steps (under 2 cm per 1 cm along the fall line)", step < 0.02, $"{f(step * 100)} cm");
            }
        }

        /// <summary>Vail's baked lines round Steep and Deep (FEAT-334), the forest gate left open; needs packs/vail (SBA_PACKS)</summary>
        [Test]
        public void VailSteepAndDeep()
        {
            string packs = Environment.GetEnvironmentVariable("SBA_PACKS");
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); packs == null && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) packs = Path.Combine(d.FullName, "..", "packs");
            string vail = packs == null ? null : Path.Combine(packs, "vail");
            if (vail == null || !File.Exists(Path.Combine(vail, "treeLines.json"))) Assert.Ignore($"no {vail}/treeLines.json (set SBA_PACKS)");
            var pack = PackReader.Load(vail);
            var runs = pack.Features.Runs;
            var baked = pack.LoadTreeLines();
            var tl = new TreeLines(runs, baked);
            var run = runs.First(r => r.Name == "Steep And Deep").Points;
            var cum = new List<double> { 0 };
            for (int i = 1; i < run.Length; i++) cum.Add(cum[i - 1] + DetMath.hypot(run[i][0] - run[i - 1][0], run[i][1] - run[i - 1][1]));
            double len = cum[cum.Count - 1];
            // [distance from the run, distance along it, its pitch there (deg, from the run's point heights)]
            (double d, double s, double deg) onRun(double x, double y)
            {
                double best = double.PositiveInfinity, s = 0, deg = 0;
                for (int i = 1; i < run.Length; i++)
                {
                    double ax = run[i - 1][0], ay = run[i - 1][1], dx = run[i][0] - ax, dy = run[i][1] - ay, l2 = dx * dx + dy * dy;
                    double t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) / l2)), d = DetMath.hypot(x - ax - dx * t, y - ay - dy * t);
                    if (d < best) { best = d; s = cum[i - 1] + t * Math.Sqrt(l2); deg = Math.Atan((run[i - 1][2] - run[i][2]) / Math.Sqrt(l2)) / D2R; }
                }
                return (best, s, deg);
            }
            // the lines' amplitude (the busiest tenth) and the run's pitch (median) over its first and last 250 m
            (double g, double p95, double main) part(Func<double, bool> inPart)
            {
                var amp = new List<double>(); var deg = new List<double>();
                foreach (var l in baked.Lines) for (int k = 0; k < l.P.Length; k += 4)
                {
                    double x = l.P[k], y = l.P[k + 1];
                    var (d, s, gr) = onRun(x, y);
                    if (d <= 150 && inPart(s)) { amp.Add(tl.wornAt(x, y) * TreeLines.LINE_MOGUL); deg.Add(gr); }
                }
                double a = pct(amp, 0.9), g = pct(deg, 0.5);
                return (g, pct(lineField(g, a, 1), 0.95), pct(lineField(g, a, 0), 0.95));
            }
            var top = part(s => s < 250); var @out = part(s => s > len - 250);
            check($"Vail Steep and Deep top ({f(top.g, 0)} deg): the lines keep main's bumps (p95 crest 0.85 to 1.15 of it)", top.p95 >= 0.85 * top.main && top.p95 <= 1.15 * top.main, $"p95 {f(top.p95)} vs {f(top.main)} m");
            check($"Vail Steep and Deep runout ({f(@out.g, 0)} deg): the lines nearly flatten (p95 crest under 0.35 of main's)", @out.p95 < 0.35 * @out.main, $"p95 {f(@out.p95)} vs {f(@out.main)} m");
        }

        struct RideOut { public int airEdges; public double maxAcc, meanSpeed, maxAir, maxDrop; public bool crashed; }

        /// <summary>ride straight down mogulcheck's plane for `secs`; `onStep(t, ground)` may change the world</summary>
        static RideOut ride(double deg, double amp, double secs, Action<double, MogulPlane> onStep = null)
        {
            var p = new MogulPlane(deg, amp, MogulShape.Ported);
            var r = new Rider(p, null);
            r.Reset(0, 0, Math.PI, 1);
            const double dt = 1.0 / 120;
            var inp = new Input();
            int airEdges = 0;
            bool wasOn = true;
            double maxAcc = 0, lastVz = 0, airT = 0, maxAir = 0, maxDrop = 0;
            var speeds = new List<double>();
            for (double t = 0; t < secs; t += dt)
            {
                onStep?.Invoke(t, p);
                r.Update(dt, inp);
                if (r.IsOnFoot || r.Crashed > 0) break;
                if (wasOn && !r.OnGround) airEdges++;
                if (!r.OnGround) { airT += dt; maxAir = Math.Max(maxAir, airT); } else airT = 0;
                wasOn = r.OnGround;
                maxAcc = Math.Max(maxAcc, Math.Abs(r.Vz - lastVz) / dt); lastVz = r.Vz;
                maxDrop = Math.Max(maxDrop, p.groundHeight(r.X, r.Y) - r.Z); // how far below the snow the rider sinks
                if (t > secs - 6) speeds.Add(r.Speed);
            }
            return new RideOut { airEdges = airEdges, maxAcc = maxAcc, meanSpeed = speeds.Sum() / Math.Max(1, speeds.Count), maxAir = maxAir, maxDrop = maxDrop, crashed = r.Crashed > 0 };
        }

        [Test]
        public void Riding()
        {
            RideOut flat = ride(25, 0, 12), bumps = ride(25, 0.7, 12);
            check("flat plane: never airborne", flat.airEdges == 0, $"{flat.airEdges} air edges");
            check("bump run: thrown off the snow at least 3 times", bumps.airEdges >= 3, $"{bumps.airEdges} air edges");
            check("bump run: vertical jolts over 2 g", bumps.maxAcc > 2 * 9.81, $"{f(bumps.maxAcc / 9.81, 1)} g");
            check("bump run is at least 10% slower than the groomer beside it", bumps.meanSpeed < flat.meanSpeed * 0.9, $"{f(bumps.meanSpeed, 1)} vs {f(flat.meanSpeed, 1)} m/s");
            // the field appears under the rider at t = 3 s (its tile loaded late)
            var late = ride(25, 0, 12, (t, p) => { if (t >= 3) p.amp = 0.7; });
            check("late tile: rider never sinks more than 0.1 m into the snow", late.maxDrop <= 0.1, $"{f(late.maxDrop)} m");
            // BUG-072: compare with the same field loaded on time instead of a fixed limit
            check("late tile: no more air than the same field loaded on time", late.maxAir <= bumps.maxAir + 0.05, $"{f(late.maxAir)} vs {f(bumps.maxAir)} s");
            check("late tile: no crash", !late.crashed, "");
            // FEAT-147: a steep run's chest-high bumps, straight down with no input: rough and slow, but ridable
            RideOut steep = ride(33, 1, 12), steepFlat = ride(33, 0, 12);
            check("steep big-bump run (33 deg): no crash in 12 s straight down", !steep.crashed, $"{steep.airEdges} air edges");
            check("steep big-bump run is at least 10% slower than a smooth 33 deg plane", steep.meanSpeed < steepFlat.meanSpeed * 0.9, $"{f(steep.meanSpeed, 1)} vs {f(steepFlat.meanSpeed, 1)} m/s");
        }
    }
}
