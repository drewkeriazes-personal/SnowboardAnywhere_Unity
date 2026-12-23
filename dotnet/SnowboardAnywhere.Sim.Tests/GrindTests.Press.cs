using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Nose and tail presses and slides on a rail in Realistic: one balance for the grind and the press, quicker while it is
    /// held, the names, and what losing one costs. Arcade and Press balance Off keep the snow's press.
    /// </summary>
    public partial class GrindTests
    {
        const double Nose = 1, Tail = -1;

        /// <summary>dropped onto a flat rail with `key`'s lean already in, as when it is held through the air; what the snow's press reports goes in `reports`</summary>
        static Run Pressed(double key, double turn = 0, double t = 0, double length = 20, double s = 1, double v = 7, bool sw = false,
            JumpMode mode = JumpMode.Real, PressMode press = PressMode.On, Discipline on = Discipline.Board,
            List<PressEnded> reports = null, Action<Rider> set = null)
        {
            var run = Drop(FlatRail(length), s, t, v: v, turn: turn, mode: mode, press: press, set: r =>
            {
                r.Lean = key; r.Switch = sw; r.Discipline = on;
                if (reports != null) r.PressEnded += reports.Add;
                set?.Invoke(r);
            });
            Assert.That(run.R.Grinding, "locked on");
            return run;
        }

        /// <summary>holds `key` (0: none), steering against the tip when `save`</summary>
        static Func<Rider, Input> Keys(double key, bool save = false, bool jump = false)
        {
            var inp = new Input { Lean = key, PressButton = jump ? 0 : key, JumpHeld = jump };
            return r => { inp.Steer = save ? Clamp1(-6 * r.Rail.Balance) : 0; return inp; };
        }

        static string NameOf(Run run, double key)
        {
            Ride(run, 6, Keys(key, save: true), _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.End), "rode it out");
            return Grind.Name(run.Ends[0]);
        }

        [TestCase(1.0, TestName = "APressLandedIntoSharesTheRailsBalance")]
        [TestCase(0.0, TestName = "APressStartedOnTheRailSharesItsBalance")]
        public void APressSharesTheRailsBalance(double lean)
        {
            var reports = new List<PressEnded>();
            var run = Pressed(lean, reports: reports);
            Ride(run, 0.7, Keys(Nose, save: true));
            Assert.That((run.R.Pressing, run.R.PressBalance), Is.EqualTo((true, 0.0)), "no needle of its own");
            Assert.That(Grind.Haste(run.R), Is.EqualTo(GrindTune.Real.Press).Within(0.1));
            Ride(run, 0.5, Keys(0, save: true));
            Assert.That((run.R.Pressing, Grind.Haste(run.R)), Is.EqualTo((false, 1.0)), "let go");
            Assert.That((run.Falls.Count, reports.Count), Is.EqualTo((0, 0)), "no slam and no second name");
        }

        [Test]
        public void APressTipsSoonerAndIsStillSteeredToTheEnd()
        {
            double Tips(double key)
            {
                var run = Pressed(key, t: 0.2);
                Ride(run, 4, Keys(key), _ => run.Ends.Count > 0);
                Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Side));
                return run.Ends[0].Time;
            }
            Assert.That(Tips(Nose), Is.LessThan(Tips(0) - 0.1));
            NameOf(Pressed(Nose, t: 0.2), Nose);
        }

        [Test]
        public void ASlideTipsTowardTheLoadedEnd([Values(80.0, -80.0)] double turn, [Values(Nose, Tail)] double key)
        {
            var run = Pressed(key, turn);
            Ride(run, 0.6, Keys(key));
            double side = Math.Sign(turn) * key;
            Assert.That(Grind.LoadedSide(run.R), Is.EqualTo(side));
            Assert.That(run.R.Rail.Balance * side, Is.GreaterThan(0.03));
        }

        [Test]
        public void LettingGoGivesBackTheLandingsDrift()
        {
            var run = Pressed(Tail, 80, t: 0.2);
            Ride(run, 0.3, Keys(Tail));
            Assert.That((Grind.LoadedSide(run.R), run.R.Rail.DriftSign), Is.EqualTo((-1.0, 1.0)), "pulled left, landed right");
            Ride(run, 0.4, Keys(0));
            Assert.That((Grind.LoadedSide(run.R), run.R.Rail.DriftSign), Is.EqualTo((0.0, 1.0)));
        }

        [Test]
        public void ASlideJustPastSquareKeepsItsNoseAndItsName([Values] bool sw, [Values(Nose, Tail)] double key, [Values(1, -1)] int way)
        {
            (double side, double right, double left, string name) Of(double turn)
            {
                var run = Pressed(key, turn * way, length: 8, v: 8, sw: sw);
                Ride(run, 0.1, Keys(key, save: true));
                var r = run.R;
                return (Grind.LoadedSide(r), Math.Round(Grind.Severity(r, 1), 9), Math.Round(Grind.Severity(r, -1), 9), NameOf(run, key));
            }
            Assert.That(Of(100), Is.EqualTo(Of(80)));
            Assert.That(Of(100).name, Is.EqualTo((sw ? "Switch " : "") + (key > 0 ? "noseslide" : "tailslide")).IgnoreCase);
        }

        [Test]
        public void AKeyHeldOffATurnedSlideDoesNotSwingTheLean()
        {
            var run = Pressed(Nose, 100, length: 8);
            NameOf(run, Nose);
            Ride(run, 0.15, Keys(Nose));
            Assert.That(run.R.OnGround, Is.False);
            Assert.That(run.R.Lean, Is.LessThan(-0.9), "the end he had loaded, now behind him");
            Ride(run, 3, Keys(Nose), r => r.OnGround);
            Assert.That((run.R.OnGround, run.R.Rail.KeySide), Is.EqualTo((true, 1.0)), "back on the snow the nose is in front");
        }

        [TestCase(0, Nose, false, "Nose press")]
        [TestCase(0, Tail, false, "Tail press")]
        [TestCase(0, Nose, true, "Switch nose press")]
        [TestCase(80, Nose, false, "Noseslide")]
        [TestCase(80, Tail, true, "Switch tailslide")]
        [TestCase(80, 0, false, "Boardslide")]
        public void AHeldPressNamesTheGrind(double turn, double key, bool sw, string name) =>
            Assert.That(NameOf(Pressed(key, turn, length: 8, sw: sw), key), Is.EqualTo(name));

        [Test]
        public void AShortPressIsStillAFiftyFiftyAndTheLongerEndWins()
        {
            var tap = Pressed(Nose, length: 8);
            Ride(tap, 0.15, Keys(Nose, save: true));
            Assert.That(NameOf(tap, 0), Is.EqualTo("50-50"));
            var both = Pressed(Nose, length: 12);
            Ride(both, 0.25, Keys(Nose, save: true));
            Assert.That(NameOf(both, Tail), Is.EqualTo("Tail press"));
        }

        [Test]
        public void ASpinIntoASlideIsNamedByTheQuarterTurn()
        {
            Assert.That(Tricks.SpinName(100 * D, 1, across: true), Is.EqualTo(""));
            Assert.That(Tricks.SpinName(-265 * D, 1, across: true), Is.EqualTo("Frontside 270"));
            Assert.That(Tricks.SpinName(440 * D, 1, across: true), Is.EqualTo("Backside 450"));
            Assert.That(Tricks.SpinName(100 * D, 1), Is.EqualTo("Backside 180"), "along the travel, as ever");
            Assert.That(NameOf(Pressed(0, 100, length: 8, set: r => r.Spin = 100 * D), 0), Is.EqualTo("Boardslide"));
            Assert.That(NameOf(Pressed(Nose, 180, length: 8, set: r => r.Spin = Math.PI), Nose), Is.EqualTo("Backside 180 to switch nose press"));
        }

        // ---- what losing one costs

        static double PressCost(double key, double turn, double side, bool sw, Discipline on = Discipline.Board)
        {
            var run = Pressed(key, turn, sw: sw, on: on);
            Ride(run, 0.1, Keys(key, save: true));
            Assert.That(run.R.Pressing, Is.EqualTo(on == Discipline.Board));
            return Grind.Severity(run.R, side);
        }

        [TestCase(Nose, new[] { "-80 1 True" }, TestName = "ANoseSlideFallsWhereABoardslideDoes")]
        [TestCase(Tail, new[] { "80 -1 False", "80 -1 True", "-80 1 True" }, TestName = "ATailSlideLostOverTheTailFallsSwitchOrOnTheHeelEdge")]
        public void WhatFalls(double key, string[] want)
        {
            var falls = new List<string>();
            foreach (double turn in new[] { 0.0, 80, -80 })
                foreach (double side in new[] { 1.0, -1 })
                    foreach (bool sw in new[] { false, true })
                        if (PressCost(key, turn, side, sw) >= Grind.FallAt) falls.Add($"{turn} {side} {sw}");
            Assert.That(falls, Is.EqualTo(want));
        }

        [Test]
        public void SkisHaveNoPress() => Assert.That(PressCost(Tail, 80, -1, true, Discipline.Ski), Is.LessThan(Grind.SketchyAt));

        [TestCase(true, LandingQuality.Crash, TestName = "ATailSlideHeldPastTheSaveFalls")]
        [TestCase(false, LandingQuality.Sketchy, TestName = "LettingGoOfItRidesAway")]
        public void LosingATailSlide(bool hold, LandingQuality want)
        {
            LandingQuality? q = null;
            var run = Pressed(Tail, 80, t: -0.2, v: 8, set: r => r.Landed += l => q ??= l.Quality);
            Ride(run, 0.2, Keys(Tail));
            Ride(run, 5, Keys(hold ? Tail : 0), _ => q != null);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Side));
            Assert.That(q, Is.EqualTo(want));
            Assert.That(run.Falls, Is.EqualTo(hold ? new[] { FallReason.TipOff } : new FallReason[0]));
        }

        // ---- riding on and off with one

        [Test]
        public void ASnowPressRiddenOnIsReportedOnceAndStartsAgainOnTheRail()
        {
            var reports = new List<PressEnded>();
            var run = Pressed(Nose, length: 8, reports: reports, set: r => { r.Pressing = true; r.PressDir = Nose; r.PressT = 1; });
            Assert.That(reports.Single().Time, Is.EqualTo(1), "the snow's part, at the lock");
            Assert.That(NameOf(run, Nose), Is.EqualTo("Nose press"));
            Assert.That(reports.Count, Is.EqualTo(1));
        }

        [Test]
        public void PoppedOutOfAPressReportsNoSecondName()
        {
            var reports = new List<PressEnded>();
            var run = Pressed(Tail, reports: reports);
            Ride(run, 0.8, Keys(Tail, save: true));
            run.R.JumpCharge = 1;
            run.R.Update(DT, new Input { JumpReleased = true, Lean = Tail, PressButton = Tail });
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Pop));
            Assert.That(Grind.Name(run.Ends[0]), Is.EqualTo("Tail press"));
            Assert.That((run.R.Pressing, reports.Count), Is.EqualTo((false, 0)));
        }

        [Test]
        public void AResetAndTheNextRailStartWithNoPressTime()
        {
            var run = Pressed(Nose, 100);
            Ride(run, 0.4, Keys(Nose, save: true));
            Assert.That((run.R.Rail.NoseT > 0.3, run.R.Rail.KeySide), Is.EqualTo((true, -1.0)));
            run.R.Reset(0, 0, 0);
            Assert.That((run.R.Rail.NoseT, run.R.Rail.KeySide), Is.EqualTo((0.0, 1.0)));
            var again = Drop(FlatRail(), 2, 0, over: 0.3);
            again.R.Rail.NoseT = again.R.Rail.TailT = 1;
            Ride(again, 0.5, until: r => r.Grinding);
            Assert.That((again.R.Grinding, again.R.Rail.NoseT, again.R.Rail.TailT), Is.EqualTo((true, 0.0, 0.0)));
        }

        static void Loaded(Rider r)
        {
            r.Pressing = r.Loading = true; r.PressDir = Tail; r.PressBalance = 0.6; r.JumpCharge = 1;
        }

        [Test]
        public void ALoadRiddenOnPopsByTheRailsBalance()
        {
            var run = Pressed(Tail, set: Loaded);
            Ride(run, 0.2, Keys(Tail, save: true, jump: true));
            Assert.That((run.R.Loading, run.R.PressBalance), Is.EqualTo((true, 0.0)), "still loaded, on the rail's needle");
            run.R.Rail.Balance = 0.1;
            Assert.That(JumpHold.PopShare(run.R), Is.EqualTo(1));
            run.R.Rail.Balance = -0.9;
            Assert.That(JumpHold.PopShare(run.R), Is.LessThan(0.3));
        }

        [Test]
        public void ABadlyBalancedLoadPopsNoBetterLateOffTheEnd()
        {
            var run = Pressed(Tail, length: 8, s: 7.5, set: Loaded);
            var held = Keys(Tail, jump: true);
            Ride(run, 1, r => { r.Rail.Balance = 0.9; return held(r); }, _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.End));
            Assert.That(run.R.LatePop.Left, Is.GreaterThan(0));
            Assert.That(JumpHold.PopShare(run.R), Is.LessThan(0.3));
            Assert.That(run.R.PressBalance * run.R.PressDir, Is.LessThan(0), "toward the light end: no slam on the snow");
        }

        // ---- the plain grind, and the knobs

        [Test]
        public void ArcadeAndOffKeepTheSnowsPress()
        {
            var arcade = Pressed(Nose, 100, mode: JumpMode.Arcade);
            Assert.That(arcade.R.Rail.KeySide, Is.EqualTo(1), "the keys as ever");
            arcade = Pressed(Nose, length: 8, mode: JumpMode.Arcade);
            Ride(arcade, 0.4, Keys(Nose, save: true));
            Assert.That(arcade.R.Pressing && arcade.R.PressBalance != 0, "its own needle");
            Assert.That((Grind.OneMeter(arcade.R), Grind.Haste(arcade.R)), Is.EqualTo((false, 1.0)));
            Assert.That(NameOf(arcade, 0), Is.EqualTo("50-50"));
            var off = Pressed(Nose, length: 8, press: PressMode.Off);
            Ride(off, 0.3, Keys(Nose));
            Assert.That(off.R.Pressing, Is.False);
            Assert.That(NameOf(off, Nose), Is.EqualTo("50-50"));
        }

        [Test]
        public void ThePressKnobsParse()
        {
            var t = GrindTune.Parse("press=2,end=0.3", JumpMode.Real);
            Assert.That((t.Press, t.End), Is.EqualTo((2.0, 0.3)));
            Assert.That((GrindTune.Arcade.Press, GrindTune.Off(JumpMode.Real).Press), Is.EqualTo((0.0, 0.0)));
            Assert.Throws<FormatException>(() => GrindTune.Parse("press=-1", JumpMode.Real));
        }
    }
}
