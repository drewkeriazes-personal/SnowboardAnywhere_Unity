using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>R1 and L1 as flips: loaded with the jump, held in the air, and never from a press he was holding.</summary>
    public class FlipTests
    {
        /// <summary>off a medium jump, the hands by the time to the lip and the time in the air: the landing, the most he turned over, the falls</summary>
        static (Landing land, double most, SwingHands h) Off(Action<SwingHands, double, double> hands, double share = 0.97)
        {
            var h = FlipMeasure.At(JumpSize.Medium, share, out var j);
            Landing land = default; bool down = false; double most = 0;
            h.R.Landed += l => { if (!down && h.R.AirTime > 0.2) { down = true; land = l; } };
            for (int k = 0; k < 480 && !down; k++)
            {
                double to = (j.LipS - h.R.Y) / Math.Max(1, h.R.Speed);
                bool up = !h.R.OnGround && h.R.AirTime > 0;
                h.Now.Jump = !up && to < 0.6 && to > 0.03 ? 1 : 0;
                hands(h, up ? -1 : to, up ? h.R.AirTime : -1);
                h.Step();
                most = Math.Max(most, Math.Abs(h.R.Flip) / D);
            }
            return (land, most, h);
        }

        static void Load(SwingHands s, double to, double way, bool more) =>
            s.Press((to >= 0 ? to < 0.55 : more) ? way : 0);

        [Test]
        public void LoadedWithTheJumpItTakesHimRoundItsWayAndLetGoHeOpensUp([Values(-1, 1)] int way)
        {
            double turned = 0;
            var (land, _, h) = Off((s, to, air) => { Load(s, to, way, Math.Abs(s.R.Flip) < 260 * D); if (air > 0.5) turned = s.R.Flip * way; });
            Assert.That(turned, Is.GreaterThan(1));
            Assert.That(land.Flip, Is.EqualTo(350).Within(25));
            Assert.That((land.Quality, h.Falls.Count), Is.EqualTo((LandingQuality.Clean, 0)));
        }

        [Test]
        public void HeldOnTooLongHeFalls([Values(-1, 1)] int way) =>
            Assert.That(Off((s, to, air) => Load(s, to, way, true)).h.Falls, Is.Not.Empty);

        [Test]
        public void WithATriggerItIsACork([Values(-1, 1)] int way)
        {
            var (land, _, h) = Off((s, to, air) =>
            {
                Load(s, to, way, Math.Abs(s.R.Flip) < 260 * D);
                s.R2 = air >= 0 && s.R.Spin < 250 * D ? 1 : 0;
            });
            Assert.That(land.Flip, Is.EqualTo(350).Within(25));
            Assert.That(land.Spin, Is.EqualTo(360).Within(40));
            Assert.That(h.Falls, Is.Empty);
        }

        [Test]
        public void FromThePopOnItOnlyTipsHim([Values(-1, 1)] int way)
        {
            double turned = 0;
            var (_, most, h) = Off((s, to, air) => { s.Press(air > 0.05 ? way : 0); if (air > 0.5) turned = s.R.Flip * way / D; });
            Assert.That(most, Is.InRange(15, 30));
            Assert.That(turned, Is.GreaterThan(10));
            Assert.That(h.Falls, Is.Empty);
        }

        [Test]
        public void AnEndHePressesIntoTheLipStaysAPress([Values(-1, 1)] int way, [Values(0.2, 0.5)] double before)
        {
            Assert.That(Off((s, to, air) => s.Press(air >= 0 || to < 0.6 + before ? way : 0)).most, Is.LessThan(12), "popped off it");
            Assert.That(Off((s, to, air) => { s.Now.Jump = 0; s.Press(air >= 0 || to < before ? way : 0); }).most, Is.LessThan(1), "no jump");
            Assert.That(Off((s, to, air) => s.Press(air > 0.3 || to >= 0 && to < 0.6 + before ? way : 0)).most, Is.GreaterThan(60), "let up and pressed again it is a flip");
        }

        [Test]
        public void TheStickLoadsOneOnlyIfItIsPushedAfterTheJump([Values(-1, 1)] int way)
        {
            Assert.That(Off((s, to, air) => s.Y = to >= 0 && to < 0.5 || air >= 0 ? way : 0).most, Is.GreaterThan(300));
            Assert.That(Off((s, to, air) => s.Y = way).most, Is.LessThan(1), "held since the snow it is where he was going");
        }

        [Test]
        public void TheStickBalancesALoadAndNeverTurnsItOver([Values(-1, 1)] int way)
        {
            double lean = 0;
            Off((s, to, air) =>
            {
                Load(s, to, way, false);
                s.Y = to >= 0 && to < 0.3 ? -way : 0;
                if (to >= 0 && to < 0.22 && to > 0.05) { lean = s.R.Lean; Assert.That(Math.Abs(s.R.PbCorr), Is.GreaterThan(0.1)); }
            });
            Assert.That(lean * way, Is.GreaterThan(0.5));
        }

        [Test]
        public void ClassicKeepsItsButtons()
        {
            var h = FlipMeasure.At(JumpSize.Medium, 0.97, out _);
            h.R.SnowTriggers = SnowTriggers.Classic;
            h.Ride(0.3, s => s.Now.Jump = 1);
            h.Ride(0.1, s => s.Press(1));
            Assert.That(h.R.JumpCancelled, "a press while he charges cancels the jump");
        }
    }
}
