using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The order his body turns in, drawn as RiderView eases it: the chest, then the hips, then the board.</summary>
    public class BodyLeadTests
    {
        /// <summary>RiderView's: the lead's lag (s) and most (rad), the hips' share of it, the pose's ease (1/s), the board's lag (s)</summary>
        const double Lag = 0.045, Most = 0.5, Hips = 0.5, Pose = 10, Board = 0.02;

        /// <summary>when the head, chest, hips and board are first `past` degrees round from the squeeze on (s), and the chest ahead at the end</summary>
        static (double head, double chest, double hips, double board, double ahead, double led) Turned(bool air, bool wound, double pull, double stick,
            double side, double past = 10, double seconds = 0.35)
        {
            var j = JumpShape.Build(JumpSize.Medium, 0, 0, 0, SwingHands.Slope);
            var g = ParkPlane.Falling(SwingHands.Slope);
            if (air) { g.Edits = new TerrainEdits(); g.Edits.Add(j); }
            var h = new SwingHands(j.ClearSpeed, SnowTriggers.Dig, ground: g);
            h.R.Y = air ? j.LipS - j.ClearSpeed * 1.2 : 0; h.R.Z = g.groundHeight(0, h.R.Y);
            double from = double.NaN, x = 0, v = 0, drawn = 0, chest = 0, head = 0, board = 0; double led = 0; var at = new[] { double.NaN, double.NaN, double.NaN, double.NaN };
            while (!(h.T > from + seconds) && h.T < 4)
            {
                double to = (j.LipS - h.R.Y) / Math.Max(1, h.R.Speed);
                bool flies = air && !h.R.OnGround, starts = air ? flies : h.T > 0.2;
                h.Now.Jump = air && !flies && to < 0.5 && to > 0.02 ? 1 : 0;
                bool on = starts || wound && to < 0.45;
                h.R2 = on && side > 0 ? pull : 0; h.L2 = on && side < 0 ? pull : 0; h.X = on ? stick * side : 0;
                if (starts && double.IsNaN(from)) from = h.T;
                h.Step();
                if (double.IsNaN(from)) continue;
                var lead = h.R.BodyLead;
                double w = 2 / Lag;
                v += (w * w * (Math.Max(-Most, Math.Min(Most, lead.Chest)) - x) - 2 * w * v) * DT; x += v * DT;
                chest += (x + v / Pose - chest) * DT * Pose; head += (lead.Head - head) * DT * Pose;
                board = (h.R.Spin + angle(h.R.BoardYaw - h.R.Heading) * D) * side / D;
                drawn += (board - drawn) * (1 - Math.Exp(-DT / Board));
                var yaw = new[] { drawn + (chest + head) * side / D, drawn + chest * side / D, drawn + Hips * chest * side / D, drawn };
                if (drawn < past) led = chest * side / D;
                for (int k = 0; k < 4; k++) if (double.IsNaN(at[k]) && yaw[k] >= past) at[k] = h.T - from;
            }
            TestContext.WriteLine($"head {f(at[0])}, chest {f(at[1])}, hips {f(at[2])}, board {f(at[3])} s | chest ahead {f(led, 0)}' then {f(chest * side / D, 0)}'");
            return (at[0], at[1], at[2], at[3], chest * side / D, led);
        }

        [TestCase(true, false, 1, 0, TestName = "a trigger to the end in the air")]
        [TestCase(true, true, 1, 0, TestName = "a trigger wound up on the ramp")]
        [TestCase(true, false, 0, 1, TestName = "the stick in the air")]
        [TestCase(false, false, 1, 0, TestName = "a swing on the snow")]
        [TestCase(false, false, 0.5, 0, TestName = "a check on the snow")]
        public void TheChestGoesFirstThenTheHipsThenTheBoard(bool air, bool wound, double pull, double stick)
        {
            foreach (double side in new[] { -1.0, 1 })
            {
                var (head, chest, hips, board, _, led) = Turned(air, wound, pull, stick, side);
                Assert.That(chest, Is.LessThanOrEqualTo(hips).And.LessThan(board));
                Assert.That(hips, Is.LessThanOrEqualTo(board));
                Assert.That(head, Is.LessThanOrEqualTo(chest));
                Assert.That(led, Is.GreaterThan(5), "degrees the chest is ahead as the board has come 10");
            }
        }

        [Test]
        public void InASpinHeStaysAheadAndLetGoTheBoardCatchesUp()
        {
            Assert.That(Turned(true, true, 1, 0, 1, seconds: 0.5).ahead, Is.InRange(18, 30));
            var h = new SwingHands(12, SnowTriggers.Dig).Ride(0.6, s => s.R2 = 1);
            Assert.That(h.R.BodyLead.Chest, Is.EqualTo(0).Within(0.02), "across, he is where the board is");
        }

        [Test]
        public void ABoardTurnedUnderHimLeavesHisChestAlongHisTravel()
        {
            var j = JumpShape.Build(JumpSize.Medium, 0, 0, 0, SwingHands.Slope);
            var g = ParkPlane.Falling(SwingHands.Slope);
            g.Edits = new TerrainEdits(); g.Edits.Add(j);
            var h = new SwingHands(j.ClearSpeed, SnowTriggers.Dig, ground: g);
            h.R.Y = j.LipS - 5; h.R.Z = g.groundHeight(0, h.R.Y);
            while (!(h.R.AirTime > 0.5)) { h.R2 = h.R.OnGround ? 0 : 0.5; h.Step(); }
            Assert.That(h.R.BodyLead.Under, Is.EqualTo(h.R.BoardYaw - h.R.Heading).Within(1e-9).And.GreaterThan(0.4));
        }
    }
}
