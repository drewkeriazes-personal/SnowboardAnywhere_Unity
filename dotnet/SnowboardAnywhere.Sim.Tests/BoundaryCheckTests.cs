using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS out of bounds check (game/tools/boundarycheck.mjs, FEAT-305), its Boundary and OutOfBounds half:
    /// on a made-up resort (9 runs, one lift, a road over the bottom edge) the outline is one counter-clockwise ring
    /// about 60 m outside the runs with posts about 12 m apart and a gap at the road, crossings read out and in, a pack
    /// polygon (with a hole) wins, and the dice roll once per crossing outside the cooldown at about 1 in 30. The yeti
    /// egg and Outrun spawn checks (modes/YetiEgg.ts, sim/Outrun.ts) come with U-27. With packs/synth (or SBA_SYNTH_PACK)
    /// it also rolls the synth pack's own rope, as `boundarycheck.mjs packDir` does.
    /// </summary>
    public class BoundaryCheckTests
    {
        static Features resort()
        {
            var f = new Features();
            for (int i = 0; i < 9; i++)
            {
                double x = -400 + i * 100;
                f.Runs.Add(new RunFeature { Name = $"r{i}", Difficulty = "easy", Groomed = true, Points = new[] { new[] { x, 600, 0 }, new[] { x + 20, 0, 0 }, new[] { x, -600, 0.0 } } });
            }
            f.Lifts.Add(new LiftFeature { Name = "L", Type = "chair_lift", Stations = new[] { new[] { 0, -600, 0.0 }, new[] { 0, 600, 0.0 } }, Towers = new double[0][], Cable = new double[0][] });
            f.Roads.Add(new RoadFeature { Name = "road", Kind = "road", Width = 6, Points = new[] { new[] { 0, -900, 0.0 }, new[] { 0, -500, 0.0 } } });
            return f;
        }

        static readonly Box bounds = new Box { MinX = -1500, MinY = -1500, MaxX = 1500, MaxY = 1500 };

        static Features withBoundary(params (string name, double[][] pts)[] rings)
        {
            var f = resort();
            foreach (var (name, pts) in rings) f.Boundary.Add(new BoundaryFeature { Name = name, Points = pts });
            return f;
        }

        static double[][] square(double x0, double y0, double x1, double y1) => new[] { new[] { x0, y0 }, new[] { x1, y0 }, new[] { x1, y1 }, new[] { x0, y1 } };

        [Test]
        public void Outline()
        {
            var sw = Stopwatch.StartNew();
            var b = Boundary.fromFeatures(resort(), bounds);
            check("one ring derived from the runs", b != null && b.source == "runs" && b.rings.Length == 1, $"{b?.rings.Length} rings, {sw.ElapsedMilliseconds} ms");
            var r = b.rings[0];
            int n = r.Length / 2;
            double area = 0, minX = double.PositiveInfinity, maxX = double.NegativeInfinity, minY = double.PositiveInfinity, maxY = double.NegativeInfinity, gapMax = 0, sum = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                area += r[2 * i] * r[2 * j + 1] - r[2 * j] * r[2 * i + 1];
                minX = Math.Min(minX, r[2 * i]); maxX = Math.Max(maxX, r[2 * i]); minY = Math.Min(minY, r[2 * i + 1]); maxY = Math.Max(maxY, r[2 * i + 1]);
                double g = Js.hypot(r[2 * j] - r[2 * i], r[2 * j + 1] - r[2 * i + 1]);
                gapMax = Math.Max(gapMax, Boundary.SPACING - g); sum += g;
            }
            check("the ring runs counter-clockwise (in bounds on the left)", area > 0, $"{f(area / 2, 0)} m2");
            check("the rope sits about 60 m outside the outermost runs", minX > -480 && minX < -430 && maxX > 440 && maxX < 500 && minY > -680 && minY < -630 && maxY > 630 && maxY < 680,
                $"x {f(minX, 0)}..{f(maxX, 0)}, y {f(minY, 0)}..{f(maxY, 0)}");
            check($"posts about {Boundary.SPACING} m apart", Math.Abs(sum / n - Boundary.SPACING) < 0.5 && gapMax < 4, $"mean {f(sum / n)} m; the tightest corner {f(Boundary.SPACING - gapMax, 1)} m");
            int open = b.open[0].Sum(v => v);
            check("the road leaves a gap in the rope", open > 0 && open < 5, $"{open} open spans");
            check("north over the top rope: out (+1)", b.crossing(0, 600, 0, 700) == 1, "");
            check("and back: in (-1)", b.crossing(0, 700, 0, 600) == -1, "");
            check("a move inside: no crossing", b.crossing(-100, 0, 100, 0) == 0, "");
            check("over the road gap: no crossing", b.crossing(0, -640, 0, -700) == 0, "");

            var viaPack = Boundary.fromFeatures(withBoundary(("area", square(-500, -700, 500, 700))), bounds);
            check("the pack's own boundary polygon wins when it has one", viaPack.source == "pack" && viaPack.crossing(0, 690, 0, 710) == 1 && viaPack.crossing(0, 0, 10, 0) == 0, "");
            // a pack polygon with a hole (an enclave): the inner ring, given counter-clockwise like the outer, reads as out of bounds
            var withHole = Boundary.fromFeatures(withBoundary(("area", square(-500, -700, 500, 700)), ("enclave", square(-100, -100, 100, 100))), bounds);
            check("a ring inside the outer one is a hole: into it is out (+1), out of it is back in (-1), the outer rope still out",
                withHole.rings.Length == 2 && withHole.crossing(0, -110, 0, -90) == 1 && withHole.crossing(0, 90, 0, 110) == -1 && withHole.crossing(0, 690, 0, 710) == 1, "");
        }

        /// <summary>inside, then over the top rope northward in 0.1 s steps, then back in</summary>
        static Crossed crossOut(OutOfBounds d, double wait)
        {
            d.update(0, 640, wait); d.update(0, 650, 0.1);
            var res = Crossed.none;
            for (double y = 650; y <= 720; y += 2) { var c = d.update(0, y, 0.05); if (c != Crossed.none) res = c; }
            for (double y = 720; y >= 640; y -= 2) d.update(0, y, 0.05);
            return res;
        }

        [Test]
        public void Dice()
        {
            var b = Boundary.fromFeatures(resort(), bounds);
            var d = new OutOfBounds(b, 1, 7);
            check("odds 1: the first crossing hits", crossOut(d, 10) == Crossed.hit, "");
            check("and the next one, 14 s later, is inside the cooldown (no hit twice in a row)", crossOut(d, 10) == Crossed.@out, "");
            check($"after the {OutOfBounds.COOLDOWN} s cooldown it can hit again", crossOut(d, OutOfBounds.COOLDOWN) == Crossed.hit, "");
            check("rolls once per crossing outside the cooldown", d.rolls == 2 && d.crossings == 3, $"{d.rolls} rolls, {d.crossings} crossings");
            d.update(0, 600, 1);
            check("a teleport over the rope is not a crossing", d.update(0, 900, 0.02) == Crossed.none, "");

            var dd = new OutOfBounds(b, OutOfBounds.ODDS, 12345);
            const int N = 6000;
            for (int i = 0; i < N; i++) crossOut(dd, OutOfBounds.COOLDOWN + 1);
            double rate = (double)dd.hits / dd.rolls;
            check("seed 12345: about 1 in 30 crossings hit", dd.rolls == N && Math.Abs(rate - 1.0 / 30) < 0.008, $"{dd.hits} hits in {dd.rolls} crossings = 1 in {f(1 / rate, 1)}");
        }
        [Test]
        public void SynthPack()
        {
            string dir = Environment.GetEnvironmentVariable("SBA_SYNTH_PACK");
            for (var di = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir == null && di != null; di = di.Parent)
                if (Directory.Exists(Path.Combine(di.FullName, "fixtures"))) dir = Path.Combine(di.FullName, "packs", "synth");
            if (dir == null || !File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir} (or set SBA_SYNTH_PACK)");
            var meta = PackMeta.Parse(File.ReadAllText(Path.Combine(dir, "meta.json")));
            var feats = Features.Parse(File.ReadAllText(Path.Combine(dir, "features.json")));
            var pb = Boundary.fromFeatures(feats, meta.Bounds);
            check($"{meta.Slug}: a rope", pb != null, $"{pb?.rings.Length} rings, {pb?.posts} posts, {f(pb.length / 1000, 1)} km of rope from the {pb?.source}, {pb?.open.Sum(o => o.Sum(v => v))} open spans");
            // walk across every 5th span, out and back, with the default odds and a fixed seed
            var d = new OutOfBounds(pb, OutOfBounds.ODDS, 99);
            int outs = 0;
            for (int ri = 0; ri < pb.rings.Length; ri++)
            {
                var r = pb.rings[ri];
                int k = r.Length / 2;
                for (int i = 0; i < k; i += 5)
                {
                    if (pb.open[ri][i] != 0) continue;
                    int j = (i + 1) % k;
                    double mx = (r[2 * i] + r[2 * j]) / 2, my = (r[2 * i + 1] + r[2 * j + 1]) / 2;
                    double ex = r[2 * j] - r[2 * i], ey = r[2 * j + 1] - r[2 * i + 1], L = Js.hypot(ex, ey), nx = ey / L, ny = -ex / L; // right of the span: out
                    d.update(mx - nx * 5, my - ny * 5, OutOfBounds.COOLDOWN + 1);
                    if (d.update(mx + nx * 5, my + ny * 5, 0.5) != Crossed.none) outs++;
                    d.update(mx - nx * 5, my - ny * 5, 0.5);
                }
            }
            check($"{meta.Slug}: every rope span crossed outward reads out", outs == d.crossings && d.rolls > 50, $"{outs}; {d.hits} hits in {d.rolls} rolls");
        }
    }
}
