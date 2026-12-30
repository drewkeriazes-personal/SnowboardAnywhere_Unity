using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>The sky a tree or a built thing hides (SkyShade, BuiltShape, BuiltShadeMap), against the sky counted ray by ray.</summary>
    public sealed class SkyShadeTests
    {
        static Vector3 At(double x, double y = 0) => new Vector3((float)x, 0, (float)y);

        [TestCase(3, 0.4, 20, TestName = "a spruce, its crown on the snow")]
        [TestCase(0.8, 0, 2, TestName = "krummholz")]
        [TestCase(2.5, 9.3, 15, TestName = "an aspen, its crown high on the trunk")]
        [TestCase(1.5, 9, 14, TestName = "a lodgepole")]
        public void ATreeMatchesTheSkyCounted(double r, double bottom, double top)
        {
            var tree = new[] { SkyCount.Cone(Vector3.Zero, (float)r, (float)bottom, (float)top) };
            foreach (double at in new[] { 0, 0.3, 0.6, 0.9, 1.15, 1.4, 1.8, 2.5, 3.5, 5 })
            {
                double truth = SkyShade.CrownDark * SkyCount.Hidden(At(at * r), tree);
                Assert.AreEqual(truth, SkyShade.CrownDark * SkyShade.Tree(at * r, r, bottom, top), 0.03, $"{at} crowns out");
            }
        }

        [Test]
        public void APostMatchesTheSkyCounted()
        {
            var post = new[] { SkyCount.Cone(Vector3.Zero, 0.4f, 0, 12, false) };
            foreach (double off in new[] { 0.5, 0.8, 1.5, 3 })
                Assert.AreEqual(SkyCount.Hidden(At(off), post), SkyShade.Post(off, 0.4, 12), 0.03, $"{off} m");
            Assert.AreEqual(0.5, SkyShade.Post(0.4, 0.4, 12), 0.01, "half the sky at its foot");
        }

        static double[][] Square(double half, bool clockwise = false)
        {
            var c = new[] { new[] { -half, -half }, new[] { half, -half }, new[] { half, half }, new[] { -half, half } };
            if (clockwise) Array.Reverse(c);
            return c;
        }

        [Test]
        public void AHouseMatchesTheSkyCountedEitherWayRound([Values] bool clockwise)
        {
            var house = BuiltShape.Block(Square(4, clockwise), new double[] { 3, 3, 3, 3 });
            bool Inside(Vector3 o, Vector3 d)
            {
                for (float t = 0.05f; t * d.Y < 3 && t < 40; t += 0.05f)
                    if (Math.Abs(o.X + d.X * t) < 4 && Math.Abs(o.Z + d.Z * t) < 4) return true;
                return false;
            }
            var walls = new List<Func<Vector3, Vector3, bool>> { Inside };
            foreach (var (x, y) in new[] { (4.3, 0.0), (5, 1), (6, 3), (4.5, 4.5), (7, 0) })
                Assert.AreEqual(SkyCount.Hidden(At(x, y), walls), house.Share(x, y), 0.03, $"{x}, {y}");
            Assert.AreEqual(0.5, house.Share(4.001, 0), 0.02, "half the sky at the foot of a wall");
            Assert.AreEqual(0.5, house.Share(0, 0), "and the same under it, so no line shows along the wall");
            Assert.AreEqual(0, house.Share(12.1, 0), "nothing past its reach");
        }

        [Test]
        public void ARailMatchesTheSkyCountedAndDiesAtItsBuriedEnd()
        {
            var rail = BuiltShape.Pipe(0, 0, -0.05, 6, 0, 0.55, 0.05);
            var count = new[] { SkyCount.Limb(new Vector3(0, -0.05f, 0), new Vector3(6, 0.55f, 0), 0.05f) };
            foreach (var (x, y) in new[] { (5, 0.0), (5, 0.3), (3, 0.2), (3, 1), (5.8, 0.6) })
                Assert.AreEqual(SkyCount.Hidden(At(x, y), count), rail.Share(x, y), 0.03, $"{x}, {y}");
            Assert.That(rail.Share(-0.5, 0), Is.LessThan(0.03), "off its buried end");
            double far = BuiltShape.Pipe(300000, 200000, 0.5, 300006, 200000, 0.5, 0.05).Share(300003, 200000.3);
            Assert.AreEqual(BuiltShape.Pipe(0, 0, 0.5, 6, 0, 0.5, 0.05).Share(3, 0.3), far, 1e-4, "kilometres out");
        }

        [Test]
        public void AShapeWithNothingOverTheSnowIsNone()
        {
            Assert.IsNull(BuiltShape.Post(0, 0, 0.3, 0), "sunk");
            Assert.IsNull(BuiltShape.Post(0, 0, 0.3, double.NaN), "no ground");
            Assert.IsNull(BuiltShape.Block(Square(2), new double[] { -1, -1, -1, 0 }), "a roof under the snow");
            Assert.IsNull(BuiltShape.Block(Square(2), new[] { 3, double.NaN, 3, 3 }), "no ground");
            var twice = new[] { new[] { 0.0, 0 }, new[] { 0.0, 0 }, new[] { 4.0, 0 }, new[] { 4.0, 4 } };
            Assert.That(BuiltShape.Block(twice, new double[] { 2, 2, 2, 2 }).Share(2, -0.5), Is.InRange(0.1, 0.5), "a corner given twice");
        }

        static BuiltShape[] OnePost => new[] { BuiltShape.Post(0, 0, 0.5, 10) };

        [Test]
        public void ThePictureHoldsTheSharesAndIsBlackElsewhere()
        {
            var p = BuiltShadeMap.Make(-64, -64, OnePost);
            double Read(double x, double y) => BuiltShadeMap.Decode(
                p.Texels[(int)((y + 64) / BuiltShadeMap.Texel) * BuiltShadeMap.Size + (int)((x + 64) / BuiltShadeMap.Texel)]);
            Assert.AreEqual(OnePost[0].Share(2.125, 1.125), Read(2.125, 1.125), 0.004);
            Assert.AreEqual(0, Read(20, 20));
            Assert.AreEqual(0.01, BuiltShadeMap.Decode(BuiltShadeMap.Encode(0.01)), 0.001, "the faint end holds");
            var both = BuiltShadeMap.Make(-64, -64, new[] { OnePost[0], OnePost[0] });
            double one = Read(1.125, 0.125);
            p = both;
            Assert.AreEqual(1 - (1 - one) * (1 - one), Read(1.125, 0.125), 0.01, "two things leave the product of what each leaves");
        }

        [Test]
        public void AThinPolesShadeIsAsDarkWhereverItFallsAmongTheTexels()
        {
            double least = 1, most = 0;
            foreach (double at in new[] { 0, 0.04, 0.0625, 0.125 })
            {
                byte darkest = 0;
                var pole = new[] { BuiltShape.Post(at, at, 0.04, 2) };
                foreach (byte t in BuiltShadeMap.Make(-64, -64, pole).Texels) darkest = Math.Max(darkest, t);
                (least, most) = (Math.Min(least, BuiltShadeMap.Decode(darkest)), Math.Max(most, BuiltShadeMap.Decode(darkest)));
            }
            Assert.That(most, Is.LessThan(2.1 * least), $"{least:F3} to {most:F3}");
            Assert.AreEqual(SkyShade.Post(0.4, 0.04, 2), BuiltShape.Post(0, 0, 0.04, 2).Share(0.4, 0), 0.002, "past a texel it is its own");
        }

        [Test]
        public void ThePictureIsDrawnAgainWhenHeMovesOnOrSomethingChanged()
        {
            var map = new BuiltShadeMap(a => a());
            Assert.IsTrue(map.Draw(0, 0, OnePost, 1));
            Assert.AreEqual(-64, map.Take().X0);
            Assert.IsNull(map.Take(), "once");
            Assert.IsFalse(map.Draw(BuiltShadeMap.MoveOn - 1, 0, OnePost, 1), "near enough");
            Assert.IsTrue(map.Draw(BuiltShadeMap.MoveOn - 1, 0, OnePost, 2), "something came");
            map.Take();
            Assert.IsTrue(map.Draw(40.1, 0, OnePost, 2), "he moved on");
            Assert.AreEqual(-24, map.Take().X0, "on the texel grid");
        }

        [Test]
        public void OnePictureIsDrawnAtATimeAndAFailedOneIsAskedForAgain()
        {
            Action held = null;
            var map = new BuiltShadeMap(a => held = a);
            Assert.IsTrue(map.Draw(0, 0, OnePost, 1));
            Assert.IsFalse(map.Draw(100, 0, OnePost, 1), "one is being drawn");
            Assert.IsNull(map.Take(), "and is not in yet");
            held();
            Assert.IsNotNull(map.Take());

            Assert.IsTrue(map.Draw(100, 0, new BuiltShape[] { null }, 1));
            Assert.Throws<NullReferenceException>(() => held());
            Assert.IsTrue(map.Draw(100, 0, OnePost, 1), "and the same picture is asked for again");
        }
    }
}
