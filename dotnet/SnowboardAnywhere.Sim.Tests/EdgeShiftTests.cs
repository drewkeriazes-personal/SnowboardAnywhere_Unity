using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>From one edge to the other in Realistic: his weight, then the edge, then the turn, in good time (<see cref="EdgeShift"/>).</summary>
    public partial class EdgeShiftTests
    {
        const double Full = 0.7613; // of the stick: a 60 degree edge on a groomer

        static SwingHands Carving(double v = 15, SnowTriggers how = SnowTriggers.Dig, double steer = Full, On on = On.Groomer,
            EdgeTune tune = null)
        {
            var h = new SwingHands(v, how, on) { Raw = true };
            h.R.EdgeTune = tune ?? EdgeTune.Real;
            h.Ride(0.8, s => s.X = steer);
            h.T = 0;
            return h;
        }

        [Test]
        public void HisWeightGoesThenTheEdgeThenTheTurn([Values(10, 15, 20, 25)] double v, [Values(On.Groomer, On.Ice, On.Powder)] object on,
            [Values(1, -1)] double side, [Values] bool limit)
        {
            var c = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, (On)on, DT, 0.8, Full, side, limit ? EdgeTune.Real : EdgeTune.Off);
            TestContext.WriteLine($"weight {c.Weight:F3} edge flat {c.Flat:F3} over {c.Edge:F3} turn {c.Board:F3} s");
            Assert.That(c.Weight, Is.LessThan(c.Flat));
            // with the limit he is over in a step, and the hill turns him as soon as the old edge has nothing on it
            Assert.That(c.Board, Is.GreaterThanOrEqualTo(limit ? c.Weight : c.Weight + 0.02), "the stick never turns the board ahead of him");
            // the hill draws the board round a moment before it is flat, as the old edge lets go
            Assert.That(c.Board, Is.GreaterThan(c.Flat - 0.03));
            Assert.That(c.Board, Is.LessThan(c.Edge));
            Assert.That(c.Fell, Is.False);
        }

        [Test]
        public void WithNoLimitAQuickStickIsAQuickChangeButNoSnap([Values(5, 10, 15, 20, 25)] double v, [Values(On.Groomer, On.Ice, On.Powder, On.Moguls)] object on)
        {
            if ((On)on == On.Moguls && v > 15) Assert.Ignore("he is in the air off the bumps");
            EdgeShiftMeasure.Change was = EdgeShiftMeasure.Over(v, SnowTriggers.Classic, (On)on, DT, 0.8, Full),
                now = EdgeShiftMeasure.Over(v, SnowTriggers.Dig, (On)on, DT, 0.8, Full, tune: EdgeTune.Off);
            TestContext.WriteLine($"90% over in {now.Edge:F3} s ({was.Edge:F3} before), 1 m off the line in {now.OneMetre:F3} s ({was.OneMetre:F3})");
            Assert.That(now.Edge, Is.InRange(was.Edge + 0.01, 0.3));
            Assert.That(now.OneMetre, Is.LessThan(was.OneMetre + 0.1), "a dodge is in time");
            Assert.That(now.Fastest, Is.LessThan(was.Fastest));
        }

        [Test]
        public void WithNoLimitHisWeightIsAheadFromTheFirstStep()
        {
            var h = Carving(tune: EdgeTune.Off);
            double at = h.R.WeightAcross.At, edge = h.R.Edge / h.R.WeightAcross.Full;
            h.X = -Full; h.Each = null;
            h.Step();
            double moved = at - h.R.WeightAcross.At, rolled = edge - h.R.Edge / h.R.WeightAcross.Full;
            Assert.That(moved, Is.GreaterThan(0.03));
            Assert.That(rolled, Is.GreaterThan(0), "the edge answers at once too");
            for (int i = 0; i < 4; i++) h.Step();
            Assert.That(h.R.WeightAcross.At, Is.LessThan(h.R.Edge / h.R.WeightAcross.Full - 0.2), "well ahead of the board after 5");
        }

        [TestCase(0, 0.2, 0.02)]
        [TestCase(0.2, -0.2, 0.02)]
        [TestCase(0.5, 0.7, 0.05)]
        [TestCase(0.7, 0.3, 0.05)]
        [TestCase(0, 1, 0.05)]
        public void ASmallCorrectionStaysQuick(double from, double to, double later)
        {
            double Time(SnowTriggers how, EdgeTune tune)
            {
                double e0, end = Carving(15, how, to, tune: tune).R.Edge, t = double.NaN;
                var h = Carving(15, how, from, tune: tune);
                e0 = h.R.Edge;
                h.Each = s => s.X = to;
                while (h.T < 0.6 && double.IsNaN(t)) { h.Step(); if (Math.Abs(h.R.Edge - e0) > 0.9 * Math.Abs(end - e0)) t = h.T; }
                return t;
            }
            double was = Time(SnowTriggers.Classic, EdgeTune.Off), free = Time(SnowTriggers.Dig, EdgeTune.Off), now = Time(SnowTriggers.Dig, EdgeTune.Real);
            TestContext.WriteLine($"{now:F3} s, {free:F3} with no limit, {was:F3} in Classic");
            Assert.That(free, Is.LessThan(was + later));
            if (Math.Abs(to - from) < 0.5) Assert.That(now, Is.LessThan(free + 0.0101));
        }

        [Test]
        public void LinkedTurnsCatchNoEdge([Values(On.Groomer, On.Ice, On.Powder, On.Moguls)] object on, [Values(0.35, 0.6, 1.2)] double half)
        {
            foreach (double v in EdgeShiftMeasure.Speeds)
            {
                double risk = 0;
                var h = new SwingHands(v, SnowTriggers.Dig, (On)on, slope: 12);
                h.Ride(6, s => { s.X = (int)((s.T + half / 2) / half) % 2 == 0 ? 1 : -1; risk += s.R.CatchRisk * DT; });
                Assert.That((h.Falls.Count, risk < 0.02), Is.EqualTo((0, true)), $"{v} m/s, {risk:F3} catches due");
            }
        }

        [Test]
        public void HeldForwardHeSettlesOnTheWayDownWithNoWeave([Values(5, 12, 22)] double v)
        {
            var h = new SwingHands(v, SnowTriggers.Dig).Across(60, v);
            h.Ride(4, s => { s.X = 0; s.Y = 1; });
            double most = 0;
            h.Ride(2, s => { s.X = 0; s.Y = 1; most = Math.Max(most, Math.Abs(s.R.Edge) / D); });
            Assert.That(most, Is.LessThan(3), "degrees of edge once he is on it");
        }

        [Test]
        public void ComingDownHeStandsOverTheEdgeHeHas()
        {
            var h = Carving();
            h.Now.Jump = 1; h.Ride(0.5, s => s.X = Full);
            h.Now.Jump = 0;
            h.Ride(0.1, s => s.X = Full);
            Assert.That(h.R.OnGround, Is.False);
            while (!h.R.OnGround) h.Step();
            double landed = h.R.Edge;
            h.X = -Full; h.Each = null;
            h.Step();
            Assert.That(h.R.PredictIncline(0) / Alone(h.R).lean, Is.GreaterThan(0.8), "his turn is there from the first step");
            Assert.That(h.R.WeightAcross.At, Is.EqualTo(landed / h.R.WeightAcross.Full).Within(0.12), "not where he had it on the ramp");
            h.Ride(0.5);
            Assert.That(h.R.Edge / D, Is.LessThan(-40), "and the new edge comes");
            Assert.That(h.Falls, Is.Empty);
        }

        [Test]
        public void TurnedRoundItIsTheSameWeight()
        {
            var h = Carving();
            h.X = -Full; h.Each = null;
            for (int i = 0; i < 8; i++) h.Step();
            var r = h.R;
            double ahead = r.PredictEdge(0.12), at = r.WeightAcross.At, rate = r.WeightAcross.Rate, lean = r.PredictIncline(0.12);
            r.TurnRound();
            Assert.That(r.PredictEdge(0.12), Is.EqualTo(-ahead).Within(1e-12));
            Assert.That(r.PredictIncline(0.12), Is.EqualTo(-lean).Within(1e-12));
            Assert.That((r.WeightAcross.At, r.WeightAcross.Rate), Is.EqualTo((-at, -rate)));
        }

        [Test]
        public void AReplayShowsTheEdgeAsItWasAndGivesHisWeightBack()
        {
            var h = Carving();
            h.X = -Full; h.Each = null;
            for (int i = 0; i < 8; i++) h.Step();
            var r = h.R;
            var was = r.WeightAcross;
            Assert.That(r.PredictEdge(0.2), Is.LessThan(r.Edge - 0.3), "live, his body goes for where the edge will be");
            var rp = new Replay();
            rp.overlay(r, new ReplaySample { f = 1, e = 0.5, vy = 15 }, h.R.Pack);
            Assert.That(r.PredictEdge(0.2), Is.EqualTo(r.Edge).Within(1e-9));
            Assert.That(r.PredictIncline(0.2), Is.GreaterThan(0.2), "and leans on that edge alone");
            rp.restore(r);
            Assert.That((r.WeightAcross.At, r.WeightAcross.Rate, r.WeightAcross.Full), Is.EqualTo((was.At, was.Rate, was.Full)));
        }

        [Test]
        public void WithNoLimitTheBodySeesHisWeightGoFirstAndNothingInASteadyCarve()
        {
            var h = Carving(tune: EdgeTune.Off);
            Assert.That(h.R.BodyWeight.PushAcross, Is.EqualTo(0).Within(0.03), "set on an edge");
            h.X = -Full; h.Each = null;
            double most = 0;
            for (int i = 0; i < 12; i++) { h.Step(); most = Math.Min(most, h.R.BodyWeight.PushAcross); }
            Assert.That(most, Is.InRange(-0.6, -0.3), "toward the new edge");
            Assert.That(h.R.Edge, Is.GreaterThan(0), "with the board still on the old one");
            h.Ride(0.8);
            Assert.That(h.R.BodyWeight.PushAcross, Is.EqualTo(0).Within(0.03));
        }

        [Test]
        public void ASwingTakesTheEdgeAndGivesItBack()
        {
            var h = Carving(12);
            h.Ride(0.6, s => { s.X = Full; s.R2 = 0.8; });
            Assert.That(Math.Abs(h.R.Edge) / D, Is.LessThan(3), "across, the brake's edge has it");
            h.Ride(1, s => { s.X = Full; s.R2 = 0; });
            Assert.That(h.R.Edge / D, Is.GreaterThan(40));
            Assert.That(double.IsFinite(h.R.WeightAcross.At + h.R.Edge + h.R.X));
        }

        [Test]
        public void ClassicArcadeAndSkisRollAsBefore([Values("classic", "arcade", "skis")] string who)
        {
            var r = new Rider(new PlaneGround(15), null)
            {
                SnowTriggers = who == "classic" ? SnowTriggers.Classic : SnowTriggers.Dig,
                JumpMode = who == "arcade" ? JumpMode.Arcade : JumpMode.Real,
                Discipline = who == "skis" ? Discipline.Ski : Discipline.Board,
            };
            r.Surface.Groomed = 1; r.Reset(0, 0, 0); r.Vy = r.Speed = 15;
            for (int i = 0; i < 100; i++) r.Update(DT, new Input { Steer = 1 });
            double edge = r.Edge;
            r.Update(DT, new Input { Steer = -1 });
            Assert.That(edge - r.Edge, Is.EqualTo(Tuning.FeelFor(r.Discipline).Roll * Tuning.EdgeSnap * Tuning.Step).Within(1e-9));
            Assert.That(r.WeightAcross.Full, Is.Zero);
        }
    }
}
