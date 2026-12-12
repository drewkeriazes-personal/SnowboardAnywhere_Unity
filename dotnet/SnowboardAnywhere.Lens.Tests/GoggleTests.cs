using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Lens.Tests
{
    /// <summary>
    /// The first person goggles against TS ui/GoggleView.ts: the frame's opacity, frost, spray, the landing pulse, and the
    /// pictures.
    /// </summary>
    public class GoggleTests
    {
        const double Dt = 1 / 60.0;

        static GoggleRider Powder(double speed) => new GoggleRider { Speed = speed, OnGround = true };

        static GoggleFx Fx() { var r = new Random(1); return new GoggleFx(r.NextDouble); }

        [Test]
        public void TheFrameShowsWithTheSettingInFirstPersonOnly()
        {
            var g = Fx();
            g.Strength = 0.4;
            g.Update(Powder(0), Dt, true, true, false);
            Assert.That(g.FrameOpacity, Is.EqualTo(0.7).Within(1e-12), "0.5 + 0.5 * strength");
            g.Update(Powder(0), Dt, true, false, false);
            Assert.That(g.FrameOpacity, Is.EqualTo(0), "FP goggles off");
            Assert.That(g.Shown, Is.True, "the lens effects still run in first person");
        }

        [Test]
        public void FrostBuildsInFastPowderAndClearsSlowly()
        {
            var g = Fx();
            for (int f = 0; f < 600; f++) g.Update(Powder(20), Dt, true, true, false);
            Assert.That(g.Frost, Is.GreaterThan(0.9), "towards min(1, (20 - 6) / 14)");
            double built = g.Frost;
            var groomed = new GoggleRider { Speed = 20, OnGround = true, Groomed = 1 };
            g.Update(groomed, 1, true, true, false);
            Assert.That(g.Frost, Is.EqualTo(built * 0.88).Within(1e-9), "clears at 0.12 a second");
        }

        [Test]
        public void NoFrostOrSprayOnALiftOrSlow()
        {
            var g = Fx();
            for (int f = 0; f < 120; f++) g.Update(Powder(25), Dt, true, true, true);
            Assert.That(g.Frost, Is.EqualTo(0));
            Assert.That(g.Flakes.Count, Is.EqualTo(0));
            for (int f = 0; f < 120; f++) g.Update(Powder(5), Dt, true, true, false);
            Assert.That(g.Frost, Is.EqualTo(0), "under 6 m/s");
            Assert.That(g.Flakes.Count, Is.EqualTo(0), "under 9 m/s");
        }

        [Test]
        public void SprayIsCappedAtSixtyFlakes()
        {
            var g = Fx();
            // a skid this hard would put out hundreds a second, more than leave the view
            var r = new GoggleRider { Speed = 20, Skid = 100, OnGround = true };
            int most = 0;
            for (int f = 0; f < 60; f++)
            {
                g.Update(r, Dt, true, true, false);
                most = Math.Max(most, g.Flakes.Count);
            }
            Assert.That(most, Is.EqualTo(GoggleFx.MaxFlakes));
        }

        [Test]
        public void AHardLandingDarkensForAMoment()
        {
            var g = Fx();
            g.Update(new GoggleRider { LandingShock = 0.3 }, Dt, true, true, false);
            Assert.That(g.Dark, Is.EqualTo(0), "under 0.4");
            g.Update(new GoggleRider { LandingShock = 0.8 }, Dt, true, true, false);
            Assert.That(g.Dark, Is.EqualTo(0.44 * Math.Exp(-Dt * 5)).Within(1e-12));
            g.Update(new GoggleRider { LandingShock = 0.9 }, Dt, true, true, false);
            Assert.That(g.Dark, Is.LessThan(0.44), "a rise of 0.1 is not a new landing");
            for (int f = 0; f < 60; f++) g.Update(new GoggleRider(), Dt, true, true, false);
            Assert.That(g.Dark, Is.LessThan(0.01));
        }

        [Test]
        public void LeavingFirstPersonClearsTheLens()
        {
            var g = Fx();
            for (int f = 0; f < 120; f++)
                g.Update(new GoggleRider { Speed = 30, OnGround = true, LandingShock = f == 100 ? 1 : 0 }, Dt, true, true, false);
            Assert.That(g.Flakes.Count, Is.GreaterThan(0));
            g.Update(Powder(30), Dt, false, false, false);
            Assert.That((g.Shown, g.Flakes.Count, g.Frost, g.Dark), Is.EqualTo((false, 0, 0.0, 0.0)));
        }

        [Test]
        public void TheFrameIsDarkRoundTheEdgeAndClearInTheLens()
        {
            var f = GoggleArt.BuildFrame(200);
            float At(float[] a, double x, double y) => a[(int)(y * 200) * 200 + (int)(x * 200)];
            Assert.That(At(f.Dark, 0.01, 0.01), Is.EqualTo(0.96).Within(0.01), "the corner");
            Assert.That(At(f.Dark, 0.5, 0.98), Is.EqualTo(0.96).Within(0.01), "under the nose bridge");
            Assert.That(At(f.Dark, 0.5, 0.5), Is.EqualTo(0).Within(0.001), "the middle of the lens");
            Assert.That(At(f.Dark, 0.5, 0.92), Is.EqualTo(0.96).Within(0.01), "the nose bridge");
            Assert.That(At(f.Dark, 0.4, 0.9), Is.EqualTo(0).Within(0.01), "beside the nose");
            Assert.That(At(f.Tint, 0.5, 0.46), Is.EqualTo(0), "clear inside 55% of the gradient");
            Assert.That(At(f.Tint, 0.03, 0.5), Is.InRange(0.03, 0.16), "toward the rim");
            Assert.That(At(f.Tint, 0.03, 0.5), Is.GreaterThan(At(f.Tint, 0.15, 0.5)), "rising outward");
            Assert.That(At(f.Light, 0.02, 0.02), Is.GreaterThan(0.05), "the glare in the top left");
            Assert.That(At(f.Light, 0.9, 0.9), Is.EqualTo(0), "none bottom right");
        }

        [Test]
        public void FrostIsDenseAtTheCornersAndClearInTheMiddle()
        {
            var r = new Random(3);
            int w = 320, h = 180;
            var a = GoggleArt.Frost(w, h, r.NextDouble);
            Assert.That(a[0], Is.GreaterThan(0.5));
            Assert.That(a[(h - 1) * w + w - 1], Is.GreaterThan(0.5));
            Assert.That(a[(h / 2) * w + w / 2], Is.EqualTo(0));
        }
    }
}
