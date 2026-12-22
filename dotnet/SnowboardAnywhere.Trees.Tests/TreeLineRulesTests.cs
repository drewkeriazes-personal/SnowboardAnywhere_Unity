using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The rules of TS tools/treelinecheck.mjs that need no pack, so they run in CI: a line cutting back and forth piles each
    /// bend on its outside, the snow on a line, the trim's reach and the stand gate, and the crown lean over a made-up glade.
    /// </summary>
    public class TreeLineRulesTests
    {
        /// <summary>a full-strength line cutting back and forth: a 10 m sine over 60 m, a point every 3 m</summary>
        static BakedTreeLines Zigzag()
        {
            var w = new List<double>();
            for (int x = 0; x <= 600; x += 3) w.AddRange(new[] { x, 10 * Math.Sin(2 * Math.PI * x / 60), 1.7, 1 });
            return new BakedTreeLines { Step = 3, Lines = new[] { new BakedTreeLine { P = w.ToArray() } } };
        }

        [Test]
        public void ALineCuttingBackAndForthPilesEachBendOnItsOutside()
        {
            var zig = new TreeLines(new List<RunFeature>(), Zigzag());
            double zigMax = 0;
            int wrong = 0, bends = 0, piled = 0;
            for (int k = 1; k < 19; k++)
            {
                // the apex of bend k: its outside is away from the bend's centre (+y at a crest, -y in a trough)
                double x = 15 + 30 * (k - 1), yc = 10 * Math.Sin(2 * Math.PI * x / 60), outSide = yc > 0 ? 1 : -1, hi = 0, lo = 0;
                for (double d = 2.5; d < 6; d += 0.1)
                {
                    hi = Math.Max(hi, zig.trenchAt(x, yc + outSide * d));
                    lo = Math.Max(lo, zig.trenchAt(x, yc - outSide * d));
                }
                bends++;
                if (hi > 0.25) piled++;
                if (lo > 0.15 + 1e-6) wrong++;
                zigMax = Math.Max(zigMax, hi);
            }
            var rules = new Rules("zig-zag line");
            rules.Check("a line cutting back and forth piles each bend on its outside",
                piled > bends / 2 && wrong == 0 && zigMax <= TreeLines.PILE_CAP + 1e-6,
                $"{piled} of {bends} bends with a pile over 25 cm on the outside, {wrong} with more than the berm inside, "
                + $"the biggest {zigMax:F2} m");
            rules.Assert();
        }

        /// <summary>the zig-zag with a straight line `gap` m above its crests (its rim 2.8 m from its centre)</summary>
        static BakedTreeLines ZigzagBesideALine(double gap)
        {
            var straight = new List<double>();
            for (int x = -30; x <= 630; x += 3) straight.AddRange(new[] { x, 10 + gap, 1.7, 1 });
            var zig = Zigzag().Lines[0];
            return new BakedTreeLines { Step = 3, Lines = new[] { zig, new BakedTreeLine { P = straight.ToArray() } } };
        }

        /// <summary>the highest snow from 2.5 to 6 m out of bend k's apex, on its outside (+1) or its inside (-1)</summary>
        static double BendSide(TreeLines tl, int k, int side)
        {
            double x = 15 + 30 * (k - 1), yc = 10 * Math.Sin(2 * Math.PI * x / 60), outSide = yc > 0 ? 1 : -1, hi = 0;
            for (double d = 2.5; d < 6; d += 0.1) hi = Math.Max(hi, tl.trenchAt(x, yc + side * outSide * d));
            return hi;
        }

        /// <summary>the steepest 0.1 m step, as a slope, over a 0.1 m grid of the box, where the snow is above where it fell</summary>
        static double Steepest(TreeLines tl, double x0, double x1, double y0, double y1)
        {
            double g = 0;
            for (double x = x0; x < x1; x += 0.1)
                for (double y = y0; y < y1; y += 0.1)
                {
                    double z = tl.trenchAt(x, y), zx = tl.trenchAt(x + 0.1, y), zy = tl.trenchAt(x, y + 0.1);
                    if (z > 0 && zx > 0) g = Math.Max(g, Math.Abs(zx - z) / 0.1);
                    if (z > 0 && zy > 0) g = Math.Max(g, Math.Abs(zy - z) / 0.1);
                }
            return g;
        }

        [Test]
        public void APileGetsOnlyTheRoomBeforeTheNextLine()
        {
            // 6 m from the crests to the next line: its rim is 3.2 m out, inside the crests' berm, so no pile there
            var close = new TreeLines(new List<RunFeature>(), ZigzagBesideALine(6));
            var alone = new TreeLines(new List<RunFeature>(), Zigzag());
            int crests = 0, crestPiled = 0, troughs = 0, troughSame = 0;
            for (int k = 1; k < 19; k++)
            {
                bool crest = 10 * Math.Sin(2 * Math.PI * (15 + 30 * (k - 1)) / 60) > 0;
                if (crest) { crests++; if (BendSide(close, k, 1) > 0.15 + 1e-6) crestPiled++; }
                else { troughs++; if (BendSide(close, k, 1) == BendSide(alone, k, 1)) troughSame++; }
            }
            double steep = Steepest(close, 0, 600, 5, 16);
            var rules = new Rules("a zig-zag line 6 m below a straight one");
            rules.Check("no pile where the next line's trench is in its way", crestPiled == 0,
                $"{crestPiled} of {crests} crests piled over the berm toward the next line");
            rules.Check("the bends away from the next line keep their piles", troughSame == troughs,
                $"{troughSame} of {troughs} troughs as on the line alone");
            rules.Check("between the lines the snow eases up, never a wall", steep < Math.Tan(40 * Math.PI / 180),
                $"steepest step {Math.Atan(steep) * 180 / Math.PI:F0} degrees");
            rules.Assert();
        }

        [Test]
        public void APileHandsOverRoundEachBend()
        {
            // past a segment's end its pile is measured round the end point; beside the next segment that one's pile takes over
            var tl = new TreeLines(new List<RunFeature>(), Zigzag());
            double steep = Steepest(tl, 0, 600, -16, 16);
            var rules = new Rules("zig-zag line");
            rules.Check("round the bends the piles ease up, never a wall", steep < Math.Tan(40 * Math.PI / 180),
                $"steepest step {Math.Atan(steep) * 180 / Math.PI:F0} degrees");
            rules.Assert();
        }

        [Test]
        public void TheSnowOnALine()
        {
            // under the trees on a 25 degree north face at 1 pm, on a line (worn 1) and beside it (worn 0)
            var n = new[] { 0, Math.Sin(25 * Math.PI / 180), Math.Cos(25 * Math.PI / 180) };
            SurfaceInfo Surf(double worn) => new SurfaceInfo { Canopy = 0.7, Worn = worn };
            SnowWorld World() => new SnowWorld { zLow = 2500, zHigh = 3500 };
            var on = SnowConditions.snowAt(Surf(1), n, 3200, World(), new SnowState());
            var off = SnowConditions.snowAt(Surf(0), n, 3200, World(), new SnowState());
            var stormWorld = World();
            stormWorld.storm = 1; stormWorld.newSnow = 0.6;
            var storm = SnowConditions.snowAt(Surf(1), n, 3200, stormWorld, new SnowState());
            var rules = new Rules("a 25 degree north face under the trees");
            rules.Check("the line is tracked, beside it is powder", on.kind == SnowKind.chop && off.kind == SnowKind.powder,
                $"on the line {on.kind} (chop {on.chop:F2}), beside it {off.kind} (powder {off.powder:F2})");
            rules.Check("the line is shallower than the powder", on.depth < off.depth * 0.6,
                $"{on.depth * 100:F0} cm vs {off.depth * 100:F0} cm");
            rules.Check("a storm softens the line", storm.chop < on.chop, $"chop {storm.chop:F2} in a storm vs {on.chop:F2}");
            rules.Assert();
        }

        [Test]
        public void TheTrimReachesTheDrawnCrown()
        {
            // the puffs see the crown the shader draws: a bare trunk sheds nothing at body height, an untrimmed tree all of it
            double bareBody = new[] { 0.3, 0.9, 1.6, 2.4 }.Max(y => TrimLean.TrimReach(1, 1, 1, 18, y));
            double fullBody = new[] { 0.3, 0.9, 1.6 }.Min(y => TrimLean.TrimReach(0, 0, 1, 18, y));
            double bush = TrimLean.TrimReach(1, 0, 1, 18, 4.8);
            var rules = new Rules("an 18 m tree");
            rules.Check("a bare-trimmed trunk has no needled crown at body height (no puffs from boughs that are not drawn)", bareBody == 0,
                $"reach {bareBody:F2} of the crown from 0.3 to 2.4 m");
            rules.Check("an untrimmed tree keeps its whole crown, a trimmed one grows out over its trim line", fullBody == 1 && bush > 1.2,
                $"untrimmed {fullBody:F2}, 0.6 m over the line {bush:F2}");
            rules.Check("only closed stands are trimmed", TrimLean.StandGate(0.05) == 0 && TrimLean.StandGate(0.5) == 1,
                $"gate {TrimLean.StandGate(0.05)} at 5 % crown cover, {TrimLean.StandGate(0.5)} at 50 %");
            rules.Assert();
        }
    }

    /// <summary>
    /// treelinecheck's crown lean rules: a 15 m spruce (crown radius 1.95 m) trimmed on the rim of every 7th strong segment,
    /// 1.5 m past its half-width. The shader's stretch is written out here as TreeNear's LeanCrown draws it (without its core
    /// taper), so the puffs' inverse of it (TrimLean.DrawnRadius) is checked against the drawn crown, not against itself.
    /// </summary>
    internal static class TreeLineLean
    {
        // the shader's lean (TrimLean's LEAN: RISE m over which the lean grows in, CROWN share of the crown radius)
        const double Rise = 3.0, Crown = 0.5, CR = 1.95, H = 15;

        static double Smooth(double a, double b, double v)
        {
            double t = Math.Min(1, Math.Max(0, (v - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>a pack offset (px, py) from the trunk as the shader moves it: into the instance's frame, stretched, back</summary>
        static (double x, double y) Stretch(float[] trim, float[] lean, double yaw, double y0, double y, double px, double py)
        {
            var staged = new float[4];
            TrimLean.StageTrim(trim, lean, 0, yaw, staged, 0);
            double ca = Math.Cos(yaw), sa = Math.Sin(yaw), wx = px, wz = -py;
            double lx = ca * wx - sa * wz, lz = sa * wx + ca * wz;
            double L = Math.Sqrt(staged[2] * (double)staged[2] + staged[3] * (double)staged[3]), ux = staged[2] / L, uz = staged[3] / L;
            double g = Smooth(y0, y0 + Rise, y), f = lx * ux + lz * uz;
            if (g > 0 && f > 0) { double m = Math.Min(f * L / (Crown * CR), L) * g; lx += ux * m; lz += uz * m; }
            return (ca * lx + sa * lz, -(-sa * lx + ca * lz));
        }

        public static void Check(TreeLines tl, TreeLineIndex index, float[] s, string where)
        {
            var nar = new List<double>(); var wide = new List<double>(); var low = new List<string>(); var inv = new List<double>();
            var hit = new double[5];
            const int seg = TreeLineCheckTests.Seg;
            for (int i = 0; i < s.Length / seg; i += 7)
            {
                int o = i * seg;
                double hw = s[o + 4], str = s[o + 5];
                if (str < 0.5) continue;
                double mx = (s[o] + s[o + 2]) / 2.0, my = (s[o + 1] + s[o + 3]) / 2.0;
                double l = TreeLineCheckTests.Len(s[o + 2] - s[o], s[o + 3] - s[o + 1]);
                double x = mx - (s[o + 3] - s[o + 1]) / l * (hw + 1.5), y = my + (s[o + 2] - s[o]) / l * (hw + 1.5);
                if (tl.trenchAt(x, y) < -0.05) continue; // in another line's trench
                var tr = new float[3];
                TrimLean.TreeTrim(1, 1, x, y, tr, 0);
                var ln = TrimLean.LineCanopy(index, x, y, CR, tr, 0, null, 1, hit);
                double reach = ln != null ? ln[1] : 0;
                if (hw < 1.3 && str < 0.75) nar.Add(reach); else if (hw > 1.8 && str > 0.95) wide.Add(reach);
                if (ln == null) continue;
                double y0 = TrimLean.LeanFrom(tr, 0, H), tx = Math.Cos(ln[0]), ty = -Math.Sin(ln[0]);
                // toward the line, below where the reach starts, the crown is the trim's alone
                foreach (double yy in new[] { 0.3, 0.9, 1.6, 2.1, 3.5, 4.5 })
                {
                    double r = CR * 0.9, trimmed = r * TrimLean.TrimReach(tr[0], (int)tr[1], tr[2], H, yy);
                    double dr = TrimLean.DrawnRadius(tr, ln, 0, H, CR, yy, r, tx, ty);
                    if (yy <= y0 && Math.Abs(dr - trimmed) > 1e-6) low.Add($"{yy} m: {trimmed:F2} -> {dr:F2}");
                }
                // round the crown at 4 and 7 m, at a seeded yaw: toward each stretched edge point the puffs see the crown end there
                double yaw = (i * 2.399) % (2 * Math.PI);
                foreach (double yy in new[] { 4.0, 7.0 })
                {
                    double r = CR * 0.6, rt = r * TrimLean.TrimReach(tr[0], (int)tr[1], tr[2], H, yy);
                    for (int a = 0; a < 16; a++)
                    {
                        var (qx, qy) = Stretch(tr, ln, yaw, y0, yy, rt * Math.Cos(a * Math.PI / 8), rt * Math.Sin(a * Math.PI / 8));
                        inv.Add(Math.Abs(TrimLean.DrawnRadius(tr, ln, 0, H, CR, yy, r, qx, qy) - Math.Sqrt(qx * qx + qy * qy)));
                    }
                }
            }
            double Mean(List<double> v) => v.Count > 0 ? v.Average() : 0;
            double leaned = nar.Count(v => v > 0.5) / (double)Math.Max(1, nar.Count), miss = inv.Count > 0 ? inv.Max() : 0;
            var rules = new Rules(where);
            rules.Check("the crowns on a narrow line's rim reach in over it", nar.Count > 20 && leaned > 0.9,
                $"{leaned * 100:F0} % of {nar.Count} rim trees on narrow lines reach in, {Mean(nar):F2} m on average");
            rules.Check("the wide, strong lines near the run stay more open", wide.Count > 20 && Mean(wide) < Mean(nar) * 0.7,
                $"{Mean(wide):F2} m on average over {wide.Count} rim trees on them, {Mean(nar):F2} m on the narrow lines");
            rules.Check("nothing new reaches over the line below where the reach starts (the view down the line)",
                low.Count == 0, low.Count > 0 ? string.Join("; ", low.Take(3)) : "the trim alone up to there");
            rules.Check("the puffs' crown is the shader's stretched crown", inv.Count > 0 && miss < 1e-3,
                $"the largest miss {miss:F4} m over {inv.Count} points");
            rules.Assert();
        }
    }
}
