using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>L2 and R2 in the air: part way they hold the board across, and held to the end they turn him with the stick's own spin.</summary>
    public class AirSpinTests
    {
        /// <summary>as far as a trigger brings the board (degrees)</summary>
        const double Across = 84;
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

        /// <summary>how far the board has come round after `air` s of it (degrees, + right), popped, the hands on from the pop or the charge</summary>
        static double Spun(SnowTriggers how, double left, double right, double stick, bool wound = false, double air = 0.5)
        {
            var (h, j) = At(JumpSize.Medium, how);
            bool flew = false;
            for (int n = 0; n < 480 && !(flew && h.R.AirTime > air); n++)
            {
                double to = ToLip(h, j);
                flew |= !h.R.OnGround;
                bool on = flew || wound && to < 0.4;
                h.Now.Jump = !flew && to < 0.5 && to > 0.02 ? 1 : 0;
                h.L2 = on ? left : 0; h.R2 = on ? right : 0; h.X = on ? stick : 0;
                h.Step();
            }
            return (h.R.Spin + angle(h.R.BoardYaw - h.R.Heading) * D) / D;
        }

        [Test]
        public void HeldToTheEndItKeepsTurningHimAtTheSticksOwnRate([ValueSource(nameof(Both))] SnowTriggers how,
            [Values(-0.3, 0, 0.3)] double drifts)
        {
            double Rate(double left, double right, double stick) =>
                (Spun(how, left, right, stick, air: 1.1) - Spun(how, left, right, stick, air: 0.8)) / 0.3;
            double stick = Rate(0, 0, 1);
            Assert.That(Spun(how, 0, 1, drifts, air: 1.1), Is.GreaterThan(Across + 45), "round past across");
            Assert.That(Rate(0, 1, drifts), Is.InRange(0.6 * stick, stick + 15), "right, a drifting thumb does not stop it");
            Assert.That(Rate(1, 0, drifts), Is.InRange(-stick - 15, -0.6 * stick), "left");
        }

        [Test]
        public void WithTheStickEachTurnsHimAtTheSticksOwnRate([ValueSource(nameof(Both))] SnowTriggers how)
        {
            double Rate(double left, double right, double stick) =>
                (Spun(how, left, right, stick, air: 1.1) - Spun(how, left, right, stick, air: 0.8)) / 0.3;
            double stick = Rate(0, 0, 1);
            Assert.That(stick, Is.GreaterThan(100));
            Assert.That(Rate(0, 1, 1), Is.EqualTo(stick).Within(5), "both together are no faster");
            Assert.That(Rate(1, 0, -1), Is.EqualTo(-stick).Within(5));
            Assert.That(Rate(1, 0, 1), Is.InRange(0.5 * stick, 0.75 * stick), "against each other the stick wins, and is held back");
            Assert.That(Rate(0, 0.5, 1), Is.EqualTo(stick).Within(5), "a light one takes nothing off the stick");
            Assert.That(Math.Abs(Spun(how, 1, 1, 0)), Is.LessThan(5), "both triggers");
            Assert.That(Math.Abs(Spun(how, 1, 0.7, 0)), Is.LessThan(5), "both, one deeper");
        }

        [TestCase(0.3, 16)]
        [TestCase(0.5, 37)]
        [TestCase(0.7, 66)]
        public void PartWayTheBoardComesThatFarAcrossAndBack(double travel, double degrees)
        {
            foreach (double side in new[] { -1.0, 1 })
            {
                Assert.That(Spun(SnowTriggers.Dig, side < 0 ? travel : 0, side > 0 ? travel : 0, 0) * side, Is.EqualTo(degrees).Within(4));
                var (h, j) = At(JumpSize.Medium, SnowTriggers.Dig);
                double across = double.NaN, from = double.NaN;
                while (!(h.R.AirTime > 0.9) && h.T < 4)
                {
                    double to = ToLip(h, j);
                    bool air = !h.R.OnGround;
                    h.Now.Jump = !air && to < 0.5 && to > 0.02 ? 1 : 0;
                    bool on = air && h.R.AirTime < 0.5;
                    h.L2 = on && side < 0 ? travel : 0; h.R2 = on && side > 0 ? travel : 0;
                    h.Step();
                    if (on && double.IsNaN(from)) from = h.T;
                    if (double.IsNaN(across) && Math.Abs(h.R.BoardYaw - h.R.Heading) / D > 0.9 * degrees) across = h.T - from;
                }
                Assert.That(across, Is.LessThan(0.25), "as quick as on a rail (s)");
                Assert.That((h.R.Spin, h.R.BoardYaw - h.R.Heading), Is.EqualTo((0.0, 0.0)), "back in line");
            }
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
            Assert.That(Spun(how, 0, 1, 0, wound: true), Is.GreaterThan(1.2 * Spun(how, 0, 1, 0)), "wound up he spins faster");
            Assert.That(Spun(how, 0, 1, -0.3, wound: true), Is.GreaterThan(120), "and a thumb that drifts does not stop it");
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
                if (s.R.AirTime > 0.2) most = Math.Max(most, s.R.BrakeAmt);
            });
            Assert.That((most, h.Falls.Count), Is.EqualTo((0.0, 0)));
        }

        [Test]
        public void PoppedOnOpenSnowTheBoardAnswersAtOnceAndRolledOffABumpItDoesNot([Values] bool pops)
        {
            var h = new SwingHands(12, SnowTriggers.Dig);
            h.Ride(0.6, s => s.Now.Jump = pops ? 1 : 0);
            h.Now.Jump = 0;
            if (!pops) { h.R.OnGround = false; h.R.Vz += 3; h.R.LateFrom = Tuning.LateNever; }
            h.Ride(0.3, s => s.R2 = s.R.OnGround ? 0 : 0.6);
            Assert.That(h.R.OnGround, Is.False);
            Assert.That(h.R.BrakeAmt, pops ? Is.GreaterThan(0.4) : Is.EqualTo(0));
        }

        [Test]
        public void WindingUpCostsNoSpeed()
        {
            double Lip(double pull)
            {
                var (h, j) = At(JumpSize.Medium, SnowTriggers.Dig);
                while (h.R.OnGround && h.T < 3)
                {
                    double to = ToLip(h, j);
                    h.Now.Jump = to < 0.8 && to > 0.02 ? 1 : 0; h.R2 = to < 0.7 ? pull : 0;
                    h.Step();
                }
                return h.R.Speed;
            }
            Assert.That(Lip(1), Is.EqualTo(Lip(0)).Within(0.01));
        }

        [TestCase(120, 180)]
        [TestCase(185, 180)]
        [TestCase(300, 360)]
        public void LetGoHeComesOutAlongHisTravel(double at, double lands)
        {
            foreach (double side in new[] { -1.0, 1 })
            {
                var (h, j) = At(JumpSize.Medium, SnowTriggers.Dig);
                bool flew = false, done = false; double spun = double.NaN;
                h.R.Landed += l => { if (double.IsNaN(spun)) spun = l.Spin; };
                h.Ride(4, s =>
                {
                    double to = ToLip(s, j);
                    flew |= !s.R.OnGround; done |= Math.Abs(s.R.Spin) > at * D;
                    s.Now.Jump = !flew && to < 0.6 && to > 0.02 ? 1 : 0;
                    bool on = !done && to < 0.45;
                    s.L2 = on && side < 0 ? 1 : 0; s.R2 = on && side > 0 ? 1 : 0;
                });
                Assert.That(spun, Is.EqualTo(lands).Within(5));
                Assert.That(h.Falls, Is.Empty);
            }
        }

        [Test]
        public void ASpinHeldThroughTheLandingWaitsForANewSqueeze([ValueSource(nameof(Both))] SnowTriggers how)
        {
            var (h, j) = At(JumpSize.Small, how);
            bool flew = false, down = false; double brake = 0;
            h.Ride(3, s =>
            {
                double to = ToLip(s, j);
                flew |= s.R.AirTime > 0.1; down |= flew && s.R.OnGround;
                s.Now.Jump = !flew && to < 0.5 && to > 0.02 ? 1 : 0;
                s.R2 = to < 0.4 ? 1 : 0;
                if (down) brake = Math.Max(brake, s.R.BrakeAmt);
            });
            Assert.That((down, brake), Is.EqualTo((true, 0.0)));
        }

        [Test]
        public void ABoardHeldAcrossAsHeLandsGoesOnAsASwingThatBuildsUp([ValueSource(nameof(Both))] SnowTriggers how)
        {
            var (h, j) = At(JumpSize.Small, how, over: 4);
            double at = double.NaN, hard = 0, was = 0; bool flew = false;
            h.Ride(4, s =>
            {
                flew |= s.R.AirTime > 0.2;
                if (flew && s.R.OnGround && double.IsNaN(at)) at = s.T;
                if (s.T > at + 0.02 && s.T < at + 0.1) hard = Math.Max(hard, (was - s.R.Speed) / DT);
                was = s.R.Speed;
                double to = ToLip(s, j);
                // a hard check before the lip leaves no bite behind for the landing
                s.R2 = to > 0.02 && to < 0.6 && !flew ? 1 : flew && !(s.T > at + 0.3) ? 0.7 : 0;
            });
            Assert.That(h.Falls, Is.Empty);
            Assert.That(hard, Is.LessThan(5.5), "m/s^2 just after he lands");
        }
    }
}
