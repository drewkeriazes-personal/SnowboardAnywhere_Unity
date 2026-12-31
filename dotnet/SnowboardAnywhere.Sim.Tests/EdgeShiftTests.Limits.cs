using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>His weight can only be pushed so hard, and the board and the turn wait for it (<see cref="EdgeTune"/>)</summary>
    public partial class EdgeShiftTests
    {
        /// <summary>of the stick: a 10 and a 28 degree edge on a groomer</summary>
        const double Small = 0.233, Half = 0.442;

        /// <summary>the edge and the lean `lead` s on, by his edge alone</summary>
        static (double edge, double lean) Alone(Rider r, double lead = 0)
        {
            var was = r.WeightAcross;
            r.WeightAcross = default;
            var alone = (r.PredictEdge(lead), r.PredictIncline(lead));
            r.WeightAcross = was;
            return alone;
        }

        /// <summary>on the level with no fall line: only his edge turns him</summary>
        static SwingHands Level(double v, double steer, float squat = 0)
        {
            var h = new SwingHands(v, SnowTriggers.Dig, slope: 0) { Raw = true };
            h.R.FallLine = 0; h.Now.Squat = squat;
            h.Ride(0.8, s => s.X = steer);
            h.T = 0; h.Each = null;
            return h;
        }

        /// <summary>the stick thrown to the other side, and on until his weight is past `at` on the way there</summary>
        static SwingHands Crossing(double at, EdgeTune tune = null)
        {
            var h = Carving(tune: tune);
            h.X = -Full; h.Each = null;
            while (h.R.WeightAcross.At > at && h.T < 1) h.Step();
            Assert.That(h.R.WeightAcross.At, Is.LessThanOrEqualTo(at));
            return h;
        }

        [Test]
        public void TheFurtherHeGoesTheLongerItTakes([Values(5, 15, 25)] double v, [Values(On.Groomer, On.Ice, On.Powder)] object on)
        {
            double last = 0;
            foreach (double steer in new[] { Small, Half, Full })
            {
                var c = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, (On)on, DT, 0.8, steer);
                TestContext.WriteLine($"{c.From:F0} deg each side: {c.Edge:F3} s");
                Assert.That(c.Edge, Is.GreaterThan(last + 0.04));
                Assert.That(c.Fell, Is.False);
                last = c.Edge;
            }
        }

        [Test]
        public void AFullLayOverIsACommitment([Values(5, 10, 15, 20, 25)] double v, [Values(On.Groomer, On.Ice, On.Powder)] object on)
        {
            EdgeShiftMeasure.Change free = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, (On)on, DT, 0.8, Full, tune: EdgeTune.Off),
                now = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, (On)on, DT, 0.8, Full);
            TestContext.WriteLine($"90% over in {now.Edge:F3} s ({free.Edge:F3} with no limit), 1 m off the line in {now.OneMetre:F3} s ({free.OneMetre:F3})");
            Assert.That(now.Edge, Is.InRange(0.33, 0.46));
            // slow, the board turned under him with the stick, before he had moved: that waits as well
            Assert.That(now.OneMetre, Is.LessThan(free.OneMetre + (v < 9 ? 0.17 : 0.13)), "a dodge still comes");
        }

        [Test]
        public void TheBoardAnswersInTheFirstStep([Values(1, -1)] int side)
        {
            var h = Carving(steer: side * Full);
            double at = h.R.WeightAcross.At, edge = h.R.Edge;
            h.X = -side * Full; h.Each = null;
            h.Step();
            Assert.That((edge - h.R.Edge) * side, Is.GreaterThan(0));
            Assert.That((at - h.R.WeightAcross.At) * side, Is.GreaterThan(0));
            for (int i = 1; i < 4; i++) h.Step();
            Assert.That((edge - h.R.Edge) * side / D, Is.GreaterThan(3), "degrees in two frames");
        }

        [Test]
        public void TheTurnNeverRunsAheadOfHisWeight([Values(5, 12, 25)] double v, [Values(1, -1)] int side,
            [Values(Half, Full, 1)] double steer)
        {
            var h = Level(v, side * steer);
            h.X = -side * steer;
            int crossing = 0;
            while (h.R.WeightAcross.At * side > 0 && h.T < 1)
            {
                h.Step();
                if (h.R.WeightAcross.At * side <= 0) break;
                crossing++;
                Assert.That(h.R.TurnRate * side, Is.GreaterThan(-1e-9), $"{h.T:F3} s: still over the old edge, he turns no other way");
            }
            Assert.That(crossing, Is.GreaterThan(10));
            h.Ride(0.6);
            Assert.That(h.R.TurnRate * side, Is.LessThan(-0.1), "and then he does");
        }

        [Test]
        public void TheTurnIsNoMoreThanHisWeightHolds([Values(0f, 1f)] float squat, [Values(0.2, 0.35, 0.8)] double half)
        {
            var h = Level(22, 1, squat);
            double most = 0, lean = 1 - Tuning.FeelBoard.Angulation;
            for (int i = 0; i < 240 && h.Falls.Count == 0; i++)
            {
                h.X = (int)(h.T / half) % 2 == 0 ? -1 : 1;
                h.Step();
                var w = h.R.WeightAcross;
                double over = Math.Max(0, w.At * Math.Sign(h.R.Edge)) * w.Full;
                Assert.That(h.R.CarveAcc, Is.LessThan(Tuning.G * Math.Tan(over * lean) + 1e-9), $"{h.T:F3} s");
                most = Math.Max(most, h.R.CarveAcc);
            }
            Assert.That(most, Is.GreaterThan(1), "it did turn");
        }

        [Test]
        public void SentBackBeforeTheMiddleHeStillComesAcrossFirst()
        {
            var h = Crossing(0.3);
            h.X = Full;
            double rate = h.R.WeightAcross.Rate, least = 1;
            int inward = 0;
            for (int i = 0; i < 100; i++)
            {
                bool comes = h.R.WeightAcross.At > 0 && h.R.WeightAcross.Rate < 0;
                h.Step();
                var w = h.R.WeightAcross;
                if (comes) { inward++; Assert.That(w.Rate - rate, Is.LessThan(EdgeTune.Real.Push * DT + 1e-9), "nothing there could stop him"); }
                rate = w.Rate; least = Math.Min(least, w.At);
            }
            Assert.That(inward, Is.GreaterThan(3));
            Assert.That(least, Is.InRange(-0.3, 0.2), "carried on, but not over to the other edge");
            Assert.That(h.R.Edge / D, Is.GreaterThan(40), "back on the edge he had");
            Assert.That(h.Falls, Is.Empty);
        }

        [TestCase(0.05), TestCase(-0.05)]
        public void LetGoNearTheMiddleHeStopsThere(double at)
        {
            var h = Crossing(at);
            h.X = 0;
            double most = 0;
            for (int i = 0; i < 60; i++) { h.Step(); most = Math.Min(most, h.R.WeightAcross.At); }
            Assert.That(most, Is.GreaterThan(-0.3));
            Assert.That(h.R.WeightAcross.At, Is.EqualTo(0).Within(0.02));
        }

        [Test]
        public void ATuckInASteadyCarveIsNoSnapInTheTurn()
        {
            (double jump, double cap) Tucks(EdgeTune tune)
            {
                var r = new Rider(new PlaneGround(15), null) { SnowTriggers = SnowTriggers.Dig, EdgeTune = tune };
                r.Surface.Groomed = 1; r.Reset(0, 0, 0); r.Vy = r.Speed = 15; r.Vz = -Math.Tan(15 * D) * 15;
                for (int i = 0; i < 120; i++) r.Update(DT, new Input { Steer = 0.7 });
                double jump = 0, was = r.CarveAcc, cap = r.EdgeTarget;
                for (int i = 0; i < 30; i++)
                {
                    r.Update(DT, new Input { Steer = 0.7, Tuck = true });
                    jump = Math.Max(jump, Math.Abs(r.CarveAcc - was)); was = r.CarveAcc;
                }
                return (jump, r.EdgeTarget / cap);
            }
            var (now, share) = Tucks(EdgeTune.Real);
            Assert.That(share, Is.LessThan(0.95), "the tuck takes edge");
            Assert.That(now, Is.EqualTo(Tucks(EdgeTune.Off).jump).Within(0.02));
        }

        [Test]
        public void ASwingPressedMidChangeGoesAndComesBack()
        {
            var h = Crossing(0.2);
            h.Ride(0.5, s => s.L2 = 0.8);
            h.Ride(1, s => s.L2 = 0);
            Assert.That(h.R.Edge / D, Is.LessThan(-40));
            Assert.That(h.R.WeightAcross.At, Is.EqualTo(h.R.Edge / h.R.WeightAcross.Full).Within(0.03));
            Assert.That(h.Falls, Is.Empty);
        }

        /// <summary>over many speeds, since a change that only just holds at one washes out at the next, with or without the limit</summary>
        [Test]
        public void HardCarvesThroughAChangeWashOutNoMoreOften([Values(On.Groomer, On.Ice)] object on)
        {
            int Falls(EdgeTune tune)
            {
                int fell = 0;
                foreach (double half in new[] { 0.5, 0.8, 1.2 })
                    for (double v = 8; v <= 26; v += 0.5)
                    {
                        var h = new SwingHands(v, SnowTriggers.Dig, (On)on);
                        h.R.EdgeTune = tune; h.Now.Squat = 1;
                        h.Each = s => s.X = (int)(s.T / half) % 2 == 0 ? 1 : -1;
                        while (h.T < 4 && h.Falls.Count == 0) h.Step();
                        if (h.Falls.Count > 0) fell++;
                    }
                return fell;
            }
            int free = Falls(EdgeTune.Off), now = Falls(EdgeTune.Real);
            TestContext.WriteLine($"{now} of 111 fell, {free} with no limit");
            Assert.That(now, Is.LessThanOrEqualTo(free + 2));
        }

        [TestCase(true), TestCase(false)]
        public void OffTheLawHisWeightHoldsNothingBack(bool air)
        {
            var h = Carving();
            var r = h.R;
            h.Now.Jump = air ? 1 : 0;
            h.Ride(0.5, s => s.X = Full);
            h.X = -Full; h.Each = null;
            while (r.WeightAcross.At > -0.05 && h.T < 2) h.Step();
            h.Now.Jump = 0;
            if (air)
            {
                while (r.OnGround && h.T < 3) h.Step();
                for (int i = 0; i < 3; i++) h.Step();
                Assert.That(r.OnGround, Is.False);
            }
            else r.SnowTriggers = SnowTriggers.Classic;
            Assert.That(r.WeightAcross.Full, Is.GreaterThan(0), "it is still there");
            r.Edge = 0.6; // the side he has left
            Assert.That(r.PredictIncline(0), Is.GreaterThan(0.2));
            foreach (double lead in new[] { 0, 0.12 })
                Assert.That((r.PredictEdge(lead), r.PredictIncline(lead)), Is.EqualTo(Alone(r, lead)), $"{lead} s on");
        }

        [Test]
        public void ABadStickLeavesNothingBehind()
        {
            var h = Carving();
            h.Ride(0.1, s => s.X = double.NaN);
            h.Ride(0.8, s => s.X = Full);
            Assert.That(double.IsFinite(h.R.WeightAcross.At + h.R.WeightAcross.Rate + h.R.X + h.R.Heading));
            Assert.That(h.R.Edge / D, Is.GreaterThan(50));
        }

        [Test]
        public void FromAlmostAStopHeGetsOntoAnEdge()
        {
            var h = new SwingHands(1, SnowTriggers.Dig) { Raw = true };
            h.Ride(1, s => { s.X = 1; Assert.That(double.IsFinite(s.R.Edge + s.R.WeightAcross.At + s.R.TurnRate)); });
            Assert.That(h.R.Edge / D, Is.GreaterThan(5));
            Assert.That(angle(h.R.Heading - h.Heading0), Is.GreaterThan(10), "and he turns");
        }

        [Test]
        public void TheSpinOnTheSnowTakesNoLimit([Values(1, -1)] int side)
        {
            List<(double, double, double, double)> Spins(EdgeTune tune)
            {
                var h = new SwingHands(12, SnowTriggers.Dig);
                h.R.EdgeTune = tune;
                var path = new List<(double, double, double, double)>();
                h.Ride(1, s =>
                {
                    s.Now.Skate = 1; s.Y = -0.6;
                    if (side > 0) s.R2 = 1; else s.L2 = 1;
                    path.Add((s.R.X, s.R.Y, s.R.Edge, s.R.BoardYaw));
                });
                Assert.That(h.R.Triggers.Flat);
                Assert.That(h.R.WeightAcross.Full, Is.GreaterThan(0));
                return path;
            }
            Assert.That(Spins(EdgeTune.Real), Is.EqualTo(Spins(EdgeTune.Off)));
        }

        [Test]
        public void ClassicArcadeAndSkisDoNotReadTheKnobs([Values("classic", "arcade", "skis")] string who)
        {
            List<(double, double, double, double)> Rides(EdgeTune tune)
            {
                var r = new Rider(new PlaneGround(15), null)
                {
                    SnowTriggers = who == "classic" ? SnowTriggers.Classic : SnowTriggers.Dig,
                    JumpMode = who == "arcade" ? JumpMode.Arcade : JumpMode.Real,
                    Discipline = who == "skis" ? Discipline.Ski : Discipline.Board,
                    EdgeTune = tune,
                };
                r.Surface.Groomed = 1; r.Reset(0, 0, 0); r.Vy = r.Speed = 15; r.Vz = -Math.Tan(15 * D) * 15;
                var path = new List<(double, double, double, double)>();
                for (int i = 0; i < 360; i++)
                {
                    r.Update(DT, new Input { Steer = i / 60 % 2 == 0 ? 1 : -1, Squat = i > 200 });
                    path.Add((r.X, r.Y, r.Edge, r.PredictIncline(0.12)));
                }
                return path;
            }
            Assert.That(Rides(EdgeTune.Parse("push=1,ankle=0", JumpMode.Real)), Is.EqualTo(Rides(EdgeTune.Off)));
        }

        [Test]
        public void SlowTheBoardTurnsWithHisWeightNotTheStick([Values(1, -1)] int side)
        {
            double Swings(EdgeTune tune)
            {
                var h = Carving(5, steer: side * Full, tune: tune);
                double was = h.R.TurnRate;
                h.X = -side * Full; h.Each = null;
                h.Step();
                return (was - h.R.TurnRate) * side;
            }
            Assert.That(Swings(EdgeTune.Off), Is.GreaterThan(0.5), "rad/s in one step, straight from the stick");
            Assert.That(Swings(EdgeTune.Real), Is.LessThan(0.15));
        }

        [Test]
        public void InMogulsHeGoesOverQuicker()
        {
            double Crosses(On on) => EdgeShiftMeasure.Over(5, SnowTriggers.Dig, on, DT, 0.8, Full).Weight;
            Assert.That(Crosses(On.Moguls), Is.LessThan(Crosses(On.Groomer) - 0.05));
        }

        /// <summary>where the bumps are decides a single dodge, so the middle of many; much faster he is in the air for half of it</summary>
        [Test]
        public void ADodgeInMogulsIsInTime()
        {
            double Middle(EdgeTune tune)
            {
                var all = new List<double>();
                for (double v = 5; v < 12.5; v += 0.5)
                    foreach (int side in new[] { 1, -1 })
                    {
                        double at = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, On.Moguls, DT, 0.8, Full, side, tune).OneMetre;
                        all.Add(double.IsNaN(at) ? 9 : at);
                    }
                all.Sort();
                return all[all.Count / 2];
            }
            double free = Middle(EdgeTune.Off), now = Middle(EdgeTune.Real);
            TestContext.WriteLine($"1 m off the line in {now:F3} s, {free:F3} with no limit");
            Assert.That(now, Is.LessThan(free + 0.08));
        }

        /// <summary>the number on the Weight delay time slider is the time he takes</summary>
        [Test]
        public void HeTakesTheTimeHeIsGiven([Values(0.26, 0.32, 0.38, 0.5, 0.6, 0.8)] double seconds, [Values(15, 25)] double v)
        {
            var tune = EdgeTune.Parse("push=" + EdgeTune.PushFor(seconds).ToString("R", CultureInfo.InvariantCulture), JumpMode.Real);
            var c = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, On.Groomer, DT, 1.4, Full, tune: tune);
            TestContext.WriteLine($"{seconds} asked, {c.Edge:F3} s");
            Assert.That(c.Edge, Is.EqualTo(seconds).Within(0.03));
            Assert.That(c.Fell, Is.False);
        }

        [Test]
        public void HisFeetCanTurnTheBoardAheadOfHim()
        {
            double Dodges(string knobs) => EdgeShiftMeasure.Over(5, SnowTriggers.Dig, On.Groomer, DT, 0.8, Full,
                tune: EdgeTune.Parse(knobs, JumpMode.Real)).OneMetre;
            Assert.That(Dodges("feet=1"), Is.LessThan(Dodges("feet=0.5")).And.LessThan(Dodges("") - 0.04));
        }

        [Test]
        public void HisBodyGoesToTheNewSideFirst()
        {
            var h = Carving();
            Assert.That(h.R.BodyWeight.PushAcross, Is.EqualTo(0).Within(0.03), "set on an edge");
            h.X = -Full; h.Each = null;
            double toNew = 0, toOld = 0;
            for (int i = 0; i < 60; i++)
            {
                h.Step();
                toNew = Math.Max(toNew, -h.R.BodyWeight.PushAcross); toOld = Math.Max(toOld, h.R.BodyWeight.PushAcross);
            }
            TestContext.WriteLine($"{toNew:F2} to the new side, {toOld:F2} to the old");
            Assert.That(toNew, Is.GreaterThan(0.05));
            Assert.That(toOld, Is.LessThan(0.03));
            h.Ride(0.5);
            Assert.That(h.R.BodyWeight.PushAcross, Is.EqualTo(0).Within(0.03));
        }

        [Test]
        public void TheKnobsMoveIt()
        {
            double Takes(string knobs) => EdgeShiftMeasure.Over(15, SnowTriggers.Dig, On.Groomer, DT, 0.8, Full,
                tune: EdgeTune.Parse(knobs, JumpMode.Real)).Edge;
            Assert.That(Takes("push=45"), Is.LessThan(Takes("") - 0.02));
            Assert.That(Takes("off"), Is.LessThan(Takes("push=45") - 0.02));
            Assert.That(EdgeTune.Parse(null, JumpMode.Real), Is.SameAs(EdgeTune.Real));
            Assert.That(EdgeTune.Parse("push=0", JumpMode.Real).Push, Is.GreaterThan(0), "never stuck");
            foreach (string bad in new[] { "weight=1", "push=-1", "push=NaN", "push" })
                Assert.Throws<FormatException>(() => EdgeTune.Parse(bad, JumpMode.Real), bad);
        }
    }
}
