using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Lens.Tests
{
    /// <summary>where the sun's glare falls in the goggles and when there is any; the drawn picture is GoggleGlareTests'</summary>
    public class LensGlareTests
    {
        const double Tan = 0.75, Aspect = 16.0 / 9;

        /// <summary>the glare of a sun at a place in the picture (half-heights from its middle)</summary>
        static LensGlare.View At(double x, double y, double light = 1) => LensGlare.Of(x * Tan, y * Tan, 1, Tan, Aspect, light);

        [Test]
        public void ItIsWhereTheSunIs()
        {
            var v = LensGlare.Of(0.3 * 5, 0.6 * 5, 5, Tan, Aspect, 1);
            Assert.That(v.X, Is.EqualTo(0.4).Within(1e-12), "any length of direction");
            Assert.That(v.Y, Is.EqualTo(0.8).Within(1e-12));
            Assert.That(v.Strength, Is.EqualTo(1));
            Assert.That(v.Reach * Tan, Is.GreaterThan(0.0085), "it looks past the disc's own edge");
        }

        [Test]
        public void NoneWithTheSunBehindOrNoSunKnown()
        {
            Assert.That(LensGlare.Of(0, 0, -1, Tan, Aspect, 1).Strength, Is.Zero, "behind");
            Assert.That(LensGlare.Of(1, 0, 0, Tan, Aspect, 1).Strength, Is.Zero, "square to the view");
            Assert.That(LensGlare.Of(0, 0, 0, Tan, Aspect, 1).Strength, Is.Zero, "no direction yet");
            Assert.That(LensGlare.Of(double.NaN, 0, 1, Tan, Aspect, 1).Strength, Is.Zero, "a broken one");
            Assert.That(LensGlare.Of(0, 0, 1, Tan, Aspect, double.NaN).Strength, Is.Zero, "a broken light");
            Assert.That(At(0.2, 0.2, 0).Strength, Is.Zero, "no sun drawn");
        }

        [TestCase(0, 1)]
        [TestCase(0, -1)]
        [TestCase(Aspect, 0)]
        [TestCase(-Aspect, 0)]
        public void ItIsGoneByEveryEdgeWithNoJump(double x, double y)
        {
            Assert.That(At(x, y).Strength, Is.LessThan(1e-9), "at the edge");
            Assert.That(At(1.2 * x, 1.2 * y).Strength, Is.Zero, "outside");
            Assert.That(At(0.8 * x, 0.8 * y).Strength, Is.EqualTo(1), "well inside");
            double last = 1;
            for (int percent = 80; percent <= 100; percent++)
            {
                double k = percent / 100.0, now = At(k * x, k * y).Strength;
                Assert.That(now, Is.InRange(last - 0.11, last), $"at {k}");
                last = now;
            }
        }

        [Test]
        public void ItScalesWithTheLensStrength()
        {
            Assert.That(At(0.2, 0.5, 0.5).Strength, Is.EqualTo(0.5));
            Assert.That(At(0.2, 0.5, 0.002).Strength, Is.LessThan(0.003), "next to no lens, next to no glare");
        }

        [Test]
        public void NoGhostsPileUpOnASunInTheMiddle()
        {
            Assert.That(At(0, 0).GhostShare, Is.Zero);
            Assert.That(At(0.1, 0.1).GhostShare, Is.InRange(0.01, 0.5), "coming in");
            Assert.That(At(0, 0.6).GhostShare, Is.EqualTo(1));
        }

        [Test]
        public void TheFartherSideHasTheWiderFainterGhosts()
        {
            var g = LensGlare.Ghosts;
            for (int i = 1; i < g.Length; i++)
            {
                Assert.That(g[i].Radius, Is.GreaterThan(g[i - 1].Radius));
                Assert.That(g[i].Peak, Is.LessThan(g[i - 1].Peak));
            }
            Assert.That(g[g.Length - 1].Along, Is.Negative, "past the middle from the sun");
        }

        [Test]
        public void TheGhostsAreTheLensWorn()
        {
            double[] rose = LensGlare.Colour("rose"), blue = LensGlare.Colour("blue");
            Assert.That(rose[0], Is.GreaterThan(rose[2]), "rose is red");
            Assert.That(blue[2], Is.GreaterThan(blue[0]), "blue is blue");
            Assert.That(rose, Has.All.InRange(0.5, 1), "and pale");
        }
    }
}
