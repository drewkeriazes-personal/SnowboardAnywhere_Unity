using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Lens.Tests
{
    /// <summary>first person's curve both ways, and how wide its lens sees; the drawn picture is CurvedLensTests'</summary>
    public class LensCurveTests
    {
        const double Wide = 16.0 / 9, Ultrawide = 21.0 / 9;
        static readonly double[] Curves = { 0.01, 0.4, 1 }, Aspects = { Wide, Ultrawide }, Fovs = { 15, 83, 120 };

        static double Tan(double degrees) => Math.Tan(degrees * Math.PI / 180);

        [Test]
        public void ThereAndBackIsTheSamePlace([ValueSource(nameof(Curves))] double curve, [ValueSource(nameof(Aspects))] double aspect,
            [ValueSource(nameof(Fovs))] double fov)
        {
            var lens = new LensCurve(curve, fov, aspect);
            Assert.That(lens.Bends);
            for (double x = -1; x <= 1; x += 0.125)
                for (double y = -1; y <= 1; y += 0.125)
                {
                    var (sx, sy) = lens.ToSeen(x, y);
                    var (bx, by) = lens.ToSource(sx, sy);
                    Assert.That(Math.Max(Math.Abs(bx - x), Math.Abs(by - y)), Is.LessThan(1e-9), $"({x}, {y})");
                }
        }

        [Test]
        public void TheCornersStayAndNothingIsLookedUpPastTheDrawnPicture([ValueSource(nameof(Curves))] double curve,
            [ValueSource(nameof(Aspects))] double aspect, [ValueSource(nameof(Fovs))] double fov)
        {
            var lens = new LensCurve(curve, fov, aspect);
            foreach (var (x, y) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
            {
                var (sx, sy) = lens.ToSource(x, y);
                Assert.That(Math.Max(Math.Abs(sx - x), Math.Abs(sy - y)), Is.LessThan(1e-9), $"corner ({x}, {y})");
            }
            for (double a = -1; a <= 1; a += 0.05)
                foreach (var (x, y) in new[] { (a, 1.0), (1.0, a) })
                {
                    var (sx, sy) = lens.ToSource(x, y);
                    Assert.That(Math.Max(Math.Abs(sx), Math.Abs(sy)), Is.LessThan(1 + 1e-9), $"the edge at ({x}, {y})");
                }
        }

        /// <summary>a place is as far out as tan(k t) of its angle t, k falling from 1 flat to 0.5 stereographic</summary>
        [TestCase(0.4, 0.8)]
        [TestCase(1, 0.5)]
        public void ItBendsByTheAngle(double curve, double k)
        {
            const double Half = 40;
            double corner = Math.Atan(Tan(Half) * Math.Sqrt(1 + Wide * Wide)) * 180 / Math.PI;
            var lens = new LensCurve(curve, 2 * Half, Wide);
            foreach (double t in new[] { 5.0, 20, 40 })
            {
                double seen = lens.ToSeen(0, Tan(t) / Tan(Half)).y;
                double share = Tan(k * t) / Tan(k * corner); // of the way to the corner
                Assert.That(seen, Is.EqualTo(share * Math.Sqrt(1 + Wide * Wide)).Within(1e-9), $"{t} degrees up");
            }
        }

        [Test]
        public void NoCurveLeavesThePictureAsDrawn()
        {
            foreach (var lens in new[] { default, new LensCurve(0, 83, Wide) })
            {
                Assert.That(lens.Bends, Is.False);
                Assert.That((lens.ToSource(0.3, -0.8), lens.ToSeen(0.3, -0.8)), Is.EqualTo(((0.3, -0.8), (0.3, -0.8))));
                Assert.That(lens.Zoom(0.3, -0.8), Is.EqualTo(1.0));
                Assert.That(lens.Uniform, Is.EqualTo((0.0, 0.0, 0.0, 0.0)), "the shader's sign for flat");
            }
            var barely = new LensCurve(1e-6, 83, Wide);
            Assert.That(barely.ToSeen(0.5, 0.5).x, Is.EqualTo(0.5).Within(1e-6), "and the least curve is next to none");
        }

        [TestCase(0.4, 0, Wide)]
        [TestCase(0.4, 180, Wide)]
        [TestCase(0.4, double.NaN, Wide)]
        [TestCase(0.4, 83, 0)]
        [TestCase(0.4, 83, double.NaN)]
        [TestCase(0.4, 83, double.PositiveInfinity)]
        [TestCase(double.NaN, 83, Wide)]
        public void AViewWithNoShapeIsFlat(double curve, double fov, double aspect) =>
            Assert.That(new LensCurve(curve, fov, aspect).Bends, Is.False);

        [Test]
        public void TheMiddleShowsLargerAndTheEdgesSmaller()
        {
            var lens = new LensCurve(FirstPersonLens.Default.Curve, FirstPersonLens.Default.Vertical(0), Wide);
            TestContext.WriteLine($"the middle {lens.Zoom(0, 0):F3}, a side {lens.Zoom(1, 0):F3}, a corner {lens.Zoom(1, 1):F3} times");
            Assert.That(lens.Zoom(0, 0), Is.EqualTo(1.263).Within(0.001));
            Assert.That(lens.Zoom(0, 0), Is.EqualTo(lens.Zoom(1e-5, 0)).Within(1e-6), "no step at the middle");
            Assert.That(lens.Zoom(1, 0), Is.InRange(1, lens.Zoom(0.5, 0)));
            Assert.That(lens.Zoom(1, 1), Is.EqualTo(1).Within(1e-12));
        }

        [Test]
        public void HowWideItSeesIsCornerToCorner()
        {
            Assert.That(LensCurve.Vertical(122), Is.EqualTo(82.98).Within(0.01));
            double half = Tan(LensCurve.Vertical(122) / 2);
            Assert.That(Math.Atan(half * Math.Sqrt(1 + Wide * Wide)) * 360 / Math.PI, Is.EqualTo(122).Within(1e-9), "and back");
        }

        /// <summary>Outrun's boost and the replay's zoom are vertical degrees, as in every other camera</summary>
        [Test]
        public void TheBoostAndTheZoomAddVerticalDegrees()
        {
            var lens = FirstPersonLens.Default;
            Assert.That(lens.Vertical(12) - lens.Vertical(0), Is.EqualTo(12).Within(1e-9));
            Assert.That(lens.Vertical(-35) - lens.Vertical(0), Is.EqualTo(-35).Within(1e-9));
            lens.Fov = FirstPersonLens.LeastFov;
            Assert.That(lens.Vertical(-90), Is.EqualTo(15), "no further in");
            Assert.That(lens.Vertical(90), Is.EqualTo(120), "or out");
        }

        [Test]
        public void TheKnobsGoOverTheSetting()
        {
            var set = new FirstPersonLens { Fov = 100, Curve = 0.4 };
            (double, double) Of(string text)
            {
                var l = FirstPersonLens.Parse(text, set);
                return (l.Fov, l.Curve);
            }
            Assert.That(Of(null), Is.EqualTo((100.0, 0.4)));
            Assert.That(Of("curve=0"), Is.EqualTo((100.0, 0.0)));
            Assert.That(Of("fov=122,curve=0.2"), Is.EqualTo((122.0, 0.2)));
            Assert.That(Of("fov=300,curve=9"), Is.EqualTo((130.0, 1.0)), "clamped");
            foreach (string bad in new[] { "fov", "fov=wide", "fov=NaN", "bend=1" })
                Assert.Throws<FormatException>(() => FirstPersonLens.Parse(bad, set), bad);
        }
    }
}
