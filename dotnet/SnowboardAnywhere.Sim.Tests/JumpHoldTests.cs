using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// What holding jump costs (JumpHold): a loaded ollie or nollie rides the press balance and its release is scaled by
    /// it, a flat charge held past full bleeds away, and a press button pressed while jump is held cancels the jump into
    /// a press. Every ride goes through Rider.Update, the shipped path.
    /// </summary>
    public class JumpHoldTests
    {
        const double S = 1.0 / 60;
        static readonly int[] Seeds = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

        /// <summary>a groomed 12 degree plane falling toward +y, ridden 2 s to speed with nothing held</summary>
        static Rider Riding(int seed = 1, PressMode mode = PressMode.On, JumpMode jump = JumpMode.Real, double deg = 12)
        {
            var g = RideGround.Incline(deg);
            g.mask = new double[] { 0, 0, 1, 0 };
            var r = new Rider(g, null) { PressMode = mode, JumpMode = jump };
            r.Reset(0, 0, 0, seed);
            Run(r, 2, new Input());
            return r;
        }

        static Input In(double lean = 0, double balance = 0, bool jump = false, double press = 0, double steer = 0) =>
            new Input { Lean = lean, Balance = balance, JumpHeld = jump, PressButton = press, Steer = steer };

        static void Run(Rider r, double seconds, Input i, Func<Rider, bool> until = null)
        {
            for (int k = 0; k < (int)Math.Round(seconds / S); k++)
            {
                if (until != null && until(r)) return;
                r.Update(S, i);
            }
        }

        static void Release(Rider r, double lean = 0, double press = 0) =>
            r.Update(S, new Input { JumpReleased = true, Lean = lean, PressButton = press });

        /// <summary>S + Space for `pick` s, then S let go (the balance armed) with jump still held</summary>
        static Rider Loaded(int seed = 1, PressMode mode = PressMode.On, JumpMode jump = JumpMode.Real, double pick = 0.3)
        {
            var r = Riding(seed, mode, jump);
            Run(r, pick, In(lean: -1, jump: true));
            Run(r, S, In(jump: true));
            return r;
        }

        [Test]
        public void ALoadRidesThePressBalanceHoldsItsLeanAndCountsAsAPress()
        {
            var r = Loaded();
            var reports = new List<PressEnded>(); r.PressEnded += reports.Add;
            Assert.That(r.Pressing && r.Loading && r.PressDir == -1, "S + Space loads the tail");
            Assert.That(r.LoadArmed, "S let go: W / S balance it now");
            Run(r, 1, In(jump: true));
            Assert.That(r.Pressing && r.Loading, "still loaded with S let go");
            Assert.That(r.Lean, Is.LessThan(-0.9), "the lean holds on the loaded end");
            Assert.That(Math.Abs(r.PressBalance), Is.GreaterThan(0.02), "the needle drifts");
            Release(r);
            Assert.That(!r.OnGround && !r.Pressing && !r.Loading, "the release pops and ends the load");
            Assert.That(reports.Count == 1 && reports[0].How == PressEnd.Clean && reports[0].Dir == -1 && reports[0].Time > 1.0,
                "the load counts as the tail press it is, ended clean by the pop");
        }

        [Test]
        public void AShortLoadIsTooShortToCount()
        {
            var r = Riding();
            var reports = new List<PressEnded>(); r.PressEnded += reports.Add;
            Run(r, 0.3, In(lean: -1, jump: true));
            Release(r, lean: -1);
            Assert.That(!r.OnGround && reports.Count == 0, "a quick ollie is under the press floor (PressMinReport)");
        }

        [Test]
        public void ACaughtLoadAndASwitchLoadReportAsTheirPress()
        {
            var r = Loaded();
            var reports = new List<PressEnded>(); r.PressEnded += reports.Add;
            Run(r, 4, In(lean: -1, balance: -1, jump: true), x => !x.Pressing);
            Assert.That(reports.Count == 1 && reports[0].How == PressEnd.Slam && reports[0].Dir == -1, "caught: a tail press slam");

            var s = Riding(deg: 0);
            s.Vy = 8;
            Run(s, 0.3, In(lean: -1, jump: true));
            s.TurnRound(); s.Vx = -s.Vx; s.Vy = -s.Vy;
            var sw = new List<PressEnded>(); s.PressEnded += sw.Add;
            for (int k = 0; k < 40; k++) s.Update(S, In(balance: Math.Max(-1, Math.Min(1, -6 * s.PressBalance)), jump: true));
            Release(s);
            Assert.That(sw.Count == 1 && sw[0].Switch && sw[0].Dir == 1, "ridden switch: the heading's nose, marked switch");
        }

        [Test]
        public void ALoadHeldWithNoCorrectionIsLostEverySeed()
        {
            foreach (int seed in Seeds)
            {
                var r = Riding(seed);
                Run(r, 10, In(lean: -1, jump: true), x => x.Pressing && !x.Loading || x.Crashed > 0 || x.PressLock != 0);
                Assert.That(r.PressLock != 0 || r.Crashed > 0, $"seed {seed}: no holding a load forever (balance {r.PressBalance:0.00})");
            }
        }

        [Test]
        public void TheKeyThatPickedTheEndDoesNotBalanceUntilLetGo()
        {
            var held = Riding(3);
            Run(held, 0.6, In(lean: -1, balance: -1, jump: true));
            var armed = Loaded(3);
            Run(armed, 0.3, In(lean: -1, balance: -1, jump: true));
            Assert.That(held.Loading && !held.LoadArmed && held.PbCorr == 0, "S still down from the pick: no push");
            Assert.That(armed.PbCorr, Is.LessThan(-0.5), "S pressed again once let go: it pushes the tail");
        }

        [Test]
        public void OverPressedFastSlamsAndSpendsTheJump()
        {
            var r = Loaded();
            Run(r, 4, In(lean: -1, balance: -1, jump: true), x => !x.Pressing);
            Assert.That(r.Crashed, Is.GreaterThan(0), "the tail caught at speed: a slam");
            Assert.That(r.JumpCharge == 0 && r.JumpCancelled, "the jump went with it");
            Run(r, 0.5, In(jump: true));
            Assert.AreEqual(0, r.JumpCharge, "and does not charge again while jump is held");
        }

        [Test]
        public void OverPressedSlowStallsAndTheReleaseDoesNotPop()
        {
            var r = Riding(deg: 0);
            r.Vy = 2;
            Run(r, 0.3, In(lean: -1, jump: true));
            Run(r, S, In(jump: true));
            Run(r, 4, In(lean: -1, balance: -1, jump: true), x => !x.Pressing);
            Assert.That(r.Crashed <= 0 && r.Speed < 1, $"a stall, no crash ({r.Speed:0.00} m/s)");
            Release(r);
            Assert.That(r.OnGround, "the caught load's jump is spent");
        }

        [Test]
        public void UnderPressedDropsFlatAndPopsWithNoOllieFlex()
        {
            var r = Loaded();
            var ends = new List<PressEnd>(); r.PressEnded += e => ends.Add(e.How);
            Run(r, 4, In(balance: 1, jump: true), x => !x.Pressing);
            Assert.That(ends, Is.EqualTo(new[] { PressEnd.Flat }), "dropped flat");
            Run(r, 0.4, In(jump: true));
            Assert.That(Math.Abs(r.Lean), Is.LessThan(0.5), "the board is flat");
            Assert.That(r.JumpCharge, Is.GreaterThan(0.1), "the charge is kept");
            Release(r);
            Assert.That(!r.OnGround && r.FlipRate == 0, "a flat pop: no ollie pitch");
        }

        [Test]
        public void TheReleaseKeepsTheFlexByHowCentredItIs()
        {
            double Takeoff(double? balance)
            {
                var r = balance == null ? Riding() : Loaded();
                Run(r, balance == null ? 0.5 + 0.3 + S : 0.5, In(jump: true)); // the same charge either way
                if (balance != null) r.PressBalance = balance.Value;
                Release(r);
                return r.Vz;
            }
            double flat = Takeoff(null), centred = Takeoff(0), off = Takeoff(-0.7), edge = Takeoff(-0.95);
            Assert.That(centred, Is.GreaterThan(off), "centred pops higher than off centre");
            Assert.That(off, Is.GreaterThan(edge), "off centre higher than at the end");
            Assert.That(edge, Is.EqualTo(flat).Within(0.05), "at the end it pops as a flat jump, never worse");

            var l = Riding();
            l.Loading = true;
            double Share(double b) { l.PressBalance = b; return JumpHold.PopShare(l); }
            Assert.AreEqual(1, Share(0.25), 1e-12, "Realistic: full inside 0.25");
            Assert.AreEqual(0.4, Share(-0.7), 1e-12);
            Assert.AreEqual(0, Share(1), 1e-12);
            l.JumpMode = JumpMode.Arcade;
            Assert.AreEqual(1, Share(0.4), 1e-12, "Arcade: a wider centre");
        }

        [Test]
        public void AFlatChargeHeldPastFullBleedsAwayAndRefillsOnTheNextPress()
        {
            var r = Riding();
            Run(r, 1.5, In(jump: true));
            Assert.AreEqual(1, r.JumpCharge, "full, inside the hold");
            Run(r, 0.5, In(jump: true));
            Assert.That(r.JumpCharge, Is.LessThan(0.8).And.GreaterThan(0), "bleeding");
            Run(r, 1, In(jump: true));
            Assert.AreEqual(0, r.JumpCharge, "gone");
            Release(r);
            Assert.That(r.OnGround, "nothing to pop");
            Run(r, 0.7, In(jump: true));
            Assert.AreEqual(1, r.JumpCharge, "a new press charges again");
        }

        [Test]
        public void ALeanedChargeWithPressBalanceOffBleedsToo()
        {
            var r = Riding(mode: PressMode.Off);
            Run(r, 3, In(lean: -1, jump: true));
            Assert.That(!r.Pressing && !r.Loading, "Off: no load");
            Assert.AreEqual(0, r.JumpCharge, "no holding a jump forever");
        }

        [Test]
        public void ABalancedLoadDoesNotBleed()
        {
            var r = Loaded();
            for (int k = 0; k < 150; k++) r.Update(S, In(balance: Math.Max(-1, Math.Min(1, -6 * r.PressBalance)), jump: true));
            Assert.That(r.Loading, "held centred for 2.5 s");
            Assert.AreEqual(1, r.JumpCharge, "the drift is its limit, not the bleed");
        }

        [Test]
        public void APressButtonCancelsAJumpIntoAPress()
        {
            var r = Riding();
            var reports = new List<PressEnded>(); r.PressEnded += reports.Add;
            Run(r, 0.5, In(jump: true, steer: 1));
            Assert.That(r.JumpCharge > 0.5 && r.SpinCharge > 0.5, "charged and coiled");
            Run(r, S, In(lean: 1, press: 1, jump: true, steer: 1));
            Assert.That(r.JumpCharge == 0 && r.SpinCharge == 0 && r.JumpCancelled, "cancelled");
            Run(r, 0.5, In(lean: 1, press: 1, jump: true, steer: 1));
            Assert.That(r.Pressing && !r.Loading && r.PressDir == 1, "a nose press by the button");
            Assert.That(r.JumpCharge == 0 && r.SpinCharge == 0, "no charge or coil while it stays cancelled");
            Release(r, lean: 1, press: 1);
            Assert.That(r.OnGround && r.Pressing, "no pop on the release: the press carries on");
            Assert.That(!r.JumpCancelled, "the cancel ends with jump let go");
            Run(r, 0.6, In(lean: 1, press: 1));
            Run(r, 0.3, In());
            Assert.That(reports.Count == 1 && reports[0].How == PressEnd.Clean && reports[0].Dir == 1, "it ends as a press ends");
        }

        [Test]
        public void ACancelledLoadCarriesOnAsAPressWithItsBalance()
        {
            var r = Loaded();
            Run(r, 0.3, In(jump: true));
            r.PressBalance = 0.3;
            r.Update(S, In(lean: -1, press: -1, jump: true));
            Assert.That(r.Pressing && !r.Loading && r.PressDir == -1, "a tail press now");
            Assert.That(r.PressBalance, Is.EqualTo(0.3).Within(0.05), "with the balance it had");
            var reports = new List<PressEnded>(); r.PressEnded += reports.Add;
            Run(r, 0.3, In(lean: -1, press: -1));
            Run(r, 0.4, In());
            Assert.That(reports.Count == 1 && reports[0].Dir == -1 && reports[0].Time > 0.9, "one tail press, the load's time with it");
        }

        [Test]
        public void APressHeldBeforeJumpStillPopsOutOfThePress()
        {
            var r = Riding();
            Run(r, 0.5, In(lean: 1, press: 1));
            Run(r, 0.3, In(lean: 1, press: 1, jump: true));
            Assert.That(!r.JumpCancelled && !r.Loading && r.Pressing, "a press that ran first stays a press, not a cancel");
            Release(r, lean: 1, press: 1);
            Assert.That(!r.OnGround, "popped out of the press");
        }

        [Test]
        public void ReleasingJumpAsAPressButtonGoesDownPops()
        {
            var r = Riding();
            Run(r, 0.5, In(jump: true));
            Release(r, lean: 1, press: 1);
            Assert.That(!r.OnGround, "the pop wins the step");
        }

        [Test]
        public void PressBalanceOffHasNoLoadButTheCancelStillWorks()
        {
            var r = Riding(mode: PressMode.Off);
            Run(r, 0.5, In(lean: -1, jump: true));
            Assert.That(!r.Pressing && !r.Loading, "Off: no load");
            Release(r, lean: -1);
            Assert.That(r.FlipRate, Is.LessThan(-0.3), "the ollie's flex and pitch, as before");

            var c = Riding(mode: PressMode.Off);
            Run(c, 0.5, In(jump: true));
            Run(c, 0.3, In(lean: 1, press: 1, jump: true));
            Release(c, lean: 1, press: 1);
            Assert.That(c.OnGround && c.Lean > 0.5, "cancelled into a nose lean, no pop");
        }

        [Test]
        public void EasyDriftsLessThanHard()
        {
            double Drift(PressMode m) => Seeds.Select(seed =>
            {
                var r = Loaded(seed, m);
                Run(r, 1.5, In(jump: true), x => !x.Pressing);
                return r.Pressing ? Math.Abs(r.PressBalance) : 1;
            }).OrderBy(x => x).ElementAt(Seeds.Length / 2);
            double easy = Drift(PressMode.Easy), hard = Drift(PressMode.Hard);
            Assert.That(easy, Is.LessThan(hard), $"median |balance| after 1.5 s: Easy {easy:0.00}, Hard {hard:0.00}");
        }

        [Test]
        public void TurningRoundMidLoadKeepsTheSameEndLoaded()
        {
            var r = Riding(deg: 0);
            r.Vy = 8;
            Run(r, 0.3, In(lean: -1, jump: true));
            Run(r, S, In(jump: true));
            Assert.That(r.Loading && r.PressDir == -1, "a tail load");
            // the heading and the travel turned round together, as Ride's fakie check and a landing do it
            r.TurnRound(); r.Vx = -r.Vx; r.Vy = -r.Vy;
            Assert.That(r.Switch && r.Loading && r.PressDir == 1 && r.Lean > 0.5, "switch: the same end, now the heading's nose");
            for (int k = 0; k < 30; k++) r.Update(S, In(balance: Math.Max(-1, Math.Min(1, -6 * r.PressBalance)), jump: true));
            Assert.That(r.Switch && r.Loading && r.Lean > 0.9, $"the latch follows the turned-round end (lean {r.Lean:0.00})");
        }

        [Test]
        public void ALoadRidesThroughAShortHop()
        {
            var r = Loaded();
            r.OnGround = false; r.Vz += 1.2; r.Z += 0.05; r.AirTime = 0;
            int air = 0;
            for (int k = 0; k < 40; k++) { r.Update(S, In(jump: true)); if (!r.OnGround) air++; }
            Assert.That(air > 3 && r.OnGround && r.Pressing && r.Loading, $"{air} frames of air, still loaded");
        }

        [Test]
        public void ACrashEndsALoadSilently()
        {
            var r = Loaded();
            r.Crash(1);
            r.Update(S, In(jump: true));
            Assert.That(!r.Pressing && !r.Loading, "crashed into something else");
        }

        [Test]
        public void APadStickPicksArmsAndPastHalfTheOtherWayDropsItFlat()
        {
            var r = Riding();
            Run(r, 0.3, In(lean: -1, balance: -1, jump: true)); // stick back past half: the tail
            Run(r, S, In(balance: -0.3, jump: true));            // back inside half: armed
            Assert.That(r.Loading && r.LoadArmed, "armed by the stick back inside half");
            Run(r, 3, In(lean: 1, balance: 1, jump: true), x => !x.Pressing); // past half the other way
            Assert.That(r.PressLock == -1 && r.Crashed <= 0, "the latch held and the push dropped it flat");
        }

        [Test]
        public void OneFootedThereIsNoLoad()
        {
            var r = Riding(deg: 0);
            r.Vy = 2; r.Skate = SkateState.On;
            Run(r, 0.5, new Input { Skate = true, JumpHeld = true, Lean = -1 });
            Assert.That(!r.Pressing && !r.Loading && r.JumpCharge == 0, "skating: no jump, no press");
        }

        [Test]
        public void TheSameInputsRideTheSameLoadCancelAndBleed()
        {
            Rider Ride()
            {
                var r = Loaded(4);
                Run(r, 0.7, In(balance: 0.2, jump: true));
                Run(r, 0.4, In(lean: -1, press: -1, jump: true));
                Release(r, lean: -1, press: -1);
                Run(r, 3, In(jump: true));
                return r;
            }
            Rider a = Ride(), b = Ride();
            Assert.That(a.X == b.X && a.Y == b.Y && a.PressBalance == b.PressBalance && a.JumpCharge == b.JumpCharge, "bit for bit");
        }

        [Test]
        public void TheKnobsParseOverTheJumpMode()
        {
            Assert.AreSame(JumpHoldTune.Real, JumpHoldTune.Parse(null, JumpMode.Real));
            Assert.AreSame(JumpHoldTune.Arcade, JumpHoldTune.Parse(" ", JumpMode.Arcade));
            var t = JumpHoldTune.Parse("centre=0.5, hold=2,bleed=0.5,drift=0.8", JumpMode.Real);
            Assert.AreEqual("drift=0.8,centre=0.5,hold=2,bleed=0.5", t.ToString());
            Assert.AreEqual(0.4, JumpHoldTune.Parse("hold=3", JumpMode.Arcade).Centre, "the rest are the mode's");
            Assert.Throws<FormatException>(() => JumpHoldTune.Parse("spin=1", JumpMode.Real));
            Assert.Throws<FormatException>(() => JumpHoldTune.Parse("hold=-1", JumpMode.Real));
            Assert.Throws<FormatException>(() => JumpHoldTune.Parse("hold=NaN", JumpMode.Real));
            var r = new Rider(null, null) { HoldKnobs = t };
            Assert.AreSame(t, r.HoldTune, "the rider rides the knobs");
        }
    }
}
