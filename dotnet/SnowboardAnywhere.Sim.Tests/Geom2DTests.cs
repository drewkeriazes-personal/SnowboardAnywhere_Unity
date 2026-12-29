using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The shared helpers in Geom2D: their degenerate cases, and bit-for-bit agreement with the copies they replaced
    /// (the references below), so the golden traces cannot move.
    /// </summary>
    public class Geom2DTests
    {
        static readonly double[][] Square = { new[] { 0.0, 0 }, new[] { 1.0, 0 }, new[] { 1.0, 1 }, new[] { 0.0, 1 } };

        static double ThreeJsSmoothStep(double x, double min, double max)
        {
            if (x <= min) return 0;
            if (x >= max) return 1;
            x = (x - min) / (max - min);
            return x * x * (3 - 2 * x);
        }

        static double GlslSmoothStep(double e0, double e1, double x)
        {
            double t = Math.Min(1, Math.Max(0, (x - e0) / (e1 - e0)));
            return t * t * (3 - 2 * t);
        }

        static double SegDistNudged(double px, double py, double ax, double ay, double bx, double by)
        {
            double ex = bx - ax, ey = by - ay, l2 = ex * ex + ey * ey;
            if (l2 == 0) l2 = 1e-9;
            double t = Math.Max(0, Math.Min(1, ((px - ax) * ex + (py - ay) * ey) / l2));
            return DetMath.hypot(px - ax - ex * t, py - ay - ey * t);
        }

        static double SegDistFromA(double x, double y, double[] a, double[] b)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1];
            double t = Math.Max(0, Math.Min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / DetMath.orElse(dx * dx + dy * dy, 1)));
            return DetMath.hypot(a[0] + dx * t - x, a[1] + dy * t - y);
        }

        [Test]
        public void SmoothStepMatchesTheCopiesItReplaced()
        {
            var rng = new Random(514);
            for (int k = 0; k < 20000; k++)
            {
                double lo = rng.NextDouble() * 200 - 100, hi = lo + Math.Pow(10, rng.NextDouble() * 8 - 4);
                double x = lo + (hi - lo) * (rng.NextDouble() * 1.6 - 0.3);
                Assert.That(Geom2D.SmoothStep(x, lo, hi), Is.EqualTo(ThreeJsSmoothStep(x, lo, hi)), $"three.js x={x:R} lo={lo:R}");
                Assert.That(Geom2D.SmoothStep(x, lo, hi), Is.EqualTo(GlslSmoothStep(lo, hi, x)), $"GLSL x={x:R} lo={lo:R} hi={hi:R}");
                Assert.That(Geom2D.SmoothStep(x, hi, lo), Is.EqualTo(GlslSmoothStep(hi, lo, x)), $"GLSL reversed x={x:R}");
            }
        }

        [Test]
        public void SmoothStepOnEqualEdgesIsAStepAtTheEdge()
        {
            Assert.That(Geom2D.SmoothStep(1.999, 2, 2), Is.EqualTo(0));
            Assert.That(Geom2D.SmoothStep(2, 2, 2), Is.EqualTo(1));
            Assert.That(Geom2D.SmoothStep(2.001, 2, 2), Is.EqualTo(1));
        }

        [Test]
        public void SmoothStepWithReversedEdgesRunsBackwards()
        {
            Assert.That(Geom2D.SmoothStep(-1, 1, 0), Is.EqualTo(1));
            Assert.That(Geom2D.SmoothStep(0.25, 1, 0), Is.EqualTo(0.84375));
            Assert.That(Geom2D.SmoothStep(2, 1, 0), Is.EqualTo(0));
        }

        [Test]
        public void SegDistToAZeroLengthSegmentIsTheDistanceToItsPoint()
        {
            Assert.That(Geom2D.SegDist(4, 5, 1, 1, 1, 1), Is.EqualTo(5));
            Assert.That(Geom2D.SegDist(1, 1, 1, 1, 1, 1), Is.EqualTo(0));
        }

        [Test]
        public void SegDistClampsToTheEnds()
        {
            Assert.That(Geom2D.SegDist(5, 3, 0, 0, 10, 0), Is.EqualTo(3));
            Assert.That(Geom2D.SegDist(-3, 4, 0, 0, 10, 0), Is.EqualTo(5));
            Assert.That(Geom2D.SegDist(13, -4, 0, 0, 10, 0), Is.EqualTo(5));
        }

        [Test]
        public void SegDistMatchesTheCopiesItReplaced()
        {
            var rng = new Random(181);
            double R() => Math.Round(rng.NextDouble() * 2000 - 1000, rng.Next(0, 4));
            for (int k = 0; k < 20000; k++)
            {
                double px = R(), py = R(), ax = R(), ay = R();
                bool zero = k % 10 == 0;
                double bx = zero ? ax : R(), by = zero ? ay : R();
                double got = Geom2D.SegDist(px, py, ax, ay, bx, by);
                Assert.That(got, Is.EqualTo(SegDistNudged(px, py, ax, ay, bx, by)), $"1e-9 copy k={k}");
                // the footprint copy rounds a + d t - p rather than p - a - d t, so it may differ in the last bits
                Assert.That(got, Is.EqualTo(SegDistFromA(px, py, new[] { ax, ay }, new[] { bx, by })).Within(1e-12 * (1 + got)), $"k={k}");
            }
        }

        [Test]
        public void PointInPolygonInsideAndOut()
        {
            Assert.That(Geom2D.PointInPolygon(Square, 0.5, 0.5), Is.True);
            Assert.That(Geom2D.PointInPolygon(Square, 1.5, 0.5), Is.False);
            Assert.That(Geom2D.PointInPolygon(Square, 0.5, -0.5), Is.False);
            var notch = new[] { new[] { 0.0, 0 }, new[] { 4.0, 0 }, new[] { 4.0, 4 }, new[] { 2.0, 1 }, new[] { 0.0, 4 } };
            Assert.That(Geom2D.PointInPolygon(notch, 2, 2), Is.False, "in the notch of a concave ring");
            Assert.That(Geom2D.PointInPolygon(notch, 0.5, 2), Is.True);
        }

        [Test]
        public void PointInPolygonOnTheRingIsHalfOpen()
        {
            Assert.That(Geom2D.PointInPolygon(Square, 0, 0.5), Is.True, "low-x edge");
            Assert.That(Geom2D.PointInPolygon(Square, 0.5, 0), Is.True, "low-y edge");
            Assert.That(Geom2D.PointInPolygon(Square, 1, 0.5), Is.False, "high-x edge");
            Assert.That(Geom2D.PointInPolygon(Square, 0.5, 1), Is.False, "high-y edge");
            Assert.That(Geom2D.PointInPolygon(Square, 0, 0), Is.True, "low corner");
            Assert.That(Geom2D.PointInPolygon(Square, 1, 1), Is.False, "high corner");
        }

        [Test]
        public void PointInPolygonOfTooFewPointsIsOutside()
        {
            Assert.That(Geom2D.PointInPolygon(new double[0][], 0, 0), Is.False);
            Assert.That(Geom2D.PointInPolygon(new[] { new[] { 0.0, 0 }, new[] { 1.0, 1 } }, 0.5, 0.5), Is.False);
        }

        [Test]
        public void SignMatchesMathSignAndGivesZeroForNaN()
        {
            double[] notNaN = { -2.5, -double.Epsilon, -0.0, 0.0, double.Epsilon, 3.0, double.NegativeInfinity, double.PositiveInfinity };
            foreach (double x in notNaN)
                Assert.That(Geom2D.Sign(x), Is.EqualTo(Math.Sign(x)), x.ToString("R"));
            Assert.That(Geom2D.Sign(double.NaN), Is.EqualTo(0));
        }

        [Test]
        public void HalfwayGoesByLengthAlongTheLine()
        {
            var a = new[] { 0.0, 0, 100 };
            var bend = new[] { 300.0, 0, 400, 14 };
            Assert.That(Geom2D.Halfway(new[] { a, bend, new[] { 300.0, 100, 500 } }), Is.EqualTo(new[] { 200.0, 0, 300 }).Within(1e-9),
                "on the long leg");
            Assert.AreEqual(new[] { 5.0, 10 }, Geom2D.Halfway(new[] { new[] { 0.0, 10 }, new[] { 10.0, 10 } }), "no heights, none given");
            Assert.AreEqual(new[] { 150.0, 0, 250 }, Geom2D.Halfway(new[] { a, a, new[] { 300.0, 0, 400 } }), "past a repeated point");
            Assert.AreEqual(a, Geom2D.Halfway(new[] { a, a }), "no length");
            Assert.AreEqual(a, Geom2D.Halfway(new[] { a }), "one point");
        }
    }
}
