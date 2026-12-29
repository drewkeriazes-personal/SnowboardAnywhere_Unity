using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the lamps' light on the snow: where it lands, how it adds up, and when it is on</summary>
    public sealed class LampFieldTests
    {
        /// <summary>flat moonlit snow (SkyLight.Night's moon at 45 deg, as URP sees it)</summary>
        const double Moonlit = 0.11;

        static LampPole Pole(double x, double y, double aimX, double aimY, double height = 10) =>
            new LampPole { X = x, Y = y, Height = height, Aim = new[] { aimX, aimY } };

        static double Flat(double x, double y) => 100;

        /// <summary>the light on flat snow at the cell nearest a place</summary>
        static double OnSnow(LampField f, double x, double y) => Texel(f, x, y)[1];

        static float[] Texel(LampField f, double x, double y)
        {
            int c = (int)Math.Round((x - f.X0) / f.Size), r = (int)Math.Round((y - f.Y0) / f.Size);
            var t = new float[4];
            Array.Copy(f.Texels, (r * f.W + c) * 4, t, 0, 4);
            return t;
        }

        [Test]
        public void SnowALampLooksAtIsFarBrighterThanMoonlitSnowAndSnowBehindItIsNot()
        {
            var f = new LampField(new[] { Pole(0, 0, 16, -12) }, Flat);
            Assert.Greater(OnSnow(f, 16, -12), 2 * Moonlit);
            Assert.Less(OnSnow(f, -32, 24), 0.2 * OnSnow(f, 16, -12));
        }

        [Test]
        public void ItsLightEndsWithoutAnEdgeAtItsReach()
        {
            var f = new LampField(new[] { Pole(0, 0, 0, -20) }, Flat);
            double before = double.PositiveInfinity;
            for (double y = -30; y >= -LampField.Reach + 2; y -= 4)
            {
                double now = OnSnow(f, 0, y);
                Assert.LessOrEqual(now, before, $"{-y} m down the hill");
                before = now;
            }
            Assert.Less(before, 0.01);
        }

        [Test]
        public void EveryCellPointsAtItsLampAndTwoLampsAdd()
        {
            LampPole a = Pole(-15, 0, 0, -10), b = Pole(15, 0, 0, -10);
            LampField one = new LampField(new[] { a }, Flat), two = new LampField(new[] { a, b }, Flat);
            Assert.Less(Texel(one, 0, -10)[0], 0, "the lamp is to the west");
            Assert.Greater(Texel(one, 0, -10)[2], 0, "and to the north");
            float[] both = Texel(two, 0, -10);
            // the two pictures' cells do not line up, so near enough
            Assert.AreEqual(2 * OnSnow(one, 0, -10), both[1], 0.25 * both[1]);
            Assert.Less(Math.Abs(both[0]), 0.35 * both[3], "from both sides, so no way of its own across the run");
            Assert.Greater(both[3], both[1], "but its strength is kept for what faces a lamp");
        }

        [Test]
        public void GroundOverTheLampOrMissingGetsNone()
        {
            // a bank 15 m over the pole's foot from 20 m east, no ground from 40 m
            var f = new LampField(new[] { Pole(0, 0, 10, 0) }, (x, y) => x > 40 ? double.NaN : x > 20 ? 115 : 100);
            Assert.Greater(OnSnow(f, 10, 0), 0);
            Assert.AreEqual(0, OnSnow(f, 30, 0));
            Assert.AreEqual(0, OnSnow(f, 50, 0));
        }

        [Test]
        public void ALongLitRunStaysOnePictureOfABoundedSize()
        {
            var poles = new List<LampPole>();
            for (double y = 0; y > -5000; y -= 35) poles.Add(Pole(poles.Count % 2 * 40, y, 20, y - 12));
            var f = new LampField(poles, Flat);
            Assert.LessOrEqual(Math.Max(f.W, f.H), 1025);
            Assert.AreEqual(f.W * f.H * 4, f.Texels.Length);
            Assert.Greater(OnSnow(f, 20, -2500), Moonlit);
        }

        [Test]
        public void OnFromSunsetAndWholeByTheEndOfCivilTwilight()
        {
            Assert.AreEqual(0, LampField.On(5));
            Assert.AreEqual(0, LampField.On(0));
            Assert.That(LampField.On(-3), Is.InRange(0.3, 0.7));
            Assert.AreEqual(1, LampField.On(-6));
            Assert.AreEqual(1, LampField.On(-40));
        }

        [Test]
        public void APoleWithNoHeightOrNoAimIsLeftOut()
        {
            Assert.IsTrue(LampField.Whole(Pole(0, 0, 10, 0)));
            Assert.IsFalse(LampField.Whole(Pole(0, 0, 10, 0, 0)));
            Assert.IsFalse(LampField.Whole(Pole(0, 0, 0, 0)));
            Assert.IsFalse(LampField.Whole(new LampPole { Height = 10 }));
        }
    }
}
