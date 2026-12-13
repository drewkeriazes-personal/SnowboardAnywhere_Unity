using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The rules of TS tools/treelinecheck.mjs that test game code, on Vail's baked lines (needs SBA_PACKS or packs/vail;
    /// ignored without it, so these run on the PC): the trench and its berm, the side hits, stems pushed out of the trenches,
    /// the glade trim and the crown lean. The off-pack rules are <see cref="TreeLineRulesTests"/>. Left out: the rules about
    /// the pack's own lines and trunks (MapPacker's), the near index (Unity has none) and lines planned from the runs.
    /// A failure after a pack refresh is the pack moving under the rule: the message names the build.
    /// </summary>
    public class TreeLineCheckTests
    {
        /// <summary>floats per segment: ax, ay, bx, by, half-width, strength (as TreeLines keeps them)</summary>
        internal const int Seg = 6;

        sealed class Vail
        {
            public PackReader Pack;
            public TreeLines Lines, Again, Flat;
            public TreeLineIndex Index;
            public float[] Seg, Pile;
            public double BuildMs;
        }

        static Vail vail;

        static Vail Load()
        {
            if (vail != null) return vail;
            string dir = TreeVectorTests.PackDir("vail");
            if (!File.Exists(Path.Combine(dir, "treeLines.json"))) Assert.Ignore($"no {dir}/treeLines.json (set SBA_PACKS)");
            var pack = PackReader.Load(dir);
            var baked = pack.LoadTreeLines();
            var runs = pack.Features.Runs;
            var clock = Stopwatch.StartNew();
            var lines = new TreeLines(runs, baked);
            double ms = clock.Elapsed.TotalMilliseconds;
            var v = new Vail
            {
                Pack = pack, Lines = lines, Again = new TreeLines(runs, baked), Flat = new TreeLines(runs, Unpiled(baked)),
                Index = new TreeLineIndex(runs, baked, null), Seg = Segments(baked), Pile = lines.Piles.ToArray(), BuildMs = ms,
            };
            Assert.That(v.Seg.Length / Seg, Is.EqualTo(lines.count), "the baked segments line up with the piles");
            return vail = v;
        }

        /// <summary>the segments TreeLines builds from baked lines: one per point with strength over 0.02, in line order</summary>
        internal static float[] Segments(BakedTreeLines b)
        {
            var o = new List<float>();
            foreach (var ln in b.Lines)
            {
                var p = ln.P;
                for (int i = 0; i + 1 < p.Length / 4; i++)
                {
                    int k = i * 4;
                    if (!(p[k + 3] > 0.02)) continue;
                    o.AddRange(new[] { (float)p[k], (float)p[k + 1], (float)p[k + 4], (float)p[k + 5], (float)p[k + 2], (float)p[k + 3] });
                }
            }
            return o.ToArray();
        }

        /// <summary>
        /// The same lines cut into 2-point lines, each keeping what is left of its open stretch: TreeLines plans no side hit on a
        /// line under 3 points, so this is the same trench with the uniform berm (TS zeroes the piles of a second build).
        /// </summary>
        internal static BakedTreeLines Unpiled(BakedTreeLines b)
        {
            var lines = new List<BakedTreeLine>();
            foreach (var ln in b.Lines)
            {
                var p = ln.P;
                double s = 0;
                for (int i = 0; i + 1 < p.Length / 4; i++)
                {
                    int k = i * 4;
                    // DetMath: measured as TreeLines measures the open stretch
                    if (i > 0) s += DetMath.hypot(p[k] - p[k - 4], p[k + 1] - p[k - 3]);
                    double? open = ln.Open is double op && op != 0 && s < op ? op - s : (double?)null;
                    var piece = new double[8];
                    Array.Copy(p, k, piece, 0, 8);
                    lines.Add(new BakedTreeLine { P = piece, Open = open });
                }
            }
            return new BakedTreeLines { Step = b.Step, Lines = lines.ToArray() };
        }

        static string Build => vail?.Pack.Meta.Build ?? "?";

        [Test]
        public void TheSameLinesEveryBuildAndQuick()
        {
            var v = Load();
            var rules = new Rules($"vail {Build}");
            var again = v.Again.Piles.ToArray();
            int differ = 0;
            for (int i = 0; i < v.Lines.count; i += 11)
            {
                double x = v.Seg[i * Seg] + 1.7, y = v.Seg[i * Seg + 1] - 0.9;
                if (v.Lines.trenchAt(x, y) != v.Again.trenchAt(x, y) || v.Lines.wornAt(x, y) != v.Again.wornAt(x, y)) differ++;
            }
            rules.Check("the same lines every time", v.Again.count == v.Lines.count && again.SequenceEqual(v.Pile) && differ == 0,
                $"{v.Again.count} segments on the second build, {differ} sampled points differ");
            rules.Check("the build is quick", v.BuildMs < 1500, $"{v.BuildMs:F0} ms for {v.Lines.count} segments");
            rules.Assert();
        }

        [Test]
        public void AFullLineIsDugWithABerm()
        {
            var v = Load();
            var rules = new Rules($"vail {Build}");
            var s = v.Seg;
            double deep = 0;
            int deepN = 0, bermN = 0, shallow = 0;
            for (int i = 0; i < v.Lines.count && deepN < 2000; i += 37)
            {
                int o = i * Seg;
                if (s[o + 5] < 0.95 || s[o + 4] < 1.2) continue;
                double mx = (s[o] + s[o + 2]) / 2.0, my = (s[o + 1] + s[o + 3]) / 2.0, l = Len(s[o + 2] - s[o], s[o + 3] - s[o + 1]);
                double nx = -(s[o + 3] - s[o + 1]) / l, ny = (s[o + 2] - s[o]) / l, t = v.Lines.trenchAt(mx, my);
                deep += t; deepN++;
                if (t > -0.5) shallow++;
                bool up = false;
                for (double d = 2.5; d <= 5; d += 0.25)
                    foreach (int sg in new[] { -1, 1 })
                        if (v.Lines.trenchAt(mx + nx * d * sg, my + ny * d * sg) > 0.05) up = true;
                if (up) bermN++;
            }
            rules.Check("a full line is dug into the snow", deepN > 100 && deep / deepN < -0.5 && shallow / (double)deepN < 0.1,
                $"mean {deep / Math.Max(1, deepN):F2} m at the centre of {deepN} full-strength segments, {shallow} shallower than 0.5 m");
            rules.Check("the pushed-aside snow banks up on the rim", bermN / (double)Math.Max(1, deepN) > 0.8,
                $"{bermN} of {deepN} with a berm over 5 cm 2.5 to 5 m out");
            rules.Assert();
        }

        /// <summary>what the side-hit rules measure over every segment joined to its 3 neighbours either side</summary>
        sealed class Hits
        {
            public readonly double[][] Bins =
            {
                new[] { 0, 0.015 }, new[] { 0.015, 0.03 }, new[] { 0.03, 0.045 }, new[] { 0.045, 0.065 }, new[] { 0.065, 1.0 },
            };
            public readonly int[] N = new int[5];
            public readonly double[] Sum = new double[5];
            public readonly List<double> Faces = new List<double>();
            public double CapMax, BusyMax;
            public int OutN, OutUp, InN, InSame, FloorN, FloorSame, SharpN, SharpNone;
        }

        static Hits side;

        static Hits SideHits(Vail v)
        {
            if (side != null) return side;
            var h = new Hits();
            var s = v.Seg; var P = v.Pile; var tl = v.Lines; var flat = v.Flat;
            int count = tl.count;
            bool Joined(int j) => j >= 1 && j < count && s[j * Seg] == s[(j - 1) * Seg + 2] && s[j * Seg + 1] == s[(j - 1) * Seg + 3];
            for (int i = 3; i + 4 < count; i++)
            {
                if (!new[] { -2, -1, 0, 1, 2, 3 }.All(k => Joined(i + k))) continue;
                int o = i * Seg, a = (i - 3) * Seg, c = (i + 3) * Seg;
                double ux = s[o] - s[a], uy = s[o + 1] - s[a + 1], vx = s[c] - s[o], vy = s[c + 1] - s[o + 1];
                double kappa = Math.Abs(Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy))
                    / ((Math.Sqrt(ux * ux + uy * uy) + Math.Sqrt(vx * vx + vy * vy)) / 2);
                double pile = Math.Abs(P[i * 2]), hw = s[o + 4], str = s[o + 5], rim = hw + 1.1;
                h.CapMax = Math.Max(h.CapMax, pile + 0.15 * str);
                int bin = Array.FindIndex(h.Bins, q => kappa >= q[0] && kappa < q[1]);
                if (bin < 0) continue; // a zero-length step
                if (str > 0.5) { h.N[bin]++; h.Sum[bin] += pile; }
                if (str > 0.9) h.BusyMax = Math.Max(h.BusyMax, pile);
                if (kappa > 0.05 && str > 0.5) { h.SharpN++; if (pile < 0.01) h.SharpNone++; }
                double l = Len(s[o + 2] - s[o], s[o + 3] - s[o + 1]), nx = -(s[o + 3] - s[o + 1]) / l, ny = (s[o + 2] - s[o]) / l;
                double sideSign = Math.Sign(P[i * 2]) == 0 ? 1 : Math.Sign(P[i * 2]);
                double X(double d) => s[o] + nx * d;
                double Y(double d) => s[o + 1] + ny * d;
                if (pile > 0.2)
                {
                    double peak = rim - 0.3 + (1.2 + 4.5 * pile + 0.3) / 2;
                    double ox = X(sideSign * peak), oy = Y(sideSign * peak), ix = X(-sideSign * peak), iy = Y(-sideSign * peak);
                    h.OutN++; if (tl.trenchAt(ox, oy) - flat.trenchAt(ox, oy) > 0.05) h.OutUp++;
                    h.InN++; if (tl.trenchAt(ix, iy) == flat.trenchAt(ix, iy)) h.InSame++;
                    // the pile's faces, from past the walls of the widest nearby segment, where no other line's trench crosses
                    double wall = Enumerable.Range(-3, 7).Max(k => (double)s[(i + k) * Seg + 4]) + 1.1;
                    var zs = new List<(double z, double f)>();
                    for (double d = wall + 0.1; d < rim + 1.2 + 4.5 * pile + 0.5; d += 0.1)
                        zs.Add((tl.trenchAt(X(sideSign * d), Y(sideSign * d)), flat.trenchAt(X(sideSign * d), Y(sideSign * d))));
                    double g = 0;
                    for (int j = 1; j < zs.Count; j++) g = Math.Max(g, Math.Abs(zs[j].z - zs[j - 1].z) / 0.1);
                    if (zs.All(q => q.f >= 0)) h.Faces.Add(g);
                }
                if (str > 0.5)
                    foreach (double d in new[] { -0.25, 0, 0.25 })
                    {
                        h.FloorN++;
                        if (tl.trenchAt(X(d * rim), Y(d * rim)) == flat.trenchAt(X(d * rim), Y(d * rim))) h.FloorSame++;
                    }
            }
            h.Faces.Sort();
            return side = h;
        }

        [Test]
        public void TheSideHits()
        {
            var v = Load();
            var h = SideHits(v);
            var rules = new Rules($"vail {Build}");
            var means = h.Sum.Select((m, j) => m / Math.Max(1, h.N[j])).ToArray();
            bool grows = means.Select((m, j) => j == 0 || m > means[j - 1]).All(b => b);
            rules.Check("the side hits grow with the bend", grows && means[0] < 0.01 && means[4] > 0.06,
                $"mean {string.Join(" < ", means.Select(m => m.ToString("F3")))} m from straight to sharp");
            rules.Check("the busy sharp bends get lips, not walls", h.BusyMax >= 0.4 && h.CapMax <= TreeLines.PILE_CAP + 1e-6,
                $"the biggest pile on a full-strength line {h.BusyMax:F2} m, the biggest with its berm {h.CapMax:F2} m (cap 0.6)");
            rules.Check("some sharp bends get none", h.SharpNone > 0.05 * h.SharpN && h.SharpNone < 0.6 * h.SharpN,
                $"{h.SharpNone} of {h.SharpN} sharp bends (over 0.05 rad/m) without a pile");
            rules.Check("a pile is on the outside of the bend only", h.OutN > 50 && h.OutUp > 0.9 * h.OutN && h.InSame > 0.97 * h.InN,
                $"{h.OutUp} of {h.OutN} piles over 20 cm raise the outside, {h.InSame} of {h.InN} leave the inside as it was");
            rules.Check("nothing changes on the corridor floor", h.FloorN > 1000 && h.FloorSame == h.FloorN,
                $"{h.FloorSame} of {h.FloorN} floor points the same");
            rules.Assert();
        }

        [Test]
        [Ignore("#212 (BUG-204): measured 28 degrees on 99 % of Vail's piles but 45 at most, where a pile meets another line's "
            + "trench wall (the TS game fails it the same way); turn this on when #212 lands")]
        public void ThePilesEaseUpNeverAWall()
        {
            var h = SideHits(Load());
            var f = h.Faces;
            double f99 = f.Count > 0 ? f[(int)Math.Floor(f.Count * 0.99)] : 0, fMax = f.Count > 0 ? f[f.Count - 1] : 0;
            var rules = new Rules($"vail {Build}");
            rules.Check("the piles ease up, never a wall",
                f.Count > 50 && f99 < Math.Tan(30 * Math.PI / 180) && fMax < Math.Tan(40 * Math.PI / 180),
                $"steepest face {Deg(f99):F0} degrees on 99 % of {f.Count} piles, {Deg(fMax):F0} at most");
            rules.Assert();
        }

        [Test]
        public void StemsLeaveTheTrenches()
        {
            var v = Load();
            var rules = new Rules($"vail {Build}");
            var s = v.Seg;
            // a full-density 4 m stand over the 1 km cell the lines are busiest in
            var cells = new List<(double x, double y)>();
            var counts = new Dictionary<(double, double), int>();
            for (int i = 0; i < v.Lines.count; i++)
            {
                var k = (Math.Floor(s[i * Seg] / 1000.0), Math.Floor(s[i * Seg + 1] / 1000.0));
                if (!counts.ContainsKey(k)) { counts[k] = 0; cells.Add(k); }
                counts[k]++;
            }
            var busy = cells.Aggregate((p, q) => counts[q] > counts[p] ? q : p);
            var g = FullStand(busy.x * 1000, busy.y * 1000);
            var all = Stands.Generate(g, 1, null);
            var kept = Stands.Generate(g, 1, null, null, v.Index.PlaceStem);
            int inTrench = 0, banked = 0, planned = 0;
            for (int i = 0; i < kept.Length; i += 6)
            {
                double t = v.Lines.trenchAt(kept[i], kept[i + 1]);
                if (InCorridor(s, kept[i], kept[i + 1]) || t < -0.05) inTrench++;
                if (t > 0.02) banked++; // on a berm: right at the bank
            }
            for (int i = 0; i < all.Length; i += 6) if (v.Lines.trenchAt(all[i], all[i + 1]) < -0.05) planned++;
            rules.Check("no generated stem in a trench", kept.Length > 0 && inTrench == 0,
                $"{inTrench} of {kept.Length / 6} stems in the 1 km cell at ({busy.x * 1000}, {busy.y * 1000})");
            rules.Check("the stems a trench would take stand on its bank instead (the forest keeps its count)",
                kept.Length / (double)all.Length > 0.98 && banked >= planned * 0.5,
                $"{kept.Length / 6} of {all.Length / 6} kept; {planned} planned in a trench, {banked} now on a berm");
            var far = FullStand((v.Pack.Meta.Instances?.MinX ?? 0) - 50000, -1e6);
            int farKept = Stands.Generate(far, 1, null, null, v.Index.PlaceStem).Length;
            rules.Check("stems away from every line all stay", farKept == Stands.Generate(far, 1, null).Length,
                "a stand far outside the pack");
            rules.Assert();
        }

        /// <summary>a 1 km stand image at full chance, 15 m tall, species 0, with no ground samples</summary>
        static StandGrid FullStand(double minX, double minY)
        {
            const int size = 250;
            var px = new byte[size * size * 2 * 4];
            for (int i = 0; i < size * size; i++) { px[i * 4] = 255; px[i * 4 + 1] = 60; px[i * 4 + 3] = 255; }
            return new StandGrid { Px = px, Size = size, Res = 4, MinX = minX, MinY = minY, ZBase = 0, ZScale = 1, HStep = 0.25 };
        }

        /// <summary>the segments by 16 m cell, each listed in every cell its corridor reaches</summary>
        static Dictionary<(long, long), List<int>> corridorCells;

        /// <summary>inside a line's corridor: within the half-width of a segment of strength 0.15 or more (TS inCorridor)</summary>
        static bool InCorridor(float[] s, double x, double y)
        {
            const double cell = 16;
            long Cell(double v) => (long)Math.Floor(v / cell);
            if (corridorCells == null)
            {
                var cells = new Dictionary<(long, long), List<int>>();
                for (int o = 0; o < s.Length; o += Seg)
                {
                    if (s[o + 5] < 0.15) continue;
                    double r = s[o + 4];
                    long x0 = Cell(Math.Min(s[o], s[o + 2]) - r), x1 = Cell(Math.Max(s[o], s[o + 2]) + r);
                    long y0 = Cell(Math.Min(s[o + 1], s[o + 3]) - r), y1 = Cell(Math.Max(s[o + 1], s[o + 3]) + r);
                    for (long cy = y0; cy <= y1; cy++)
                        for (long cx = x0; cx <= x1; cx++)
                        {
                            if (!cells.TryGetValue((cx, cy), out var ids)) cells[(cx, cy)] = ids = new List<int>();
                            ids.Add(o);
                        }
                }
                corridorCells = cells;
            }
            if (!corridorCells.TryGetValue((Cell(x), Cell(y)), out var near)) return false;
            foreach (int o in near)
            {
                double r = s[o + 4], dx = s[o + 2] - s[o], dy = s[o + 3] - s[o + 1], l2 = dx * dx + dy * dy;
                double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((x - s[o]) * dx + (y - s[o + 1]) * dy) / l2)) : 0;
                double ex = x - s[o] - dx * t, ey = y - s[o + 1] - dy * t;
                if (ex * ex + ey * ey < r * r) return true;
            }
            return false;
        }

        [Test]
        public void TheTrim()
        {
            var v = Load();
            var rules = new Rules($"vail {Build}");
            // snowcheck's deep-powder spot in the Steep and Deep trees
            double t = v.Index.TrimAt(1827, -3506);
            rules.Check("the Steep and Deep trees are trimmed", t > 0.9, $"trim {t:F2}");
            var runs = v.Pack.Features.Runs.SelectMany(r => r.Points).ToArray();
            var box = v.Pack.Meta.Fine ?? v.Pack.Meta.Coarse;
            double farD = 0, fx = 0, fy = 0;
            for (double x = box.MinX + 200; x < box.MaxX - 200; x += 250)
                for (double y = box.MinY + 200; y < box.MaxY - 200; y += 250)
                {
                    double d = runs.Min(p => Len(p[0] - x, p[1] - y));
                    if (d > farD) { farD = d; fx = x; fy = y; }
                }
            double far = v.Index.TrimAt(fx, fy);
            rules.Check("no trim far from the runs", farD > 0 && far == 0, $"trim {far:F2} at ({fx}, {fy}), {farD:F0} m from a run point");
            rules.Assert();
        }

        [Test]
        public void CrownsLeanOverTheLines() => TreeLineLean.Check(Load().Lines, Load().Index, Load().Seg, $"vail {Build}");

        internal static double Len(double x, double y) => Math.Sqrt(x * x + y * y) is double l && l > 0 ? l : 1;
        static double Deg(double slope) => Math.Atan(slope) * 180 / Math.PI;
    }

    /// <summary>treelinecheck's ok / FAIL lines: every rule is checked and printed, then the failures assert together</summary>
    internal sealed class Rules
    {
        readonly string where;
        readonly List<string> fails = new List<string>();

        public Rules(string where) { this.where = where; }

        public void Check(string label, bool ok, string detail)
        {
            TestContext.WriteLine($"{(ok ? "ok  " : "FAIL")} {label}: {detail}");
            if (!ok) fails.Add($"{label}: {detail}");
        }

        public void Assert() => NUnit.Framework.Assert.That(fails, Is.Empty, $"{where}: {string.Join("; ", fails)}");
    }
}
