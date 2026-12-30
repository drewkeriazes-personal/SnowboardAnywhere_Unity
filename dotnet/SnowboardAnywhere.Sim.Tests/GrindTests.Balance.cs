using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The balance on a rail in Realistic: how you land sets it, a late landing still catches, tipping off costs by the trick
    /// and the way you go, and a jump just past the end pops. Arcade and Press balance Off keep the plain grind.
    /// </summary>
    public partial class GrindTests
    {
        /// <summary>
        /// Dropped onto `j` from the air at `s` down it and `t` to its right: `over` the top (m), falling at `fall`, at `v` down
        /// the line (negative: up it) and `across` to its right, the board `turn` degrees clockwise from the travel. One step on.
        /// </summary>
        static Run Drop(JibShape j, double s, double t, double v = 6, double across = 0, double turn = 0, double over = 0.04,
            double fall = 0.5, JumpMode mode = JumpMode.Real, PressMode press = PressMode.On, Action<Rider> set = null)
        {
            j.Point(s, t, out double x, out double y);
            var run = Start(j, x, y, (v < 0 ? Math.PI : 0) + turn * D, 0, press);
            var r = run.R;
            r.JumpMode = mode;
            double slope = 0;
            r.Z = j.TopAt(s, out slope) + over;
            r.OnGround = false; r.Vx = across; r.Vy = v; r.Vz = slope * v - fall;
            set?.Invoke(r);
            Ride(run, 1 / 120.0);
            return run;
        }

        static JibShape FlatRail(double length = 8) => Jib(profile: JibProfile.Flat, length: length);

        static double Clamp1(double v) => Math.Max(-1, Math.Min(1, v));

        /// <summary>steers against the tip</summary>
        static Func<Rider, Input> Save(bool jump = false)
        {
            var inp = new Input { JumpHeld = jump };
            return r => { inp.Steer = Clamp1(-6 * r.Rail.Balance); return inp; };
        }

        [Test]
        public void WhereAndHowYouLandSetsTheBalance()
        {
            double Of(double t, double across, JumpMode mode = JumpMode.Real, PressMode press = PressMode.On)
            {
                var run = Drop(FlatRail(), 2, t, across: across, mode: mode, press: press);
                Assert.That(run.R.Grinding, $"locked on at {t} m, {across} m/s across");
                return run.R.Rail.Balance;
            }
            double centred = Of(0, 0), off = Of(0.3, 0), drift = Of(0, 1);
            Assert.That(centred, Is.EqualTo(0).Within(0.02));
            Assert.That(off, Is.InRange(0.3, 0.5), "0.3 m off");
            Assert.That(drift, Is.InRange(0.12, 0.28), "1 m/s across");
            Assert.That(Of(0.3, -1), Is.LessThan(off - 0.1), "drifting in over the rail makes up for it");
            Assert.That(Of(0.3, 1), Is.GreaterThan(off + 0.1), "drifting out adds");
            Assert.That(Of(-0.3, 0), Is.EqualTo(-off).Within(1e-6), "the other side");
            foreach (var (mode, press) in new[] { (JumpMode.Arcade, PressMode.On), (JumpMode.Real, PressMode.Off) })
                Assert.That((Of(0.3, 0, mode, press), Of(0, 1, mode, press)), Is.EqualTo((0.0, 0.0)), $"{mode}, balance {press}: as ever");
        }

        [Test]
        public void RidingUpTheLineTheBalanceIsStillToTheTravelsRight()
        {
            var up = Drop(FlatRail(), 6, 0.3, v: -6);
            Assert.That(up.R.Grinding);
            Assert.That(up.R.Rail.Balance, Is.LessThan(-0.3), "the line's right is his left");
        }

        [Test]
        public void ALandingOffToTheSideIsLostUnlessYouSteer()
        {
            var lost = Drop(FlatRail(), 0.8, 0.3, v: 5.5);
            Ride(lost, 4, until: _ => lost.Ends.Count > 0);
            Assert.That(lost.Ends.Single().How, Is.EqualTo(GrindExit.Side), "no steer");
            var saved = Drop(FlatRail(), 0.8, 0.3, v: 5.5);
            Ride(saved, 4, Save(), _ => saved.Ends.Count > 0);
            Assert.That(saved.Ends.Single().How, Is.EqualTo(GrindExit.End), "steered");
        }

        [Test]
        public void TheSameLandingDriftsTheSameWay([Range(1, 6)] int seed)
        {
            var run = Drop(FlatRail(), 2, -0.2, set: r => r.Rng.seed(seed));
            Assert.That(run.R.Rail.DriftSign, Is.EqualTo(-1));
        }

        [Test]
        public void FarOffAndDriftingOutSlidesOffAtOnce()
        {
            var run = Drop(FlatRail(), 2, 0.38, across: 3);
            Assert.That(run.LockStep, Is.GreaterThanOrEqualTo(0), "it did lock on");
            Ride(run, 0.1, until: _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Side));
            Assert.That(run.R.Vx, Is.GreaterThan(0), "off the side he was drifting to");
        }

        [Test]
        public void TheTippingEasesInAfterTheLock()
        {
            double After(string knobs)
            {
                var run = Drop(FlatRail(), 2, 0.3, set: r => r.GrindKnobs = GrindTune.Parse(knobs, JumpMode.Real));
                Ride(run, 0.25);
                Assert.That(run.R.Grinding);
                return run.R.Rail.Balance;
            }
            double eased = After(""), plain = After("ease=0");
            Assert.That(double.IsFinite(plain));
            Assert.That(eased, Is.LessThan(plain - 0.03));
        }

        [TestCase(0.3, -0.3, 3, true, TestName = "ALateLandingCatches")]
        [TestCase(0.51, -0.3, 3, true, TestName = "AWideLandingCatches")]
        [TestCase(0.64, -0.3, 3, false, TestName = "PastTheWideCatchMisses")]
        [TestCase(0.3, -0.42, 4, false, TestName = "PastTheLateCatchMisses")]
        [TestCase(0.3, -0.3, 1, false, TestName = "AHopBesideTheRailIsNotPulledUp")]
        public void TheLateCatch(double t, double over, double fall, bool catches)
        {
            var run = Drop(FlatRail(), 4, t, over: over, fall: fall);
            Ride(run, 0.1);
            Assert.That(run.LockStep >= 0, Is.EqualTo(catches));
            if (!catches) return;
            Assert.That(run.R.Z, Is.LessThan(run.R.Jibs[0].TopAt(4, out _)), "still rising to the top, not put there");
            Ride(run, 0.8, Save(), _ => run.Ends.Count > 0);
            run.R.Jibs[0].Local(run.R.X, run.R.Y, out _, out double left);
            Assert.That(Math.Abs(left), Is.LessThan(0.02), "pulled onto the line");
        }

        [Test]
        public void ALateLandingStartsFurtherOffBalance()
        {
            double usual = Drop(FlatRail(), 4, 0.3).R.Rail.Balance, late = Drop(FlatRail(), 4, 0.3, over: -0.3, fall: 3).R.Rail.Balance;
            Assert.That(late, Is.InRange(usual + 0.03, 0.95));
        }

        [Test]
        public void ThePlainGrindHasNoLateCatch()
        {
            Assert.That(Drop(FlatRail(), 4, 0.3, over: -0.3, fall: 3, mode: JumpMode.Arcade).LockStep, Is.EqualTo(-1));
            Assert.That(Drop(FlatRail(), 4, 0.3, over: -0.3, fall: 3, press: PressMode.Off).LockStep, Is.EqualTo(-1));
        }

        [Test]
        public void RidingPastOnTheShoulderIsNotCaughtWide()
        {
            var j = FlatRail();
            j.Point(-6, j.HalfTop + GrindTune.Real.Radius + GrindTune.Real.Wide - 0.02, out double x, out double y);
            var run = Start(j, x, y, 0, 6, PressMode.On);
            Ride(run, 3);
            Assert.That((run.LockStep, run.Falls.Count), Is.EqualTo((-1, 0)));
        }

        [TestCase(0.05, JumpMode.Real, PressMode.On, true)]
        [TestCase(0.15, JumpMode.Real, PressMode.On, false)]
        [TestCase(0.05, JumpMode.Arcade, PressMode.On, false)]
        [TestCase(0.05, JumpMode.Real, PressMode.Off, false)]
        public void AJumpLetGoJustPastTheEndPops(double wait, JumpMode mode, PressMode press, bool pops)
        {
            var run = Drop(Jib(), 0.8, 0, mode: mode, press: press);
            var r = run.R;
            Ride(run, 4, Save(jump: true), _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.End), "rode it out");
            Ride(run, wait, _ => new Input { JumpHeld = true });
            Assert.That((r.OnGround, r.JumpCharge > 0.1), Is.EqualTo((false, true)), "in the air with the jump still held");
            double vz = r.Vz;
            r.Update(DT, new Input { JumpReleased = true });
            Assert.That(r.Vz > vz + 0.5, Is.EqualTo(pops));
        }

        // ---- what tipping off costs: board to the rail, which way he goes, switch

        static double Cost(double turn, double side, bool sw = false, Discipline on = Discipline.Board, double v = 7)
        {
            var run = Drop(FlatRail(), 2, 0, v: v, turn: turn, set: r => { r.Switch = sw; r.Discipline = on; });
            Assert.That(run.R.Grinding, $"locked on at {turn} deg");
            return Grind.Severity(run.R, side);
        }

        [Test]
        public void OnlyASwitchSlideLostTheWorstWayFalls()
        {
            var falls = new List<string>();
            foreach (double turn in new[] { 0.0, 80, -80 })
                foreach (double side in new[] { 1.0, -1 })
                    foreach (bool sw in new[] { false, true })
                        if (Cost(turn, side, sw) >= Grind.FallAt) falls.Add($"{turn} {side} {sw}");
            Assert.That(falls, Is.EqualTo(new[] { "-80 1 True" }), "the heel edge leading, off over the back end, switch");
        }

        [Test]
        public void AFiftyFiftyRidesAwayCleanEitherSide()
        {
            foreach (bool sw in new[] { false, true })
                Assert.That(Math.Max(Cost(0, 1, sw), Cost(0, -1, sw)), Is.LessThan(Grind.SketchyAt), sw ? "switch" : "regular");
        }

        [Test]
        public void ASlideCostsMoreOverTheBackEndAndMoreSwitch()
        {
            Assert.That(Cost(-80, 1), Is.GreaterThan(Cost(-80, -1) + 0.1), "regular: over the back end against the front");
            // the mirrored slide leads with the same edge switch
            Assert.That(Cost(80, -1, true), Is.GreaterThan(Cost(-80, 1) + 0.1), "the same slide lost the same way, switch");
        }

        [Test]
        public void ASlideJustPastSquareCostsWhatOneJustShortDoes([Values(1.0, -1.0)] double side, [Values] bool sw)
        {
            Assert.That(Cost(100, side, sw), Is.EqualTo(Cost(80, side, sw)).Within(1e-9));
            Assert.That(Cost(-100, side, sw), Is.EqualTo(Cost(-80, side, sw)).Within(1e-9));
        }

        [Test]
        public void SkisAndASlowTipOffNeverFall()
        {
            Assert.That(Cost(80, 1, on: Discipline.Ski), Is.EqualTo(Cost(80, -1, on: Discipline.Ski)), "skis: no heel edge or back end");
            Assert.That(Cost(80, 1, on: Discipline.Ski), Is.LessThan(Grind.SketchyAt));
            Assert.That(Cost(-80, 1, true, v: 3), Is.LessThan(Grind.FallAt), "the worst way, slow");
        }

        /// <summary>landed `t` off the line with no steer: tipped off that side, down to the snow</summary>
        static (Run run, LandingQuality? landed) TipOff(double turn, double t, bool sw)
        {
            LandingQuality? q = null;
            var run = Drop(Jib(length: 20), 1, t, v: 8, turn: turn, set: r => { r.Switch = sw; r.Landed += l => q ??= l.Quality; });
            Ride(run, 5, until: _ => q != null);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Side), "tipped off");
            Assert.That(run.R.Rail.TipOff, Is.EqualTo(0), "settled by the landing");
            return (run, q);
        }

        [TestCase(0, 0.3, false, LandingQuality.Clean, TestName = "AFiftyFiftyOffTheToeSideRidesAway")]
        [TestCase(0, -0.3, false, LandingQuality.Clean, TestName = "AFiftyFiftyOffTheHeelSideRidesAway")]
        [TestCase(-80, -0.3, false, LandingQuality.Clean, TestName = "ASlideOffOverTheFrontRidesAway")]
        [TestCase(-80, 0.3, false, LandingQuality.Sketchy, TestName = "ASlideOffOverTheBackIsSketchy")]
        [TestCase(-80, 0.3, true, LandingQuality.Crash, TestName = "TheSameSlideSwitchFalls")]
        public void TippingOffLands(double turn, double t, bool sw, LandingQuality want)
        {
            var (run, landed) = TipOff(turn, t, sw);
            Assert.That(landed, Is.EqualTo(want));
            Assert.That(run.Falls, Is.EqualTo(want == LandingQuality.Crash ? new[] { FallReason.TipOff } : new FallReason[0]));
        }

        [Test]
        public void ATipOffsCostDoesNotOutliveAResetOrTheNextRail()
        {
            var run = Drop(Jib(length: 20), 1, 0.3, v: 8, turn: -80);
            Ride(run, 5, until: _ => run.Ends.Count > 0);
            Assert.That(run.R.Rail.TipOff, Is.GreaterThan(0), "waiting for the landing");
            run.R.Reset(0, 0, 0);
            Assert.That(run.R.Rail.TipOff, Is.EqualTo(0));
            // Update drops the grind of a rider moved from outside, so the cost is put on after one step
            var again = Drop(FlatRail(), 2, 0, over: 0.3);
            again.R.Rail.TipOff = 1;
            Ride(again, 0.5, until: r => r.Grinding);
            Assert.That((again.R.Grinding, again.R.Rail.TipOff), Is.EqualTo((true, 0.0)));
        }

        [Test]
        public void TheWeightIsInTheBoardsFrame()
        {
            (double across, double along) Of(double turn, bool sw = false, JumpMode mode = JumpMode.Real)
            {
                var run = Drop(FlatRail(), 2, 0.3, turn: turn, mode: mode, set: r => r.Switch = sw);
                Grind.Weight(run.R, out double across, out double along);
                return (across, along);
            }
            foreach (bool sw in new[] { false, true })
            {
                Assert.That(Of(0, sw).across, Is.GreaterThan(0.3), "a 50-50 leans over the board's side");
                Assert.That(Of(0, sw).along, Is.EqualTo(0).Within(1e-6));
                Assert.That(Of(80, sw).along, Is.GreaterThan(0.3), "a slide with the nose out over it tips to the nose");
                Assert.That(Of(-80, sw).along, Is.LessThan(-0.3), "and with the tail out, to the tail");
                Assert.That(Math.Abs(Of(80, sw).across), Is.LessThan(0.1));
            }
            Assert.That(Of(0, mode: JumpMode.Arcade), Is.EqualTo((0.0, 0.0)), "Arcade shows none");
        }

        [Test]
        public void AReplayMidGrindHidesItAndPutsItBack()
        {
            var run = Drop(FlatRail(), 2, 0.3);
            var r = run.R;
            double b = r.Rail.Balance;
            var next = r.Rail.Next = r.Rail.Jib;
            r.Rail.BoundAt = r.Steps - 1;
            var rp = new Replay();
            rp.samples.Add(new ReplaySample { t = 0, x = 0, y = 8, f = 1 });
            rp.overlay(r, rp.at(0), run.Ground);
            rp.overlay(r, rp.at(0), run.Ground);
            Assert.That(r.Grinding, Is.False, "the replayed rider is not on the rail");
            Assert.That(r.Rail.Coming(r), Is.False, "nor coming onto one");
            rp.restore(r);
            Assert.That((r.Grinding, r.Rail.Balance, r.Rail.Next), Is.EqualTo((true, b, next)));
        }

        [Test]
        public void TheSlowingIsOffUntilSetAndLastsAsLongAsTheGrind()
        {
            var plain = Drop(FlatRail(), 0.8, 0);
            Ride(plain, 0.25);
            Assert.That((plain.R.Grinding, Grind.TimeScale(plain.R)), Is.EqualTo((true, 1.0)), "off by default");
            var run = Drop(FlatRail(), 0.8, 0, set: r => r.GrindKnobs = GrindTune.Parse("slow=0.4", JumpMode.Real));
            Assert.That(Grind.TimeScale(run.R), Is.GreaterThan(0.98), "eases in");
            Ride(run, 0.25);
            Assert.That(Grind.TimeScale(run.R), Is.EqualTo(0.6).Within(1e-6));
            Ride(run, 0.4);
            Assert.That((run.R.Grinding, Grind.TimeScale(run.R)), Is.EqualTo((true, 0.6)), "still");
            run.R.DropGrind();
            Assert.That(Grind.TimeScale(run.R), Is.EqualTo(0.6), "no jump as he leaves it");
            Ride(run, 0.3);
            Assert.That(Grind.TimeScale(run.R), Is.EqualTo(1), "off the rail");
            run.R.Rail.Slowed = 1;
            run.R.Reset(0, 0, 0);
            Assert.That(Grind.TimeScale(run.R), Is.EqualTo(1), "nor does a new start carry it on");
        }

        [Test]
        public void TheGrindKnobsParseOverTheJumpMode()
        {
            Assert.AreSame(GrindTune.Real, GrindTune.Parse(null, JumpMode.Real));
            Assert.AreSame(GrindTune.Arcade, GrindTune.Parse(" ", JumpMode.Arcade));
            var t = GrindTune.Parse("offset=0.4, ease=0.5,switch=0", JumpMode.Real);
            Assert.AreEqual((0.4, 0.5, 0.0, GrindTune.Real.Across), (t.Offset, t.Ease, t.Switch, t.Across));
            StringAssert.StartsWith("offset=0.4,across=0.2,", t.ToString());
            foreach (string bad in new[] { "pop=1", "offset=-1", "offset=NaN", "ease" })
                Assert.Throws<FormatException>(() => GrindTune.Parse(bad, JumpMode.Real), bad);
            var r = new Rider(null, null) { GrindKnobs = t };
            Assert.AreSame(t, r.GrindTune, "the rider rides the knobs");
            r.PressMode = PressMode.Off;
            Assert.AreEqual(0, r.GrindTune.Offset, "Press balance Off keeps the plain grind");
        }
    }
}
