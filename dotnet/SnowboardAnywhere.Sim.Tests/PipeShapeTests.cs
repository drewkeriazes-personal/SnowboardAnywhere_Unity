using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The halfpipe's shape, its unrolled sheet, and the snow built up round it.</summary>
    public class PipeShapeTests
    {
        const double Hill = 18;

        static PipeShape Pipe(PipeSpec spec = null, double heading = 0.6) => PipeShape.Build(spec ?? PipeSpec.Superpipe, 3, 20, 100, heading, Hill);

        [Test]
        public void TheSuperpipeIsTheCardsSize()
        {
            var p = Pipe();
            var lip = p.At(p.LipU);
            TestContext.WriteLine($"lip at u {f(p.LipU)} m: across {f(lip.Across, 3)}, up {f(lip.Height, 3)}, {f(lip.Wall / D)} deg; "
                + $"radius {f(1 / p.At(2.01).Curve)} m at the bottom, {f(1 / lip.Curve)} at the lip");
            Assert.That(lip.Height, Is.EqualTo(6.7).Within(1e-9), "the wall");
            Assert.That(2 * lip.Across, Is.EqualTo(20).Within(1e-9), "lip to lip");
            Assert.That(lip.Wall / D, Is.EqualTo(83).Within(1e-6), "short of vertical");
            Assert.That(p.At(-p.LipU).Wall, Is.EqualTo(-lip.Wall), "the left wall is the right one's mirror");
            Assert.That(p.At(1.9).Height, Is.EqualTo(0), "the flat");
        }

        /// <summary>the sheet does not stretch: a short step on it is as long in the world, and moves along the frame</summary>
        [Test]
        public void TheSheetUnrollsWithoutStretching()
        {
            var p = Pipe();
            const double e = 1e-3;
            double worst = 0;
            for (double u = -p.LipU + 0.01; u < p.LipU - 0.01; u += 0.137)
            {
                var c = p.At(u); var c2 = p.At(u + e);
                p.Point(30, c.Across, c.Height, out double x, out double y, out double z);
                p.Point(30 + e, c2.Across, c2.Height, out double x2, out double y2, out double z2);
                var fr = p.FrameAt(c);
                double across = fr.Across(x2 - x, y2 - y, z2 - z) / e, down = fr.Down(x2 - x, y2 - y, z2 - z) / e;
                worst = Math.Max(worst, Math.Max(Math.Abs(across - 1), Math.Abs(down - 1)));
                Assert.That(p.SheetAt(x, y, out double s, out double back), $"on the pipe at u {u}");
                Assert.That((s, back), Is.EqualTo((30.0, u)).Using<(double, double)>((a, b) => Math.Abs(a.Item1 - b.Item1) < 1e-6 && Math.Abs(a.Item2 - b.Item2) < 1e-3));
            }
            TestContext.WriteLine($"worst stretch {worst:E1}");
            Assert.That(worst, Is.LessThan(0.01));
        }

        [Test]
        public void AYawGoesToTheSheetAndBack()
        {
            var p = Pipe();
            foreach (double u in new[] { 0.0, 5, -9, p.LipU })
                for (double yaw = -3; yaw <= 3; yaw += 0.25)
                {
                    var fr = p.FrameAt(p.At(u));
                    Assert.That(wrap(fr.FromDrawn(fr.ToDrawn(yaw)) - yaw), Is.EqualTo(0).Within(1e-9), $"as drawn, u {u}");
                    Assert.That(wrap(fr.FromMap(fr.ToMap(yaw)) - yaw), Is.EqualTo(0).Within(1e-9), $"over the map, u {u}");
                }
        }

        static ParkPlane Ground(PipeShape p, bool drawn, Func<double, double, double> bumps = null)
        {
            double t = Math.Tan(Hill * D), sh = Math.Sin(p.Heading), ch = Math.Cos(p.Heading);
            double H(double x, double y) => p.Z - t * ((x - p.X) * sh + (y - p.Y) * ch) + (bumps?.Invoke(x, y) ?? 0);
            var g = new ParkPlane(H, (x, y) => (-t * sh, -t * ch)) { Edits = new TerrainEdits() };
            g.Edits.Add(new PipeSnow(p, H, drawn));
            return g;
        }

        [Test]
        public void TheRiddenSnowIsThePipeAndTheDrawnSnowIsUnderIt()
        {
            var p = Pipe();
            // whole-metre bumps, which the levelled hill takes out exactly at the samples it is made from
            double Bumps(double x, double y) => 0.3 * Math.Sin(x) * Math.Cos(y);
            var ridden = Ground(p, false); var bumpy = Ground(p, false, Bumps); var drawn = Ground(p, true);
            double off = 0, tilt = 0;
            for (double s = 3; s < p.Length - 3; s += 7.3)
                for (double u = -p.LipU + 0.05; u < p.LipU; u += 0.31)
                {
                    var c = p.At(u);
                    p.Point(s, c.Across, c.Height, out double x, out double y, out double z);
                    off = Math.Max(off, Math.Abs(ridden.groundHeight(x, y) - z));
                    var n = ridden.groundNormal(x, y);
                    var fr = p.FrameAt(c);
                    tilt = Math.Max(tilt, Math.Abs(n[0] * fr.Nx + n[1] * fr.Ny + n[2] * fr.Nz - 1));
                    Assert.That(drawn.groundHeight(x, y), Is.LessThan(z - 0.3), $"the drawn snow stays under the mesh at s {s:F0} u {u:F1}");
                }
            p.Point(40, 0, 0, out double fx, out double fy, out _);
            double bx = Math.Round(fx), by = Math.Round(fy);
            TestContext.WriteLine($"ridden snow off the pipe by at most {off:E1} m, its normal by {tilt:E1}");
            Assert.That(off, Is.LessThan(1e-3));
            Assert.That(tilt, Is.LessThan(1e-3));
            Assert.That(bumpy.groundHeight(bx, by), Is.EqualTo(ridden.groundHeight(bx, by)).Within(1e-9), "bumps are levelled under it");
        }

        [Test]
        public void TheEndsAreOpenAndTheSnowFarOffIsUntouched()
        {
            var p = Pipe();
            var g = Ground(p, false);
            var plain = Ground(p, false); plain.Edits = null;
            foreach (double s in new[] { -3.0, -0.01, 0.01, p.Length - 0.01, p.Length + 0.01, p.Length + 3 })
            {
                p.Point(s, 0, 0, out double x, out double y, out double z);
                Assert.That(g.groundHeight(x, y), Is.EqualTo(z).Within(1e-6), $"the flat is the hill at s {s}");
            }
            p.Point(50, 45, 0, out double ox, out double oy, out _);
            Assert.That(g.groundHeight(ox, oy), Is.EqualTo(plain.groundHeight(ox, oy)));
        }

        /// <summary>the pipe's own plane, and a hill in it: `rise` over the plane at plan metres along and across</summary>
        static (PipeSnow ridden, PipeSnow drawn, Func<double, double, double> hill) On(PipeShape p, Func<double, double, double> rise)
        {
            double Hill(double x, double y)
            {
                p.Plan(x, y, out double along, out double across);
                return p.Z - along * p.SinPitch / p.CosPitch + rise(along, across);
            }
            return (new PipeSnow(p, Hill), new PipeSnow(p, Hill, drawn: true), Hill);
        }

        static double At(PipeShape p, PipeSnow snow, double along, double across)
        {
            p.FromPlan(along, across, out double dx, out double dy);
            return snow.Height(p.X + dx, p.Y + dy) - (p.Z - along * p.SinPitch / p.CosPitch);
        }

        [Test]
        public void OnAnEvenHillABankRunsDownFromEachDeck()
        {
            var p = Pipe(heading: 0);
            var (snow, _, _) = On(p, (along, across) => 0);
            double deck = p.HalfWidth + PipeSnow.Deck, full = p.Spec.Wall / p.CosPitch;
            foreach (double side in new[] { -1.0, 1 })
                foreach (double past in new[] { 0.0, 2, 5, 9 })
                    Assert.That(At(p, snow, 70, side * (deck + past)), Is.EqualTo(Math.Max(0, full - past * PipeSnow.Bank / p.CosPitch)).Within(1e-6),
                        $"{past} m past the deck");
        }

        [Test]
        public void ATrenchKeepsItsSidesAndGetsNoMoat()
        {
            var p = Pipe(heading: 0);
            // a trench whose left side stands 3 m over the deck and whose right side stays 3 m under it
            double deck = p.HalfWidth + PipeSnow.Deck, full = p.Spec.Wall / p.CosPitch;
            var (snow, _, _) = On(p, (along, across) => across < -deck ? full + 3 : across > deck ? full - 3 : 0);
            for (double past = 0; past <= 12; past += 0.5)
            {
                double reach = past * PipeSnow.Bank / p.CosPitch;
                if (past != 0) // the trench's own step is there, over a metre
                    Assert.That(At(p, snow, 70, -deck - past - 1), Is.EqualTo(full + Math.Min(3, reach + PipeSnow.Bank / p.CosPitch)).Within(1e-6), $"{past} left");
                Assert.That(At(p, snow, 70, deck + past + 1), Is.EqualTo(full - Math.Min(3, reach + PipeSnow.Bank / p.CosPitch)).Within(1e-6), $"{past} right");
            }
        }

        [Test]
        public void AHillThatFlattensAfterTheEndMakesNoKicker()
        {
            var p = Pipe(heading: 0);
            double end = p.Length * p.CosPitch, bend = p.SinPitch / p.CosPitch; // level from the end on
            var (snow, _, _) = On(p, (along, across) => Math.Max(0, along - end) * bend);
            double last = At(p, snow, end - 1, 0), steepest = 0;
            for (double along = end - 0.5; along < end + snow.Run + 3; along += 0.5)
            {
                double h = At(p, snow, along, 0);
                steepest = Math.Max(steepest, (h - last) / 0.5 - bend); // climb against the level
                last = h;
            }
            TestContext.WriteLine($"the run-out climbs at most {steepest:F3}");
            // the hill is sampled on the metre, so its bend is blunted by a few cm, which the run-out gives back over its length
            Assert.That(steepest, Is.LessThan(0.02), "he runs out onto the level");
            Assert.That(At(p, snow, end + snow.Run + 1, 0), Is.EqualTo((snow.Run + 1) * bend).Within(1e-6), "then it is the hill");
        }

        [Test]
        public void TheDrawnSnowIsTheRiddenOutsideTheMeshAndUnderItInside()
        {
            var p = Pipe();
            double end = p.Length * p.CosPitch;
            var (ridden, drawn, _) = On(p, (along, across) => 2 * Math.Sin(along / 30) + Math.Abs(across) / 6);
            for (double along = -20; along <= end + 20; along += 1.7)
                for (double across = -35; across <= 35; across += 0.9)
                {
                    p.FromPlan(along, across, out double dx, out double dy);
                    double r = ridden.Offset(p.X + dx, p.Y + dy, out _, out _), d = drawn.Offset(p.X + dx, p.Y + dy, out _, out _);
                    bool outside = Math.Abs(across) > ridden.Edge || along < -ridden.Run || along > end + p.Spec.Wall * p.SinPitch + ridden.Run;
                    bool inside = Math.Abs(across) < ridden.Edge - 3 && along > 0 && along < end;
                    if (outside) Assert.That(d, Is.EqualTo(r).Within(1e-9), $"({along:F0}, {across:F0})");
                    if (inside) Assert.That(d, Is.LessThan(r - 0.3), $"({along:F0}, {across:F0})");
                }
        }

        [Test]
        public void TheSlopeIsTheHeightsOwn()
        {
            var p = Pipe();
            double end = p.Length * p.CosPitch;
            var (snow, _, hill) = On(p, (along, across) => 0.05 * along);
            const double e = 1e-4;
            foreach (double along in new[] { -8.0, -4, 30, end - 1, end + 4, end + 9 })
                foreach (double across in new[] { -15.0, -6, 0, 3, 7.3 })
                {
                    p.FromPlan(along, across, out double dx, out double dy);
                    double x = p.X + dx, y = p.Y + dy;
                    snow.Offset(x, y, out double gx, out double gy);
                    double Off(double ax, double ay) => snow.Offset(ax, ay, out _, out _);
                    Assert.That(gx, Is.EqualTo((Off(x + e, y) - Off(x - e, y)) / (2 * e)).Within(1e-3), $"x at ({along}, {across})");
                    Assert.That(gy, Is.EqualTo((Off(x, y + e) - Off(x, y - e)) / (2 * e)).Within(1e-3), $"y at ({along}, {across})");
                }
        }

        [Test]
        public void ItCoversThePipeAndItsDecksButNotTheHillPastThem()
        {
            var p = Pipe();
            var (snow, _, _) = On(p, (along, across) => 0); // the flat adds nothing to this hill, and is still the pipe's
            bool Covers(double along, double across) { p.FromPlan(along, across, out double dx, out double dy); return snow.Covers(p.X + dx, p.Y + dy); }
            Assert.That(Covers(50, 0) && Covers(50, 17) && Covers(-5, 0) && Covers(50, 20), Is.True);
            Assert.That(Covers(50, 45) || Covers(-30, 0) || Covers(p.Length + 30, 0), Is.False);
        }

        [Test]
        public void APackPipeSitsOnTheLineThatFitsItsFloor()
        {
            double t = Math.Tan(16.5 * D);
            // a bump at the very top, which the first and last points alone would tilt the whole pipe by
            var ground = new ParkPlane((x, y) => 500 - t * y + (y < 3 ? 1.5 : 0), (x, y) => (0, -t));
            var p = PipeLine.At(ground, 0, 0, 0, PipeSpec.Sized(6.7, 19, 150), out double hill);
            Assert.That(hill, Is.EqualTo(16.5).Within(0.2));
            Assert.That(p.Z, Is.EqualTo(500).Within(0.3));
            Assert.That((p.Spec.Wall, p.Spec.Width, p.Length, p.Spec.Lip), Is.EqualTo((6.7, 19.0, 150.0, PipeSpec.Superpipe.Lip)));
            Assert.That(PipeLine.At(ground, 0, 0, Math.PI, PipeSpec.Superpipe, out _), Is.Null, "up the hill");
            Assert.That(PipeLine.At(new ParkPlane((x, y) => double.NaN, (x, y) => (0, 0)), 0, 0, 0, PipeSpec.Superpipe, out _), Is.Null);
        }

        [TestCase("lip=40")]
        [TestCase("wall=40")]
        [TestCase("lip=89")]
        [TestCase("flat=25")]
        [TestCase("length=0")]
        [TestCase("wall=0")]
        public void AShapeNoEllipseGivesIsNotBuilt(string knobs) => Assert.That(Pipe(PipeSpec.Parse(knobs)), Is.Null);

        [Test]
        public void ABadPlaceIsNotBuilt()
        {
            Assert.That(PipeShape.Build(PipeSpec.Superpipe, 0, 0, double.NaN, 0, Hill), Is.Null);
            Assert.That(PipeShape.Build(PipeSpec.Superpipe, 0, 0, 0, 0, double.NaN), Is.Null);
            Assert.That(PipeShape.Build(PipeSpec.Superpipe, 0, 0, 0, 0, 40), Is.Null, "too steep");
            Assert.That(PipeShape.Build(PipeSpec.Superpipe, 0, 0, 0, 0, -1), Is.Null, "uphill");
        }

        [Test]
        public void TheKnobsGoOverTheSuperpipe()
        {
            Assert.That(PipeSpec.Parse(""), Is.SameAs(PipeSpec.Superpipe));
            var s = PipeSpec.Parse("wall=5, drag=0");
            Assert.That((s.Wall, s.Drag, s.Width), Is.EqualTo((5.0, 0.0, 20.0)));
            Assert.Throws<FormatException>(() => PipeSpec.Parse("depth=5"));
            var pack = PipeSpec.Sized(6, 18, 120);
            Assert.That(PipeSpec.Parse("", pack), Is.SameAs(pack));
            s = PipeSpec.Parse("wall=5", pack);
            Assert.That((s.Wall, s.Width, s.Length), Is.EqualTo((5.0, 18.0, 120.0)), "over the pack's own sizes");
        }
    }
}
