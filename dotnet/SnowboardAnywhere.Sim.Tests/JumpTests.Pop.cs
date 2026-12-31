using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A park jump popped off its lip: free at the right speed whatever the trick, and dearer the further past the landing.</summary>
    public partial class JumpTests
    {
        public enum Trick { None, Spin180, Spin360, Front, Back }

        /// <summary>how long before the lip a spin winds up (s): held much longer, the steer carves him off the jump</summary>
        const double Winds = 0.2;

        /// <summary>popped on the lip, the trick set up with the jump and let go as it comes round</summary>
        static Func<Rider, double, Input> Popping(JumpShape j, Trick trick = Trick.None)
        {
            var jump = HeldUntil(j, (r, s) => s >= j.LipS - 0.15);
            double turn = trick == Trick.Spin180 ? Math.PI : trick == Trick.Spin360 ? 2 * Math.PI : 0;
            int way = trick == Trick.Front ? 1 : trick == Trick.Back ? -1 : 0;
            return (r, s) =>
            {
                var i = jump(r, s);
                if (r.OnGround)
                {
                    if (s >= j.LipS - 8) i.Lean = way;
                    if (turn > 0 && s >= j.LipS - Winds * r.Speed) i.Steer = 1;
                    return i;
                }
                i.Steer = r.Spin < turn - 0.05 ? 1 : 0;
                bool flips = Math.Abs(r.Flip) < 260 * D;
                i.Tuck = flips && way > 0;
                i.Brake = flips && way < 0;
                return i;
            };
        }

        [Test]
        public void APopAtTheRightSpeedIsCleanWhateverTheTrick([ValueSource(nameof(Sizes))] JumpSize size, [Values] Trick trick)
        {
            var j = Jump(size);
            var f = Fly(j, Approach(j), Popping(j, trick));
            TestContext.WriteLine($"{size} {trick}: down at {f.LandS - j.LandingS:F1} m, a {f.Drop:F2} m drop, spun {f.Spin / D:F0}, flipped {f.Flip / D:F0}");
            Assert.That(f.LandS, Is.InRange(j.LandingS, j.EndS));
            if (trick == Trick.Spin360) Assert.That(f.Spin / D, Is.GreaterThan(330), "it comes round");
            if (trick == Trick.Front || trick == Trick.Back) Assert.That(f.Flip / D, Is.GreaterThan(300), "it goes round");
            Assert.That(f.Quality, Is.EqualTo(LandingQuality.Clean));
        }

        /// <summary>`far` and `further`: times the run-in speed that lands on the sweet spot. A Small's is slow (5.5 m/s) and its lip low</summary>
        [TestCase(JumpSize.Small, 2.9, 3.6)]
        [TestCase(JumpSize.Medium, 1.3, 1.7)]
        [TestCase(JumpSize.Large, 1.14, 1.3)]
        public void APopFarPastTheLandingCostsAndFurtherIsAFall(JumpSize size, double far, double further)
        {
            var j = Jump(size);
            double v = Approach(j);
            Flight costs = Fly(j, v * far, Popping(j)), falls = Fly(j, v * further, Popping(j));
            TestContext.WriteLine($"{size}: {costs.Drop:F2} m {costs.Quality}, {falls.Drop:F2} m {falls.Quality}");
            Assert.That(costs.LandS, Is.GreaterThan(j.RunOutS));
            Assert.That(costs.Quality, Is.EqualTo(LandingQuality.Sketchy));
            Assert.That(falls.Quality, Is.EqualTo(LandingQuality.Crash));
        }

        /// <summary>the last step of the face carries him over the lip, and a pop let go on it is the kicker's as on any before</summary>
        [Test]
        public void ThePopLetGoOnTheVeryLastStepIsStillTheKickers([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            double v = Approach(j);
            Flight Before(int steps) => Fly(j, v, HeldUntil(j, (r, s) => r.OnGround && s + (steps + 1) * r.Vy * DT >= j.LipS));
            Flight last = Before(0), sooner = Before(1);
            TestContext.WriteLine($"{size}: down at {last.LandS:F2} m, a step sooner {sooner.LandS:F2}");
            Assert.That(last.LandS, Is.EqualTo(sooner.LandS).Within(0.4));
            Assert.That(last.Quality, Is.EqualTo(LandingQuality.Clean));
        }

        /// <summary>a drop that is sketchy ridden off the lip, and clean popped: let go a moment late it is still a pop</summary>
        [Test]
        public void ALatePopIsJudgedAsOneOnTheLip()
        {
            var j = Jump(JumpSize.Large);
            var late = Fly(j, Approach(j) * 1.1, HeldUntil(j, (r, s) => !r.OnGround && r.AirTime >= 0.05));
            TestContext.WriteLine($"{late.Drop:F2} m, {late.Quality}");
            Assert.That(late.Drop, Is.InRange(AirTune.Real.Drop / 2 + 0.1, AirTune.Real.PopHard));
            Assert.That(late.Quality, Is.EqualTo(LandingQuality.Clean));
        }

        [Test]
        public void ArcadesPopsLandAsTheyDid()
        {
            var j = Jump(JumpSize.Medium);
            var f = Fly(j, Approach(j) * 1.4, Popping(j), JumpMode.Arcade);
            TestContext.WriteLine($"{f.Drop:F2} m, {f.Quality}");
            Assert.That(f.Drop, Is.InRange(AirTune.Real.PopHard + 0.2, 13));
            Assert.That(f.Quality, Is.EqualTo(LandingQuality.Clean));
        }
    }
}
