using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The board turned all the way round on a jib by the triggers (RailTurn), ridden with a player's hands: he balances late
    /// (<see cref="Balancer"/>), stops the board by letting go, and lands it as it comes off.
    /// </summary>
    public partial class GrindTests
    {
        static readonly JibShape[] Turners = { Sized(JibType.Rail, 0, length: 16), Sized(JibType.Box, 1.2, length: 16) };

        /// <summary>
        /// ridden onto `j`, the board brought to `degs` round, each once the last is reached and held for `rest` s, and on down the hill
        /// for a moment after the end; the last trigger is held to the end with `on`
        /// </summary>
        static (Run run, Landing land) Turning(JibShape j, double[] degs, double rest = 0.1, bool on = false, bool sw = false,
            Action<Rider> each = null, double press = 0)
        {
            var thumb = Balancer.Good.Fresh();
            Landing? land = null;
            int at = 0; double still = 0;
            double side = Math.Sign(degs[0]);
            var run = Drop(j, 0.5, 0, v: 8, press: PressMode.On, set: r => { r.Switch = sw; r.Landed += l => land = l; r.Lean = press; });
            Ride(run, 5, r =>
            {
                each?.Invoke(r);
                var i = new Input { Steer = r.Grinding ? thumb.Push(r.Rail.Balance) : 0 };
                i.Lean = i.PressButton = r.Grinding ? press : 0;
                if (on) return Across(i, side);
                if (!r.Grinding || at >= degs.Length) return i;
                double go = Toward(r, degs[at]);
                still = go == 0 ? still + DT : 0;
                if (still > rest) { at++; still = 0; }
                return Across(i, go);
            }, _ => land != null || run.Falls.Count > 0 && run.Ends.Count > 0);
            Assert.That(run.Ends, Has.Count.EqualTo(1));
            return (run, land ?? default);
        }

        static string Named(Run run) => Grind.Name(run.Ends[0]);

        [Test]
        public void HeldForAHalfAndAWholeTurnHeRidesAway([Values(0, 1)] int jib, [Values(-1, 1)] int side, [Values(180, 360)] int deg)
        {
            double most = 0;
            var (run, land) = Turning(Turners[jib], new double[] { side * deg },
                each: r => { if (r.Grinding) most = Math.Max(most, side * RailTurn.Turned(r) / D); });
            Assert.That(most, Is.EqualTo(deg).Within(5), "all the way round, one move");
            Assert.That((run.Ends[0].How, Named(run)), Is.EqualTo((GrindExit.End, "Surface " + deg)));
            Assert.That((land.Quality, run.Falls.Count), Is.EqualTo((LandingQuality.Clean, 0)));
            Assert.That(run.R.Switch, Is.EqualTo(deg == 180), "and which end leads as he rides off");
            Assert.That(run.Tricks.Any(t => t.Contains("180")), Is.False, "the turn on the rail is not a spin off it");
        }

        [Test]
        public void HeldLongerItGoesOnRound([Values(-1, 1)] int side)
        {
            double was = 0, most = 0, step = 0, jump = 0, drawn = double.NaN;
            var run = Drop(Turners[1], 0.5, 0, v: 8, press: PressMode.Off);
            Ride(run, 1.6, r => Across(new Input(), side), r =>
            {
                double t = side * RailTurn.Turned(r) / D;
                step = Math.Max(step, t - was); most = Math.Max(most, t); was = t;
                double at = r.BoardYaw;
                if (!double.IsNaN(drawn)) { double d = Math.Abs(angle(at - drawn)); jump = Math.Max(jump, Math.Min(d, 180 - d)); }
                drawn = at;
                return !r.Grinding;
            });
            Assert.That(most, Is.GreaterThan(450), "no stop anywhere");
            Assert.That(step, Is.LessThan(3.1), "at the pace of a turn a second");
            Assert.That(jump, Is.LessThan(6.5), "drawn with no snap");
        }

        [Test]
        public void LetGoAt90ItStaysThereAndTheRestOfTheTurnIsHisWhenHeAsks([Values(0, 1)] int jib, [Values(-1, 1)] int side)
        {
            var stood = new List<double>();
            var (run, land) = Turning(Turners[jib], new double[] { side * 90, side * 180 }, rest: 0.4, each: r =>
            {
                if (r.Grinding && r.Rail.Rate == 0 && r.BrakeAmt > 0.7) stood.Add(side * RailTurn.Turned(r) / D);
            });
            Assert.That(stood, Has.Count.GreaterThan(40).And.All.EqualTo(stood[0]).Within(1e-6), "nothing brings it back or on");
            Assert.That(stood[0], Is.EqualTo(90).Within(4));
            Assert.That((Named(run), land.Quality), Is.EqualTo(("Boardslide to switch", LandingQuality.Clean)));
        }

        [Test]
        public void ASpinThroughAcrossOnAShortRailIsNoSlide()
        {
            var (run, _) = Turning(Sized(JibType.Rail, 0, length: 5), new double[] { 180 });
            Assert.That(Named(run), Is.EqualTo("Surface 180"), "he never held it");
        }

        [Test]
        public void HisWeightGoesOnAsItWasThroughSquare([Values(-1, 1)] int steer)
        {
            var rates = new List<(int halves, double rate)>();
            var run = Drop(Turners[1], 0.5, 0, v: 8, press: PressMode.On);
            Ride(run, 0.8, r => Across(new Input { Steer = r.Rail.Time > 0.2 ? steer : 0 }, 1), r =>
            {
                if (r.Grinding) rates.Add((r.Rail.Halves, r.LeanRate));
                return false;
            });
            int at = rates.FindIndex(x => x.halves == 1);
            Assert.That(at, Is.GreaterThan(1));
            Assert.That(Math.Abs(rates[at].rate), Is.GreaterThan(3), "on the move");
            Assert.That(rates[at].rate, Is.EqualTo(rates[at - 1].rate).Within(1), "his ends change, his push does not");
        }

        [Test]
        public void SwitchItIsASwitchSlideToRegular()
        {
            var (run, _) = Turning(Turners[1], new double[] { 90, 180 }, rest: 0.4, sw: true);
            Assert.That((Named(run), run.R.Switch), Is.EqualTo(("Switch boardslide to regular", false)));
        }

        [Test]
        public void ATapOnTheKeyboardIsALittleAndHoldingItSpins([Values(-1, 1)] int side)
        {
            double Key(double tap, double depth)
            {
                var run = Drop(Turners[1], 0.5, 0, v: 8, press: PressMode.Off);
                double t = 0;
                Ride(run, 1.2, r =>
                {
                    var i = Across(new Input { AcrossKey = true }, r.Grinding && (t += DT) <= tap ? side : 0, depth);
                    return i;
                });
                Assert.That(run.R.Grinding);
                return side * RailTurn.Turned(run.R) / D;
            }
            Assert.That(Key(0.08, 1), Is.InRange(8, 30));
            Assert.That(Key(0.75, 1), Is.InRange(165, 200), "a half turn in three quarters of a second");
            Assert.That(Key(0.75, 0.2), Is.EqualTo(Key(0.75, 1)), "one pace, whatever depth the key reads");
        }

        [TestCase(0, LandingQuality.Clean)]
        [TestCase(12, LandingQuality.Clean)]
        [TestCase(168, LandingQuality.Clean)]
        [TestCase(-190, LandingQuality.Clean)]
        [TestCase(40, LandingQuality.Sketchy)]
        [TestCase(-140, LandingQuality.Sketchy)]
        [TestCase(90, LandingQuality.Crash)]
        [TestCase(-90, LandingQuality.Crash)]
        [TestCase(270, LandingQuality.Crash)]
        public void OffTheEndHeLandsItAsItIs(double deg, LandingQuality lands)
        {
            foreach (var j in Turners)
            {
                bool? lined = null;
                var (run, land) = Turning(j, new[] { deg == 0 ? 20 : deg, deg }, rest: 0.05,
                    each: r => { if (!r.Grinding && r.Rail.Left != null) lined = LandingAim.Lined(r); });
                Assert.That((run.Ends[0].How, land.Quality), Is.EqualTo((GrindExit.End, lands)), $"{j.Type}");
                Assert.That(lined, Is.EqualTo(lands == LandingQuality.Clean), "and the gauge says so on the way down");
                Assert.That(run.Falls.Count > 0, Is.EqualTo(lands == LandingQuality.Crash));
            }
        }

        [Test]
        public void StillTurningOffTheEndHeGoesOnTurningInTheAir()
        {
            double at = double.NaN, after = 0;
            Turning(Turners[0], new double[] { 1 }, on: true, each: r =>
            {
                if (r.Grinding) return;
                if (r.Rail.Left == null) return;
                if (double.IsNaN(at)) at = r.Heading;
                after = angle(r.Heading - at);
            });
            Assert.That(after, Is.GreaterThan(15), "the trigger is still his");
        }

        [Test]
        public void OneThatStopsTurningAsHeLetsGoDoesNotSpinOnInTheAir()
        {
            var seen = new List<double>();
            Turning(Turners[0], new double[] { 40 }, each: r => { if (!r.Grinding && r.Rail.Left != null) seen.Add(r.Heading); });
            Assert.That(seen, Has.Count.GreaterThan(5).And.All.EqualTo(seen[0]).Within(1e-6));
        }

        [Test]
        public void PoppedOffAcrossTheAngleIsJudgedToo([Values(0, 90)] double deg)
        {
            var land = new List<Landing>();
            var run = Drop(Turners[1], 0.5, 0, v: 8, press: PressMode.Off, set: r => r.Landed += l => land.Add(l));
            Ride(run, 4, r =>
            {
                bool pop = Left(r) < 0.15;
                var i = new Input { JumpHeld = Left(r) < 0.7 && !pop, JumpReleased = pop };
                return Across(i, r.Grinding && !pop ? Toward(r, deg) : 0);
            }, _ => land.Count > 0);
            Assert.That((run.Ends.Single().How, land[0].Quality == LandingQuality.Crash), Is.EqualTo((GrindExit.Pop, deg == 90)));
        }

        [Test]
        public void LosingHisBalanceTakesHimOffThatSide([Values(-1, 1)] int side, [Values(90, 180)] double deg)
        {
            var run = Drop(Turners[0], 0.5, 0, v: 8, press: PressMode.On);
            Ride(run, 4, r => Across(new Input { Steer = side }, Toward(r, deg)), _ => run.Ends.Count > 0);
            Assert.That((run.Ends.Single().How, run.R.Rail.Rate, run.R.Rail.Crooked), Is.EqualTo((GrindExit.Side, 0.0, false)));
            Ride(run, 0.2);
            Assert.That(Math.Sign(run.R.X), Is.EqualTo(side), "whichever end leads");
        }

        [Test]
        public void TurningIsHarderToBalanceThanStandingAndARailThanAWideBox()
        {
            double Hard(int jib, double deg, bool spin = false)
            {
                var run = Drop(Turners[jib], 0.5, 0, v: 8, press: PressMode.On);
                double most = 0;
                Ride(run, 0.8, r => Across(new Input { Steer = Clamp1(-6 * r.Rail.Balance) }, spin ? 1 : Toward(r, deg)),
                    r => { most = spin ? Math.Max(most, r.Difficulty) : r.Difficulty; return false; });
                return most;
            }
            Assert.That(Hard(0, 90), Is.GreaterThan(1.3 * Hard(0, 0)), "a slide than a 50-50");
            Assert.That(Hard(0, 45), Is.InRange(Hard(0, 0) * 1.1, Hard(0, 90) * 0.95), "by how far across");
            Assert.That(Hard(0, 0, true), Is.GreaterThan(1.3 * Hard(0, 90)), "and by how fast it turns");
            Assert.That(Hard(0, 0, true), Is.GreaterThan(1.2 * Hard(1, 0, true)));
        }

        [Test]
        public void APressHeldThroughTheTurnKeepsItsEnd()
        {
            var ends = new List<double>();
            Turning(Turners[1], new double[] { 360 }, press: 1, each: r =>
            {
                if (r.Grinding && r.Pressing && r.Rail.Rate != 0) ends.Add(r.PressDir * (r.Rail.Halves % 2 == 0 ? 1 : -1));
            });
            Assert.That(ends, Has.Count.GreaterThan(60).And.All.EqualTo(ends[0]), "the same end of the board stays down all the way round");
        }

        [Test]
        public void EachQuarterTurnIsCountedOnce()
        {
            var run = Drop(Turners[1], 0.5, 0, v: 8, press: PressMode.Off);
            Ride(run, 1.5, r => Across(new Input(), Toward(r, 280)));
            Assert.That(run.R.Rail.Quarters, Is.EqualTo(3), "90, 180 and 270");
        }

        [Test]
        public void SkisStopAcross([Values(-1, 1)] int side)
        {
            var run = Drop(Turners[1], 0.5, 0, v: 8, press: PressMode.Off, set: r => r.Discipline = Discipline.Ski);
            Ride(run, 1.2, r => Across(new Input(), side));
            Assert.That((RailTurn.Turned(run.R) / D, run.R.Rail.Halves), Is.EqualTo((90.0 * side, 0)));
        }

        [Test]
        public void ArcadesTriggersDoNothingToTheBoard()
        {
            var run = Drop(Turners[1], 0.5, 0, v: 8, set: r => r.JumpMode = JumpMode.Arcade);
            Ride(run, 1, r => Across(new Input(), 1));
            Assert.That((run.R.Grinding, RailTurn.Turned(run.R), run.R.Rail.Rate, run.R.Rail.Asked), Is.EqualTo((true, 0.0, 0.0, false)));
        }

        /// <summary>off the end, popped, tipped off and dropped by a crash, on a short rail and a long box: how slow each step ran</summary>
        [Test]
        public void TheSlowingLastsTheWholeJibAndEasesOutHoweverHeLeavesIt([Values(8.0, 25)] double length,
            [Values("end", "pop", "side", "crash")] string way)
        {
            var j = length < 10 ? Sized(JibType.Rail, 0, length: length)
                : Sized(JibType.Box, 1.2, profile: JibProfile.Down, length: length);
            var run = Drop(j, 0.5, 0, v: 8, press: PressMode.On, set: r => r.GrindKnobs = GrindTune.Parse("slow=0.5", JumpMode.Real));
            var on = new List<double>(); var all = new List<double>();
            var thumb = Balancer.Good.Fresh();
            Ride(run, 12, r =>
            {
                bool now = Left(r) < 0.2;
                if (way == "crash" && now) r.Crash(1, 0.5, FallReason.Rail);
                return new Input
                {
                    Steer = way == "side" ? 1 : r.Grinding ? thumb.Push(r.Rail.Balance) : 0,
                    JumpHeld = way == "pop" && Left(r) < 0.7 && !now, JumpReleased = way == "pop" && now,
                };
            }, r =>
            {
                double s = Grind.TimeScale(r);
                if (r.Grinding) on.Add(s);
                if (on.Count > 0) all.Add(s);
                return on.Count > 0 && !r.Grinding && s == 1;
            });
            var how = way == "pop" ? GrindExit.Pop : way == "side" ? GrindExit.Side : GrindExit.End;
            Assert.That(run.R.Grinding, Is.False);
            if (way != "crash") Assert.That(run.Ends.Single().How, Is.EqualTo(how));
            Assert.That(on.Skip(13), Is.Not.Empty.And.All.EqualTo(0.5).Within(1e-9), "slow the whole way");
            Assert.That(all.Zip(all.Skip(1), (a, b) => Math.Abs(b - a)).Max(), Is.LessThan(0.07), "no jump in or out");
            Assert.That(all.Last(), Is.EqualTo(1));
            Assert.That(all.Count - on.Count, Is.InRange(25, 35), "back to full speed in a quarter of a second");
        }
    }
}
