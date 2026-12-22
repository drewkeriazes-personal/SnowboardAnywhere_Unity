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
        }
    }
}
