using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Lens.Tests
{
    /// <summary>TS lenscheck.mjs's snow contrast measure, which LensCheck.Contrast reads off its stills</summary>
    public class LensContrastTests
    {
        const int W = 320, H = 240;

        /// <summary>an RGB frame, top row first, every pixel's grey from <paramref name="grey"/>(x, y)</summary>
        static byte[] Frame(Func<int, int, byte> grey)
        {
            var px = new byte[W * H * 3];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    byte g = grey(x, y);
                    int o = (y * W + x) * 3;
                    px[o] = px[o + 1] = px[o + 2] = g;
                }
            return px;
        }

        static double Linear(byte b) => Math.Pow((b / 255.0 + 0.055) / 1.055, 2.4);

        [Test]
        public void FlatSnowHasNoContrast()
        {
            var r = LensContrast.Measure(Frame((x, y) => 255), W, H, 3, false);
            Assert.That(r.Contrast, Is.EqualTo(0).Within(1e-12));
            Assert.That(r.Mean, Is.EqualTo(1).Within(1e-12), "white is linear 1");
        }

        [Test]
        public void ADarkBandHasNoSnowToMeasure()
        {
            // linear 0.05 and less: trees and shadow, under the snow floor, whatever the texture
            var r = LensContrast.Measure(Frame((x, y) => (byte)((x / 2 + y / 2) % 2 == 0 ? 60 : 30)), W, H, 3, false);
            Assert.That(r.Contrast, Is.EqualTo(0), "no snow, no spread (and not NaN)");
            Assert.That(r.Mean, Is.GreaterThan(0));
        }

        [Test]
        public void ACheckerOfSamplesSpreadsByItsStep()
        {
            // every second pixel is a sample, so samples alternate bright and dimmer snow; a 13 x 13 box holds 85 of the
            // centre's own and 84 of the other, so each high pass is 84/169 of the log step, + or -
            byte a = 255, b = 200;
            var r = LensContrast.Measure(Frame((x, y) => (x / 2 + y / 2) % 2 == 0 ? a : b), W, H, 3, false);
            double step = Math.Log(Linear(a) + 1e-3) - Math.Log(Linear(b) + 1e-3);
            Assert.That(r.Contrast, Is.EqualTo(84.0 / 169 * step).Within(1e-2 * step));
        }

        [Test]
        public void BottomUpRowsReadTheSameBand()
        {
            // the band is the lower part of the frame as seen: a checker there, flat sky above
            Func<int, int, byte> seen = (x, y) => y < H / 2 ? (byte)255 : (x / 2 + y / 2) % 2 == 0 ? (byte)255 : (byte)180;
            var topDown = Frame(seen);
            var bottomUp = Frame((x, y) => seen(x, H - 1 - y));
            var a = LensContrast.Measure(topDown, W, H, 3, false);
            var b = LensContrast.Measure(bottomUp, W, H, 3, true);
            Assert.That(a.Contrast, Is.GreaterThan(0.05));
            Assert.That((b.Contrast, b.Mean), Is.EqualTo((a.Contrast, a.Mean)));
            var flipped = LensContrast.Measure(bottomUp, W, H, 3, false);
            Assert.That(flipped.Contrast, Is.LessThan(a.Contrast), "read the wrong way up it measures the sky");
        }

        [Test]
        public void AFrameTooSmallForTheBlurMeasuresNothing()
        {
            var r = LensContrast.Measure(new byte[10 * 10 * 4], 10, 10, 4, false);
            Assert.That(r.Contrast, Is.EqualTo(0));
            Assert.That(double.IsNaN(r.Mean), Is.False);
        }

        [Test]
        public void AShortBufferThrows() =>
            Assert.Throws<ArgumentException>(() => LensContrast.Measure(new byte[100], W, H, 3, false));
    }
}
