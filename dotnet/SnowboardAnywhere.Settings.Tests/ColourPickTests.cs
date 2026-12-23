using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The colour wheel's maths: hex and HSV, the marker, the stick, the steps, and what is kept through grey and black.</summary>
    public class ColourPickTests
    {
        [Test]
        public void HexComesBackUnchanged()
        {
            var rng = new Random(287);
            for (int i = 0; i < 20000; i++)
            {
                string hex = $"#{rng.Next(1 << 24):x6}";
                Assert.That(Hsv.Of(hex).Hex, Is.EqualTo(hex));
            }
            for (int v = 0; v < 256; v++) Assert.That(Hsv.Of($"#{v:x2}{v:x2}{v:x2}").Hex, Is.EqualTo($"#{v:x2}{v:x2}{v:x2}"));
        }

        [TestCase("#ff0000", 0, 1, 1)]
        [TestCase("#00ff00", 120, 1, 1)]
        [TestCase("#0000ff", 240, 1, 1)]
        [TestCase("#808000", 60, 1, 0.50196)]
        [TestCase("#ff80c0", 329.76, 0.49804, 1)]
        public void HsvIsTheUsualOne(string hex, double hue, double sat, double val)
        {
            var c = Hsv.Of(hex);
            Assert.That(c.Hue, Is.EqualTo(hue).Within(0.01));
            Assert.That(c.Sat, Is.EqualTo(sat).Within(1e-4));
            Assert.That(c.Val, Is.EqualTo(val).Within(1e-4));
        }

        [TestCase("#A1B2C3", "#a1b2c3")]
        [TestCase(" a1b2c3 ", "#a1b2c3")]
        [TestCase("#fa0", "#ffaa00")]
        [TestCase("", null)]
        [TestCase(null, null)]
        [TestCase("#12345", null)]
        [TestCase("#gggggg", null)]
        [TestCase("#\u0661\u0661\u0661\u0661\u0661\u0661", null)]
        public void AHexIsReadAsTyped(string text, string want)
        {
            Assert.That(Hsv.TryHex(text, out var hex), Is.EqualTo(want != null));
            Assert.That(hex, Is.EqualTo(want));
        }

        [Test]
        public void TheMarkerIsWhereItWasPut()
        {
            var p = new ColourPick("#ff0000");
            Assert.That(p.Marker.y, Is.EqualTo(1).Within(1e-9), "red at the top");
            foreach (var (x, y) in new[] { (0.5, 0.0), (-0.3, 0.4), (0.0, -0.8), (0.6, -0.6) })
            {
                p.Point(x, y);
                Assert.That(p.Marker.x, Is.EqualTo(x).Within(1e-9));
                Assert.That(p.Marker.y, Is.EqualTo(y).Within(1e-9));
            }
            p.Point(3, 0);
            Assert.That(p.Marker.x, Is.EqualTo(1).Within(1e-9), "outside: the rim that way");
            Assert.That(p.Colour.Hue, Is.EqualTo(90).Within(1e-9), "clockwise");
            string hex = p.Hex;
            p.Point(double.NaN, 0);
            p.Bright(double.NaN);
            Assert.That(p.Hex, Is.EqualTo(hex), "no layout yet: nothing moves");
        }

        [Test]
        public void TheStickGoesWhereItPoints()
        {
            var p = new ColourPick("#ffffff");
            Assert.That(p.Push(0.1, 0.1, 1), Is.False, "the dead zone");
            Assert.That(p.Hex, Is.EqualTo("#ffffff"));
            for (int i = 0; i < 60; i++) p.Push(1, 0, 1 / 60.0);
            Assert.That(p.Marker.x, Is.EqualTo(1).Within(1e-6), "across the radius in a second");
            for (int i = 0; i < 120; i++) p.Push(0, -1, 1 / 60.0);
            Assert.That(p.Colour.Hue, Is.GreaterThan(150).And.LessThan(180.1), "along the rim toward the bottom");
            Assert.That(p.Colour.Sat, Is.EqualTo(1).Within(1e-6));
            var slow = new ColourPick("#ffffff");
            slow.Push(0.4, 0, 0.1);
            var full = new ColourPick("#ffffff");
            full.Push(1, 0, 0.1);
            Assert.That(slow.Marker.x, Is.LessThan(full.Marker.x * 0.4), "a light push is fine work");
        }

        [Test]
        public void GreyAndBlackKeepTheHue()
        {
            var p = new ColourPick("#2f6b3a");
            double hue = p.Colour.Hue, sat = p.Colour.Sat;
            p.Bright(0);
            Assert.That(p.Hex, Is.EqualTo("#000000"));
            p.Bright(0.8);
            Assert.That(p.Colour.Hue, Is.EqualTo(hue).Within(1e-9));
            Assert.That(p.Colour.Sat, Is.EqualTo(sat).Within(1e-9));
            p.Set("#000000");
            p.Bright(0.8);
            Assert.That((p.Colour.Hue, p.Colour.Sat), Is.EqualTo((hue, sat)), "black typed in");
            p.Set("#808080");
            Assert.That(p.Colour.Hue, Is.EqualTo(hue), "grey typed in");
            for (int i = 0; i < 40; i++) p.StepSat(-1);
            Assert.That(p.Colour.Sat, Is.Zero);
            p.StepSat(1);
            Assert.That(p.Colour.Hue, Is.EqualTo(hue).Within(1e-9));
        }

        [Test]
        public void AMoveOnTheWheelLightsABlackPiece()
        {
            var p = new ColourPick("#111111");
            p.StepHue(1);
            p.StepSat(1);
            Assert.That(p.Colour.Val, Is.GreaterThan(0.5), "you see the hue you steer to");
            p.Bright(0.05);
            p.StepHue(1);
            Assert.That(p.Colour.Val, Is.EqualTo(0.05), "darkened on purpose, it stays dark");
        }

        [Test]
        public void StepsStopAtTheEndsAndHueComesRound()
        {
            var p = new ColourPick("#ff0000");
            p.StepBright(1);
            p.StepSat(1);
            Assert.That(p.Hex, Is.EqualTo("#ff0000"));
            for (int i = 0; i < 72; i++) p.StepHue(1);
            Assert.That(p.Hex, Is.EqualTo("#ff0000"), "all the way round");
            p.StepHue(-1);
            Assert.That(p.Colour.Hue, Is.EqualTo(355).Within(1e-9));
        }

        [Test]
        public void ABrokenColourStartsWhiteAndIsStillPutBack()
        {
            foreach (string bad in new[] { null, "red", "#12" })
            {
                var p = new ColourPick(bad);
                Assert.That(p.Hex, Is.EqualTo("#ffffff"));
                Assert.That(p.Old, Is.EqualTo(bad));
            }
        }
    }
}
