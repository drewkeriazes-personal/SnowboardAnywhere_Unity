using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>L2 and R2 in the air: they turn him with the stick's own spin, and only when he meant them to.</summary>
    public class AirSpinTests
    {
        static readonly SnowTriggers[] Both = { SnowTriggers.Swing, SnowTriggers.Dig };

        static (SwingHands h, JumpShape j) At(JumpSize size, SnowTriggers how, double over = 0)
        {
            var j = JumpShape.Build(size, 0, 0, 0, SwingHands.Slope);
            var g = ParkPlane.Falling(SwingHands.Slope);
            g.Edits = new TerrainEdits(); g.Edits.Add(j);
            var h = new SwingHands(j.ClearSpeed + over, how, ground: g);
            h.R.Y = j.LipS - j.ClearSpeed * 1.2; h.R.Z = g.groundHeight(0, h.R.Y);
            return (h, j);
        }

        static double ToLip(SwingHands h, JumpShape j) => (j.LipS - h.R.Y) / Math.Max(1, h.R.Speed);

        /// <summary>how far he spins in half a second of air (degrees, + right), popped, the hands from `from` on</summary>
        static double Spun(SnowTriggers how, double left, double right, double stick, bool wound = false)
        {
            var (h, j) = At(JumpSize.Medium, how);
            bool flew = false;
            for (int n = 0; n < 480 && !(flew && h.R.AirTime > 0.5); n++)
            {
                double to = ToLip(h, j);
                flew |= !h.R.OnGround;
                bool on = flew || wound && to < 0.4;
                h.Now.Jump = !flew && to < 0.5 && to > 0.02 ? 1 : 0;
                h.L2 = on ? left : 0; h.R2 = on ? right : 0; h.X = on ? stick : 0;
                h.Step();
            }
            return h.R.Spin / D;
        }

        [Test]
        public void EachTurnsHimItsWayAsTheStickDoesAndDeeperIsFaster([ValueSource(nameof(Both))] SnowTriggers how)
        {
            double full = Spun(how, 0, 1, 0), stick = Spun(how, 0, 0, 1);
            Assert.That(full, Is.GreaterThan(30));
            Assert.That(full, Is.EqualTo(stick).Within(5), "the stick's own rate");
            Assert.That(Spun(how, 1, 0, 0), Is.EqualTo(-full).Within(0.5));
            Assert.That(Spun(how, 0, 0.4, 0), Is.InRange(0.15 * full, 0.6 * full), "a light squeeze");
            Assert.That(Spun(how, 0, 1, 1), Is.EqualTo(stick).Within(5), "both together are no faster");
            Assert.That(Math.Abs(Spun(how, 1, 0, 1)), Is.LessThan(5), "against each other");
            Assert.That(Math.Abs(Spun(how, 1, 1, 0)), Is.LessThan(5), "both triggers");
        }

        [Test]
        public void ClassicsTriggersDoNotSpinHim() => Assert.That(Spun(SnowTriggers.Classic, 0, 1, 0), Is.EqualTo(0));

        [Test]
        public void SqueezedAsTheJumpChargesItWindsUpAndTheBoardHoldsItsLine([ValueSource(nameof(Both))] SnowTriggers how)
        {
            var (h, j) = At(JumpSize.Medium, how);
            double off = 0;
            while (h.R.OnGround && h.T < 3)
            {
                double to = ToLip(h, j);
                h.Now.Jump = to < 0.5 && to > 0.02 ? 1 : 0; h.R2 = to < 0.4 ? 1 : 0;
                h.Step();
                if (h.R.OnGround) off = Math.Max(off, Math.Max(Math.Abs(h.Off), Math.Abs(h.Turned)));
            }
            Assert.That(off, Is.LessThan(1), "degrees off his line on the ramp");
            Assert.That(Spun(how, 0, 1, 0, wound: true), Is.GreaterThan(1.5 * Spun(how, 0, 1, 0)), "wound up he spins faster");
        }

        [Test]
        public void ASpeedCheckHeldOffTheLipDoesNotSpinHim([Values(0.2, 0.5, 1)] double before, [Values] bool pops)
        {
            var (h, j) = At(JumpSize.Medium, SnowTriggers.Dig, over: 3);
            double most = 0;
            h.Ride(3, s =>
            {
                double to = ToLip(s, j);
                // squeezed before he thinks of the jump
                s.L2 = to < before + (pops ? 0.3 : 0) ? 0.7 : 0; s.Now.Jump = pops && to < 0.25 && to > 0.02 ? 1 : 0;
                most = Math.Max(most, Math.Abs(s.R.Spin) / D);
            });
            Assert.That((most, h.Falls.Count), Is.EqualTo((0.0, 0)));
        }

        [Test]
        public void LetGoItStopsAndHeldThroughTheLandingItNeverSwingsTheBoard([ValueSource(nameof(Both))] SnowTriggers how)
        {
            var (h, j) = At(JumpSize.Small, how);
            bool flew = false, down = false; double at = 0, brake = 0;
            h.Ride(4, s =>
            {
                flew |= s.R.AirTime > 0.1; down |= flew && s.R.OnGround;
                if (s.R.Spin > 20 * D && at == 0) at = s.T;
                // a touch to turn him, let go, then a light one again that he lands with
                s.R2 = flew && at == 0 ? 1 : at > 0 && s.T > at + 0.3 && s.T < 3 ? 0.35 : 0;
                if (at > 0 && s.T > at + 0.1 && s.T < at + 0.3) Assert.That(s.R.Spin / D, Is.LessThan(40), "it stopped");
                if (down && s.T < 3) brake = Math.Max(brake, s.R.BrakeAmt);
            });
            Assert.That((down, brake, h.Falls.Count), Is.EqualTo((true, 0.0, 0)));
            h.R2 = 1; h.Each = null; h.Ride(0.4);
            Assert.That(h.R.BrakeAmt, Is.GreaterThan(0.9), "let up and squeezed again it swings");
        }
    }
}
