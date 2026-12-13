using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The rules of TS tools/standcheck.mjs over <see cref="Stands.Generate"/>, each with its own limit: no pack, a made-up
    /// 1 km stand image. The west half is a closed stand (chance 0.9) of 15 m spruce, a 40 m open run strip down the middle,
    /// the east half a glade-density stand (0.3) of 22 m fir, on a 30 degree plane rising to the north.
    /// </summary>
    public class StandCheckTests
    {
        const int Size = 250;
        const double Res = 4, MinX = 2000, MinY = -1000, ZBase = 2300, ZScale = 32, HStep = 0.25;
        static readonly double Tan30 = Math.Tan(30 * Math.PI / 180);
        static readonly PackContract Contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);
        static SpeciesRule Species => Contract.Species;

        static double Ground(double y) => 2800 + Tan30 * (y - MinY);
        static double ChanceAt(int j) => j < 115 ? 0.9 : j < 125 ? 0 : 0.3;
        static int Round(double v) => (int)Math.Floor(v + 0.5);

        /// <summary>the stand image; widthByte is the lower half's B in the west (0: no width factors)</summary>
        static StandGrid Grid(int widthByte, out double expected)
        {
            var px = new byte[Size * Size * 2 * 4];
            expected = 0;
            for (int i = 0; i < Size; i++)
                for (int j = 0; j < Size; j++)
                {
                    int o = (i * Size + j) * 4, chance = Round(ChanceAt(j) * 255);
                    px[o] = (byte)chance; px[o + 1] = (byte)Round((j < 125 ? 15 : 22) / HStep);
                    px[o + 2] = (byte)(j < 125 ? 0 : 3); px[o + 3] = 255;
                    expected += chance / 255.0;
                    double y = MinY + Size * Res - (i + 0.5) * Res;
                    int q = Round((Ground(y) - ZBase) * ZScale), ob = ((Size + i) * Size + j) * 4;
                    px[ob] = (byte)(q >> 8); px[ob + 1] = (byte)(q & 255); px[ob + 2] = (byte)(j < 125 ? widthByte : 0); px[ob + 3] = 255;
                }
            return new StandGrid { Px = px, Size = Size, Res = Res, MinX = MinX, MinY = MinY, ZBase = ZBase, ZScale = ZScale,
                HStep = HStep };
        }

        static StandGrid Plain() => Grid(0, out _);

        /// <summary>a pack's crown widths block (TS standcheck's cw), through the same parse the game reads it with</summary>
        static CrownWidths Widths(string widen)
        {
            var meta = PackMeta.Parse("{\"zRange\": [0, 1], \"instances\": {\"crownWidths\": {\"open\": 0.16, \"cover\": [0.1, 0.5], "
                + $"\"jitter\": 0.35, \"widen\": [{widen}], \"k\": [1, 1, 1, 1, 1, 1, 1, 1, 1, 1]}}}}}}");
            return CrownWidths.Of(meta, Contract.WidthStep);
        }

        static float[] Gen(StandGrid g, double density, CrownWidths w = null, bool clumps = true) =>
            Stands.Generate(g, density, Species, w, null, clumps);

        [Test]
        public void StemCountFollowsTheChance()
        {
            var g = Grid(0, out double expected);
            int n = Gen(g, 1).Length / 6;
            Assert.That(Math.Abs(n - expected) / expected, Is.LessThan(0.03), $"{n} stems, {expected:F0} expected");
        }

        [Test]
        public void TheSameStemsEveryTime() => Assert.That(Gen(Plain(), 1), Is.EqualTo(Gen(Plain(), 1)));

        [Test]
        public void ALowerDensityIsASubset()
        {
            var g = Plain();
            float[] full = Gen(g, 1), half = Gen(g, 0.5);
            static string Key(float[] a, int i) => $"{a[i * 6]:F3},{a[i * 6 + 1]:F3}";
            var set = new HashSet<string>(Enumerable.Range(0, full.Length / 6).Select(i => Key(full, i)));
            int nh = half.Length / 6, inFull = Enumerable.Range(0, nh).Count(i => set.Contains(Key(half, i)));
            double share = nh / (double)(full.Length / 6);
            Assert.That(inFull, Is.EqualTo(nh), "every stem at 0.5 is also drawn at 1");
            Assert.That(Math.Abs(share - 0.5), Is.LessThan(0.03), $"{nh} stems at 0.5 ({share * 100:F1} %)");
        }

        /// <summary>on the grid and off the open strip, at the stand's height (0.75 to 1 times it) and species, on the ground</summary>
        [Test]
        public void StemsStayInTheirStandAtItsHeightAndSpecies()
        {
            var full = Gen(Plain(), 1);
            int outside = 0, onRun = 0, badH = 0, badSp = 0;
            double zErr = 0;
            for (int b = 0; b < full.Length; b += 6)
            {
                double x = full[b], y = full[b + 1];
                int j = (int)Math.Floor((x - MinX) / Res), r = (int)Math.Floor((MinY + Size * Res - y) / Res);
                if (j < 0 || j >= Size || r < 0 || r >= Size) { outside++; continue; }
                if (j >= 115 && j < 125) onRun++;
                double h = j < 125 ? 15 : 22;
                if (full[b + 3] < 0.75 * h - 0.2 || full[b + 3] > h + 0.2) badH++;
                if (full[b + 5] != (j < 125 ? 0 : 3) || full[b + 4] != 0) badSp++;
                zErr = Math.Max(zErr, Math.Abs(full[b + 2] - Ground(y)));
            }
            Assert.That((outside, onRun), Is.EqualTo((0, 0)), "stems stay in their cell, off the open strip");
            Assert.That((badH, badSp), Is.EqualTo((0, 0)), "height and species (crown 0) from the stand");
            Assert.That(zErr, Is.LessThan(0.05), "ground height interpolated within 5 cm on a 30 degree plane");
        }

        [Test]
        public void DensityZeroDrawsNothing() => Assert.That(Gen(Plain(), 0), Is.Empty);

        /// <summary>
        /// A pack with crown widths: the stems are the same; a widened stem's crown is the species radius times the cell's
        /// factor (B / widthStep, 1.4 in the west) times its own draw (mean 1, within the jitter); a cell with no factor byte
        /// reads 1; a species that does not widen keeps the factor and takes no draw; without widths the crown stays 0.
        /// </summary>
        [Test]
        public void CrownWidthsWidenEachStem()
        {
            var g = Plain();
            var gW = Grid((int)Math.Round(1.4 * Contract.WidthStep), out _);
            float[] full = Gen(g, 1), wide = Gen(gW, 1, Widths("0, 3, 5, 9")), noDraw = Gen(gW, 1, Widths("3"));
            Assert.That(wide.Length, Is.EqualTo(full.Length), "crown widths keep the same stems");
            for (int i = 0; i < full.Length; i++) if (i % 6 != 4) Assert.That(wide[i], Is.EqualTo(full[i]), $"stem field {i}");
            double spr = Species.CrownRatio[0], fir = Species.CrownRatio[3], sum = 0, lo = double.PositiveInfinity, hi = 0;
            int n = 0, eastOff = 0, noDrawOff = 0;
            for (int b = 0; b < wide.Length; b += 6)
            {
                bool west = wide[b + 5] == 0;
                double k = wide[b + 4] / ((west ? spr : fir) * wide[b + 3]);
                if (west)
                {
                    double d = k / 1.4;
                    sum += d; n++; lo = Math.Min(lo, d); hi = Math.Max(hi, d);
                    if (Math.Abs(noDraw[b + 4] / (spr * noDraw[b + 3]) - 1.4) > 1e-3) noDrawOff++;
                }
                else if (k < 0.65 - 1e-3 || k > 1.35 + 1e-3) eastOff++;
            }
            Assert.That(n, Is.GreaterThan(0));
            Assert.That(Math.Abs(sum / n - 1), Is.LessThan(0.02), $"west draw mean {sum / n:F3} on factor 1.4");
            Assert.That(lo >= 0.65 - 1e-3 && hi <= 1.35 + 1e-3, $"west draws {lo:F3} to {hi:F3}, the jitter is 0.35");
            Assert.That((eastOff, noDrawOff), Is.EqualTo((0, 0)), "no factor byte reads 1; a non-widening species takes no draw");
            var plainW = Gen(gW, 1);
            for (int i = 4; i < plainW.Length; i += 6) Assert.That(plainW[i], Is.EqualTo(0f), "without crown widths the crown stays 0");
        }

        /// <summary>the stems (x, y pairs) whose x is in [x0, x1], 20 m in from the cell's north and south edges</summary>
        static List<double> Part(float[] a, double x0, double x1)
        {
            var o = new List<double>();
            for (int i = 0; i < a.Length; i += 6)
                if (a[i] > x0 && a[i] < x1 && a[i + 1] > MinY + 20 && a[i + 1] < MinY + Size * Res - 20) { o.Add(a[i]); o.Add(a[i + 1]); }
            return o;
        }

        /// <summary>counts in 12 m squares: their variance over their mean (about 1 for an even scatter)</summary>
        static double QuadratVmr(List<double> pts)
        {
            const double Q = 12;
            var m = new Dictionary<(double, double), int>();
            for (int i = 0; i < pts.Count; i += 2)
            {
                var k = (Math.Floor(pts[i] / Q), Math.Floor(pts[i + 1] / Q));
                m[k] = m.TryGetValue(k, out int c) ? c + 1 : 1;
            }
            double nq = Math.Floor(440 / Q) * Math.Floor((Size * Res - 40) / Q), mean = pts.Count / 2 / nq;
            double var = (m.Values.Sum(v => (v - mean) * (v - mean)) + (nq - m.Count) * mean * mean) / nq;
            return var / mean;
        }

        static Dictionary<(double, double), List<int>> Cells4(List<double> pts)
        {
            var m = new Dictionary<(double, double), List<int>>();
            for (int i = 0; i < pts.Count; i += 2)
            {
                var k = (Math.Floor(pts[i] / 4), Math.Floor(pts[i + 1] / 4));
                if (!m.TryGetValue(k, out var l)) m[k] = l = new List<int>();
                l.Add(i);
            }
            return m;
        }

        static double NearestMean(List<double> pts)
        {
            var m = Cells4(pts);
            double sum = 0;
            int n = 0;
            for (int i = 0; i < pts.Count; i += 2)
            {
                double best = double.PositiveInfinity, cx = Math.Floor(pts[i] / 4), cy = Math.Floor(pts[i + 1] / 4);
                for (int r = 1; r <= 4 && double.IsPositiveInfinity(best); r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (m.TryGetValue((cx + dx, cy + dy), out var l))
                                foreach (int j in l) if (j != i) best = Math.Min(best, Geom(pts[j] - pts[i], pts[j + 1] - pts[i + 1]));
                if (!double.IsPositiveInfinity(best)) { sum += best; n++; }
            }
            return sum / n;
        }

        static double Geom(double x, double y) => Math.Sqrt(x * x + y * y);

        /// <summary>the mean free path (m, up to 60) from 400 fixed starts in the east stand along (dx, dy), past stems 0.6 m
        /// round</summary>
        static double FreePath(List<double> pts, double dx, double dy)
        {
            var m = Cells4(pts);
            double sum = 0;
            for (int k = 0; k < 400; k++)
            {
                double x = MinX + 560 + (k * 7919 % 400), y = MinY + 120 + ((long)k * 104729 % 760), d = 0;
                for (; d < 60; d += 0.5, x += dx * 0.5, y += dy * 0.5)
                {
                    bool hit = false;
                    for (int gx = -1; gx <= 1 && !hit; gx++)
                        for (int gy = -1; gy <= 1 && !hit; gy++)
                            if (m.TryGetValue((Math.Floor(x / 4) + gx, Math.Floor(y / 4) + gy), out var l))
                                foreach (int j in l) if (Geom(pts[j] - x, pts[j + 1] - y) < 0.6) { hit = true; break; }
                    if (hit) break;
                }
                sum += d;
            }
            return sum / 400;
        }

        /// <summary>
        /// The glade-density east stand clumps (variance over mean of 12 m square counts over 1.3 and twice the even
        /// scatter's), keeps glade spacing (mean nearest neighbour 3 to 10 m), and has longer free paths down the fall line
        /// (south: the plane rises north) than the even scatter, and than across, by 5 %.
        /// </summary>
        [Test]
        public void GladeStemsClumpWithGapsDownTheFallLine()
        {
            var g = Plain();
            var clumped = Part(Gen(g, 1), MinX + 520, MinX + Size * Res - 20);
            var even = Part(Gen(g, 1, null, false), MinX + 520, MinX + Size * Res - 20);
            double vC = QuadratVmr(clumped), vE = QuadratVmr(even), nn = NearestMean(clumped);
            double fpC = FreePath(clumped, 0, -1), fpE = FreePath(even, 0, -1), fpX = FreePath(clumped, 1, 0);
            Assert.That(vC > 1.3 && vC > 2 * vE, $"glade stems clump: variance / mean {vC:F2} clumped, {vE:F2} even");
            Assert.That(nn, Is.InRange(3.0, 10.0), "glade spacing in the gladed band (mean nearest neighbour, m)");
            Assert.That(fpC > fpE * 1.05 && fpC > fpX * 1.05, $"free paths: down {fpC:F1} m clumped vs {fpE:F1} m even, across {fpX:F1} m");
        }

        /// <summary>the closed west stand has no room to add stems to a clump: the same count as the even scatter, but clumped
        /// (1.5 x)</summary>
        [Test]
        public void AClosedStandKeepsItsCountAndClumpsByMovingItsStems()
        {
            var g = Plain();
            float[] full = Gen(g, 1), even = Gen(g, 1, null, false);
            static int West(float[] a) { int k = 0; for (int i = 0; i < a.Length; i += 6) if (a[i] < MinX + 460) k++; return k; }
            double wv = QuadratVmr(Part(full, MinX + 20, MinX + 440)), wvE = QuadratVmr(Part(even, MinX + 20, MinX + 440));
            Assert.That(West(full), Is.EqualTo(West(even)), "the same count");
            Assert.That(wv, Is.GreaterThan(wvE * 1.5), $"variance / mean {wv:F2} clumped, {wvE:F2} even");
        }
    }
}
