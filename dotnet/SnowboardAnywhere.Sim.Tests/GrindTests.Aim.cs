using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Getting onto a rail and across it in Realistic (RailAim): the held ask for a slide, the hop set down early, and the
    /// nearly right line finished. Arcade has none of it.
    /// </summary>
    public partial class GrindTests
    {
        /// <summary>
        /// Ridden at `j` from 10 m above it, `off` m to the right of its line, and hopped onto it: jump let go 0.16 s before
        /// the end. From then `then` says what is held, given the seconds since the hop.
        /// </summary>
        static Run Hopped(JibShape j, Func<Rider, double, Input> then = null, double off = 0, double v = 8, JumpMode mode = JumpMode.Real,
            PressMode press = PressMode.On, bool sw = false, bool hop = true, Discipline on = Discipline.Board,
            Func<Rider, bool> until = null)
        {
            j.Point(-10, off, out double x, out double y);
            var run = Start(j, x, y, j.Heading, v, press);
            var r = run.R;
            r.JumpMode = mode; r.Switch = sw; r.Discipline = on;
            double since = -1;
            var none = new Input();
            Ride(run, 6, _ =>
            {
                if (since >= 0) return then?.Invoke(r, since += DT) ?? none;
                j.Local(r.X, r.Y, out double s, out double _);
                double to = -s / Math.Max(1, r.Speed);
                if (!hop) { if (to < 0.1) since = 0; return none; }
                if (to > 0.16) return new Input { JumpHeld = to < 0.6 };
                since = 0;
                return new Input { JumpReleased = true };
            }, until ?? (_ => run.Ends.Count > 0 || run.Falls.Count > 0));
            return run;
        }

        /// <summary>the trigger to `side` squeezed `depth` deep, or let go for 0</summary>
        static Input Across(Input i, double side, double depth = 1)
        {
            i.AcrossLeft = side < 0 ? depth : 0; i.AcrossRight = side > 0 ? depth : 0;
            i.Brake = i.AcrossLeft > 0; i.Tuck = i.AcrossRight > 0; // the pad's L2 and R2 are these too
            return i;
        }

        /// <summary>
        /// the trigger to `side` from `from` s after the hop until the board has come `to` degrees round, or `letGo` s after it, steering
        /// against the tip; in the last half second of the jib it is brought to `end` degrees that way
        /// </summary>
        static Func<Rider, double, Input> Ask(double side, double from = 0.05, double letGo = 9, double press = 0, double depth = 1,
            double to = 90, double end = double.NaN)
        {
            var i = new Input();
            bool there = false;
            return (r, t) =>
            {
                i.Lean = i.PressButton = press;
                i.Steer = r.Grinding ? Clamp1(-6 * r.Rail.Balance) : 0;
                if (end >= -999 && Left(r) < 0.5) return Across(i, Toward(r, end * side));
                there |= t >= from && Toward(r, to * side) != side;
                return Across(i, t >= from && t < letGo && !there ? side : 0, depth);
            };
        }

        /// <summary>the time he has left on the jib (s)</summary>
        static double Left(Rider r) => !r.Grinding ? double.PositiveInfinity
            : (r.Rail.Dir > 0 ? r.Rail.Jib.PlanLength - r.Rail.S : r.Rail.S) / Math.Max(0.1, r.Rail.Speed);

        /// <summary>the trigger (-1 L2, 1 R2, 0 neither) that brings the board to `deg` round, let go in time to stop there</summary>
        static double Toward(Rider r, double deg)
        {
            double rate = r.Rail.Rate, stops = rate * Math.Abs(rate) * 0.05 / (4 * Math.PI) / D;
            double left = deg - RailTurn.Turned(r) / D - stops;
            return Math.Abs(left) < 2 ? 0 : Math.Sign(left);
        }

        [Test]
        public void AHeldTriggerInTheHopIsABoardslideToItsSide([Values(1.0, -1.0)] double side, [Values] bool sw,
            [Values(PressMode.On, PressMode.Off)] PressMode press)
        {
            var run = Hopped(Jib(length: 8), Ask(side), sw: sw, press: press, until: r => r.Rail.Time > 0.4);
            var r = run.R;
            Assert.That((r.Grinding, r.Rail.Style), Is.EqualTo((true, GrindStyle.Boardslide)));
            Assert.That(angle(r.BoardYaw - r.TravelYaw), Is.EqualTo(90 * side).Within(4), "let go across, it stays across");
            Assert.That((r.Rail.Front, r.Rail.CameSwitch, r.Switch), Is.EqualTo((side, sw, sw)), "nose to that side, no spin");
            Assert.That(angle(r.Heading - r.Rail.Jib.Heading), Is.EqualTo(0).Within(0.01));
        }

        [TestCase(1.0)]
        [TestCase(-1.0)]
        public void AHeldAskRidesOutAndIsNamed(double side)
        {
            var run = Hopped(Jib(length: 10), Ask(side, end: 0));
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.End));
            Assert.That(Grind.Name(run.Ends[0]), Is.EqualTo("Boardslide"));
            Ride(run, 3, _ => new Input(), r => r.OnGround);
            Assert.That(run.Falls, Is.Empty, "rides away");
        }

        [Test]
        public void TheBoardIsAcrossAlmostAsItLands()
        {
            var run = Hopped(Jib(), Ask(1, from: 0), until: r => r.Rail.Time > 0.1);
            Assert.That((run.R.Rail.Style, run.R.BrakeAmt > 0.5), Is.EqualTo((GrindStyle.Boardslide, true)));
        }

        [Test]
        public void ChangingTheSideInTheAirComesBackThroughTheTravel()
        {
            var i = new Input();
            var run = Hopped(Jib(length: 12), (r, t) => Across(i, t < 0.1 ? -1 : Toward(r, 90)), until: r => r.Rail.Time > 0.45);
            Assert.That((RailTurn.Turned(run.R) / D, run.R.Rail.Front), Is.EqualTo((90.0, 1.0)).Using<(double A, double F)>(
                    (x, y) => Math.Abs(x.A - y.A) < 4 && x.F == y.F),
                "the other trigger takes over");
        }

        [Test]
        public void WithNoAskItIsAFiftyFifty()
        {
            var run = Hopped(Jib(), Ask(0, from: 99));
            Assert.That((run.Ends.Single().Style, run.Ends[0].How), Is.EqualTo((GrindStyle.FiftyFifty, GrindExit.End)));
        }

        [Test]
        public void AskedOnTheRailItComesAcrossAndStaysUntilHeBringsItBack()
        {
            var j = Jib(length: 20);
            var run = Hopped(j, Ask(1, from: 0.6), hop: false, until: r => r.Rail.Time > 1);
            var r = run.R;
            Assert.That((r.Rail.Style, r.BrakeAmt > 0.8, r.Rail.Front), Is.EqualTo((GrindStyle.Boardslide, true, 1.0)), "across");
            double across = Turned(r);
            Ride(run, 0.4, Save());
            Assert.That(Turned(r), Is.EqualTo(across).Within(1e-6), "with nothing held");
            double fast = r.Rail.Speed;
            Ride(run, 0.6, _ => Across(new Input { Steer = Clamp1(-6 * r.Rail.Balance) }, Toward(r, 0)));
            Assert.That((r.Rail.Style, Turned(r) < 3), Is.EqualTo((GrindStyle.FiftyFifty, true)), "back along the rail");
            Assert.That(r.Rail.Speed, Is.GreaterThan(fast), "the ask never brakes him");
            Ride(run, 4, Save(), _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().Style, Is.EqualTo(GrindStyle.Boardslide), "across for over half a second names it");
        }

        [Test]
        public void AFlickOfTheAskIsStillAFiftyFifty()
        {
            var run = Hopped(Jib(length: 12), Ask(1, from: 0.5, to: 30), hop: false);
            Assert.That(run.Ends.Single().Style, Is.EqualTo(GrindStyle.FiftyFifty));
        }

        [Test]
        public void ASlideSpunOnStaysAcrossWithNothingHeld()
        {
            var run = Drop(FlatRail(12), 1, 0, v: 7, turn: 80);
            Ride(run, 0.5, Save());
            Assert.That((run.R.Rail.Style, run.R.BrakeAmt), Is.EqualTo((GrindStyle.Boardslide, 1.0)));
        }

        [Test]
        public void ABrakeStillHeldAsHeRidesOnIsTheSlideItLooksLike()
        {
            // the board swung across on the snow, then the ask held or let go
            Run On(bool held, double seconds = 0.9)
            {
                var j = Jib(length: 12);
                j.Point(-0.4, 0, out double x, out double y);
                var run = Start(j, x, y, 0, 7, PressMode.On);
                run.R.BrakeAmt = 0.9; run.R.BrakeSide = 1;
                Ride(run, seconds, r => new Input { Brake = held, AcrossRight = held && Toward(r, 90) > 0 ? 1 : 0 }, r => seconds < 0.5 && r.Grinding);
                Assert.That(run.R.Grinding, "locked on");
                return run;
            }
            Assert.That((On(true, 0.4).R.Rail.Style, On(true, 0.4).R.BrakeAmt > 0.8), Is.EqualTo((GrindStyle.Boardslide, true)), "from the first step");
            Assert.That((On(true).R.Rail.Style, On(true).R.BrakeAmt > 0.8), Is.EqualTo((GrindStyle.Boardslide, true)));
            Assert.That((On(false).R.Rail.Style, On(false).R.BrakeAmt), Is.EqualTo((GrindStyle.FiftyFifty, 0.0)));
        }

        [Test]
        public void TheAskNeitherPitchesNorSpinsHim([Values(1.0, -1.0)] double side)
        {
            var i = Across(new Input { Steer = 1 }, side);
            double flip = 0, spin = 0;
            var run = Hopped(Jib(), (r, _) =>
            {
                if (r.OnGround) return i;
                flip = Math.Max(flip, Math.Abs(r.Flip)); spin = Math.Max(spin, Math.Abs(r.Spin));
                return i;
            }, until: r => r.Grinding);
            Assert.That(run.R.Grinding);
            Assert.That((flip, spin), Is.EqualTo((0.0, 0.0)));
            // and off the end with the key still down
            i.Steer = 0;
            Ride(run, 3, _ => { i.Steer = Clamp1(-6 * run.R.Rail.Balance); return i; }, _ => run.Ends.Count > 0);
            i.Steer = 0;
            Ride(run, 0.15, _ => i);
            Assert.That((run.R.OnGround, run.R.Flip), Is.EqualTo((false, 0.0)), "the key that held the slide is no backflip");
            Assert.That(run.R.BrakeAmt, Is.LessThan(0.1), "the board squares up for the snow");
        }

        [Test]
        public void AwayFromARailTheBrakeInTheAirIsWhatItWas()
        {
            double[] Air(bool jib, bool across)
            {
                var j = Jib(length: 6);
                var run = Start(j, 6, 21, 0, 0);
                var r = run.R;
                if (!jib) r.Jibs = null;
                r.Z += 3; r.OnGround = false; r.LateFrom = Tuning.LateAtOnce; r.Vy = 7;
                Ride(run, 0.4, _ => new Input { Brake = true, AcrossLeft = across ? 1 : 0, Steer = 1 });
                return new[] { r.X, r.Y, r.Z, r.Heading, r.BoardYaw, r.Flip, r.Spin, r.BrakeAmt };
            }
            var was = Air(false, false);
            Assert.That(was[5], Is.LessThan(-0.05), "it pitches him back");
            Assert.That(Air(true, true), Is.EqualTo(was), "6 m beside a rail");
            Assert.That(Air(false, true), Is.EqualTo(was));
        }

        /// <summary>where on the rail he comes down (m along it) and how far off its line</summary>
        static (double s, double t) Down(Run run) => run.R.Grinding ? (run.R.Rail.S, run.R.Rail.T) : (double.NaN, double.NaN);

        [TestCase(6.0)]
        [TestCase(9.0)]
        [TestCase(14.0)]
        public void AHopIsSetDownOnTheFirstThird(double v)
        {
            Run On(string knobs = null)
            {
                var j = Jib(length: 10);
                var tune = GrindTune.Parse(knobs, JumpMode.Real);
                return Hopped(j, v: v, until: r => { r.GrindKnobs = tune; return r.Grinding || r.Y > j.Y + 9; });
            }
            Assert.That(Down(On()).s, Is.InRange(0, 3.4), "a down rail");
            var plain = Down(On("set=0")).s;
            Assert.That(double.IsNaN(plain) || plain > 3.6, $"left alone he flies on: {plain}");
        }

        [Test]
        public void ALatePopIsSetDownToo()
        {
            var j = Jib(length: 10);
            j.Point(-0.6, 0, out double x, out double y);
            var run = Start(j, x, y, 0, 8, PressMode.On);
            var r = run.R;
            r.Z += 0.05; r.OnGround = false; r.JumpCharge = 1; r.Vz = -1;
            r.LatePop.Open(r.AirTune.Pop, new[] { 0.0, 0.2, 0.98 });
            Ride(run, 0.02);
            Ride(run, 1 / 120.0, _ => new Input { JumpReleased = true });
            Assert.That(r.LatePop.Left, Is.EqualTo(0), "popped");
            Ride(run, 2, until: _ => r.Grinding || r.Y > j.Y + 9);
            Assert.That(Down(run).s, Is.InRange(0, 3.4));
        }

        [Test]
        public void ASpinWoundUpKeepsItsAirAndSpinsOn()
        {
            var i = new Input();
            var run = Hopped(Jib(length: 12), (r, t) =>
            {
                if (t < 0.01) r.SpinCharge = 1;
                i.Steer = !r.Grinding && Math.Abs(r.Spin) < 2.9 ? 1 : 0;
                return i;
            }, until: r => r.Grinding || r.Y > 32);
            Assert.That(run.R.Grinding, "on it");
            Assert.That(run.R.Rail.S, Is.GreaterThan(3.6), "the air a 180 needs");
            Assert.That(run.R.Rail.From, Does.EndWith("180"));
        }

        /// <summary>
        /// Ridden at `j` with jump held (and `steer` with it) and let go `late` s after he is on it. `on` is what is held after that.
        /// </summary>
        static Run LetGoLate(JibShape j, double late, double v = 10, double wound = 0, Func<Rider, Input> on = null, bool ask = false,
            string knobs = null, JumpMode mode = JumpMode.Real, Func<Rider, bool> until = null)
        {
            j.Point(-v * 0.7, 0, out double x, out double y);
            var run = Start(j, x, y, j.Heading, v, PressMode.On);
            var r = run.R;
            r.JumpMode = mode;
            if (knobs != null) r.GrindKnobs = GrindTune.Parse(knobs, mode);
            bool gone = false;
            Ride(run, 4, _ =>
            {
                if (gone) return on?.Invoke(r) ?? Across(new Input(), ask ? Toward(r, 90) : 0);
                if (r.Grinding && wound != 0) r.SpinCharge = wound;
                gone = r.Grinding && r.Rail.Time >= late - 1e-9;
                return new Input { JumpHeld = !gone, JumpReleased = gone, AcrossRight = ask && r.Grinding && Toward(r, 90) > 0 ? 1 : 0, Steer = gone && on != null ? on(r).Steer : 0 };
            }, _ => gone && (until?.Invoke(r) ?? r.Rail.Lift == 0 && (r.Grinding || run.Ends.Count > 0)));
            return run;
        }

        [Test]
        public void AJumpLetGoJustAfterHeIsOnIsAShortHopAlongIt([Values(6.0, 10, 14)] double v, [Values(0.0, 0.1, 0.19)] double late,
            [Values(0.0, 0.6)] double wound)
        {
            var j = Jib(length: 10);
            double most = 0;
            var run = LetGoLate(j, late, v, wound, until: r => { most = Math.Max(most, r.Rail.Drop); return most > 0 && !r.Rail.Lifted; });
            Assert.That((run.R.Grinding, run.Ends.Count), Is.EqualTo((true, 0)), "one grind, still on it");
            Assert.That(most, Is.InRange(0.04, 0.12), "it lifts him");
            Assert.That(run.R.Rail.S, Is.LessThan(v * (late + 0.32) + 0.3), "down a quarter of a second on");
            Ride(run, 4, Save(), _ => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().Distance, Is.GreaterThan(9), "named and measured from where he came on");
        }

        [Test]
        public void ALateHopKeepsTheSlideHeHas()
        {
            var run = LetGoLate(Jib(length: 14), 0.15, ask: true, until: r => r.Rail.Time > 0.45);
            Assert.That((run.R.Rail.Style, run.R.BrakeAmt > 0.8), Is.EqualTo((GrindStyle.Boardslide, true)));
        }

        [Test]
        public void ARunUpStillClimbingAtSpeedLeadsOntoTheJib()
        {
            // on the flat the snow climbs to the end, and at 16 m/s he comes up it too fast for a hop's catch
            var j = Jib(profile: JibProfile.Rainbow, length: 8, hill: 1.8);
            for (double s = -8; s < -1; s += 0.5)
            {
                j.Point(s, 0, out double x, out double y);
                var run = Start(j, x, y, 0, 16, PressMode.On, hill: 1.8);
                run.R.Z = run.Ground.groundHeight(x, y);
                Ride(run, 1, until: r => r.Grinding || r.Y > j.Y + 8);
                Assert.That(run.R.Grinding, $"from {s} m");
            }
        }

        [Test]
        public void HeldLongerItIsAnOllieOff()
        {
            var run = LetGoLate(Jib(length: 14), 0.25);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Pop));
        }

        [Test]
        public void AJumpPressedAgainInTheAirIsAnOllieOff()
        {
            var j = Jib(length: 14);
            var run = Hopped(j, (r, t) => new Input { JumpHeld = t > 0.05 && r.Rail.Time < 0.12, JumpReleased = r.Grinding && r.Rail.Time >= 0.12 });
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Pop), "he popped onto it, so this is the next one");
        }

        [Test]
        public void ALateHopNearTheEndRunsOffIt()
        {
            var run = LetGoLate(Jib(length: 2), 0.15, until: r => !r.Grinding);
            Assert.That((run.Ends.Count, run.Falls.Count), Is.EqualTo((1, 0)));
            Assert.That(run.R.Rail.Lifted, Is.False);
        }

        [Test]
        public void ALateHopWithASpinInItSpinsOn()
        {
            var j = Jib(length: 12);
            var run = LetGoLate(j, 0.05, 14, 1, r => new Input { Steer = (!r.Grinding || r.Rail.From == "") && Math.Abs(r.Spin) < 2.9 ? 1 : 0 },
                until: r => r.Rail.Time > 0.1 && r.Rail.From != "");
            Assert.That((run.R.Grinding, run.Ends.Count), Is.EqualTo((true, 0)), "back on, and the touch before it is no grind");
            Assert.That(run.R.Rail.From, Does.EndWith("180"));
            Assert.That(run.R.Rail.S, Is.LessThan(0.7 * j.PlanLength));
        }

        [Test]
        public void ArcadeAndTheKnobAtNoneOllieOffAsEver([Values] bool arcade)
        {
            var run = LetGoLate(Jib(length: 14), 0.1, knobs: arcade ? null : "set=0", mode: arcade ? JumpMode.Arcade : JumpMode.Real);
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Pop));
        }

        [Test]
        public void SomeWindUpFromSteeringHisLineIsSetDownToo()
        {
            var j = Jib(length: 10);
            var run = Hopped(j, (r, t) => { if (t < 0.01) r.SpinCharge = 0.8; return new Input(); }, v: 12, until: r => r.Grinding || r.Y > j.Y + 9);
            Assert.That(Down(run).s, Is.InRange(0, 3.4));
        }

        [Test]
        public void AResetForgetsALateHop()
        {
            var run = LetGoLate(Jib(length: 14), 0.05, until: r => r.Rail.Lifted);
            Assert.That(run.R.Rail.Lifted);
            run.R.Reset(0, 0, 0);
            Assert.That((run.R.Rail.Lifted, run.R.Rail.Lift, run.R.Rail.Charged), Is.EqualTo((false, 0.0, false)));
        }

        [Test]
        public void ANearlyRightLineIsFinishedAndAWideOneMisses([Values(-1, 1)] int side)
        {
            var j = Jib(length: 10);
            double reach = j.HalfTop + GrindTune.Real.Radius, line = GrindTune.Real.Line;
            Run At(double off) => Hopped(j, off: off * side, until: r => r.Grinding || r.Y > j.Y + 9);
            var near = At(reach + line - 0.05);
            Assert.That(near.R.Grinding, "just wide of the catch is brought on");
            Assert.That(near.R.Rail.T * side, Is.GreaterThan(0.12), "but off the middle, so he starts tipped");
            var wide = At(reach + line + 0.1);
            Assert.That((wide.LockStep, wide.Falls.Count), Is.EqualTo((-1, 0)), "a wide line misses");
            Assert.That(Math.Abs(wide.R.X), Is.EqualTo(reach + line + 0.1).Within(1e-6), "and is left alone");
            Assert.That(At(0.1).R.Rail.T * side, Is.EqualTo(0.1).Within(0.02), "a good line is his own");
        }

        [Test]
        public void SteeringAwayOnTheSnowTurnsTheHelpDown()
        {
            // charging, wide to the right: the help pulls left unless he steers right
            double Drift(double steer, string knobs)
            {
                var j = Jib(length: 10);
                j.Point(-5, 0.6, out double x, out double y);
                var run = Start(j, x, y, 0, 8, PressMode.On);
                run.R.GrindKnobs = GrindTune.Parse(knobs, JumpMode.Real);
                run.R.Z = run.Ground.groundHeight(x, y);
                run.R.Vz = -Math.Tan(Hill * D) * 8;
                Ride(run, 0.2, _ => new Input { JumpHeld = true, Steer = steer });
                return run.R.X;
            }
            Assert.That(Drift(0, null), Is.LessThan(Drift(0, "line=0") - 0.02), "pulled in");
            Assert.That(Drift(0.8, null), Is.EqualTo(Drift(0.8, "line=0")).Within(1e-9), "his steer wins");
        }

        [Test]
        public void TheHelpKeepsHisSpeed()
        {
            var j = Jib(length: 10);
            j.Point(-2, 0.6, out double x, out double y);
            double Speed(string knobs)
            {
                var run = Start(j, x, y, 0, 0, PressMode.On);
                var r = run.R;
                r.GrindKnobs = GrindTune.Parse(knobs, JumpMode.Real);
                r.Z = j.TopAt(0, out _) + 0.4; r.OnGround = false; r.Vy = 8; r.Vz = -0.5;
                Ride(run, 0.15);
                return Geom2D.Length(r.Vx, r.Vy);
            }
            Assert.That(Speed(null), Is.EqualTo(Speed("line=0")).Within(1e-9));
        }

        [Test]
        public void ArcadeHasNoAskAndNoHelp()
        {
            var j = Jib(length: 10);
            j.Point(-1.2, 0.3, out double x, out double y);
            double[] Air(bool jib)
            {
                var run = Start(j, x, y, 0, 0);
                var r = run.R;
                r.JumpMode = JumpMode.Arcade;
                if (!jib) r.Jibs = null;
                r.Z = j.TopAt(0, out _) + 0.5; r.OnGround = false; r.Vy = 6; r.Vz = 2; r.LateFrom = Tuning.LateAtOnce;
                Ride(run, 0.3, _ => Across(new Input(), -1));
                Assert.That(r.Grinding, Is.False);
                return new[] { r.X, r.Z, r.BoardYaw, r.Flip, r.BrakeAmt };
            }
            Assert.That(Air(true), Is.EqualTo(Air(false)));
            Assert.That(Air(true)[3], Is.LessThan(0), "the brake still flips");
            var on = Drop(FlatRail(12), 1, 0, mode: JumpMode.Arcade);
            Ride(on, 0.5, _ => Across(new Input(), -1));
            Assert.That((on.R.Rail.Style, on.R.BrakeAmt), Is.EqualTo((GrindStyle.FiftyFifty, 0.0)));
            Assert.That((RailAim.Helps(on.R), GrindTune.Arcade.Line, GrindTune.Arcade.Set), Is.EqualTo((false, 0.0, 0.0)));
        }

        [Test]
        public void AnAskedSlideCostsWhatASpunOneDoes([Values] bool sw, [Values(1.0, -1.0)] double side)
        {
            var asked = Drop(FlatRail(20), 1, 0, v: 7, set: r => r.Switch = sw);
            Ride(asked, 0.5, r => Across(new Input { Steer = Clamp1(-6 * r.Rail.Balance) }, Toward(r, 90 * side)));
            var spun = Drop(FlatRail(20), 1, 0, v: 7, turn: 80 * side, set: r => r.Switch = sw);
            asked.R.Rail.Speed = spun.R.Rail.Speed;
            foreach (double off in new[] { 1.0, -1 })
                Assert.That(Grind.Severity(asked.R, off), Is.EqualTo(Grind.Severity(spun.R, off)).Within(1e-9), $"lost to {off}");
        }

        [Test]
        public void ANosePressInAHeldSlideIsANoseslide()
        {
            var run = Hopped(Jib(length: 8), Ask(1, press: Nose));
            Assert.That(run.Ends.Single().Style, Is.EqualTo(GrindStyle.Noseslide));
        }

        [Test]
        public void AResetAndALandingForgetTheAsk()
        {
            var run = Hopped(Jib(length: 12), Ask(1), until: r => r.Rail.Time > 0.2);
            Assert.That(run.R.Rail.Asked);
            run.R.Reset(0, 0, 0);
            Assert.That((run.R.Rail.Asked, run.R.Rail.ToRight.Live, run.R.BrakeAmt), Is.EqualTo((false, false, 0.0)));
            var off = Hopped(Jib(length: 6), Ask(1));
            Ride(off, 3, _ => Across(new Input(), -1), r => r.OnGround);
            Assert.That((off.R.OnGround, off.R.Rail.Asked), Is.EqualTo((true, false)), "on the snow the brake is the brake");
        }

        [Test]
        public void SkisSlideAcrossToo()
        {
            var run = Hopped(Jib(length: 8), Ask(1), on: Discipline.Ski);
            Assert.That(run.Ends.Single().Style, Is.EqualTo(GrindStyle.Boardslide));
        }

        [Test]
        public void TheHintShowsOnTheWayToARailOnly()
        {
            var j = Jib();
            bool At(double s, double t, double heading, JumpMode mode = JumpMode.Real)
            {
                j.Point(s, t, out double x, out double y);
                var run = Start(j, x, y, heading, 7);
                run.R.JumpMode = mode;
                return RailAim.Ahead(run.R);
            }
            Assert.That(At(-20, 1, 0), "on the way");
            Assert.That(At(-20, 5, 0) || At(-20, 0, Math.PI) || At(-40, 0, 0) || At(9, 0, 0), Is.False, "wide, going away, far or past");
            Assert.That(At(-20, 1, 0, JumpMode.Arcade), Is.False);
        }

        /// <summary>
        /// A player's hands on it, so the feel cannot slip back: he sees 0.2 s late, judges the line and the presses a little
        /// out, and must still get what he asked for nearly every time from a fair line.
        /// </summary>
        [Test]
        public void AFairAttemptByHumanHandsGetsTheTrick([Values] bool slide)
        {
            var rng = new Random(7);
            double Out(double most) => (rng.NextDouble() * 2 - 1) * most;
            int ok = 0, n = 0;
            foreach (var type in new[] { JibType.Rail, JibType.Box })
                foreach (var profile in Profiles)
                    foreach (double v in new[] { 7.0, 10, 14 })
                        for (int i = 0; i < 5; i++, n++)
                        {
                            var j = Jib(type, profile, 8);
                            var run = Hopped(j, Ask(rng.Next(2) * 2 - 1, from: slide ? 0.08 + Out(0.08) : 99), off: Out(0.5), v: v + Out(1));
                            var want = slide ? GrindStyle.Boardslide : GrindStyle.FiftyFifty;
                            if (run.Ends.Count == 1 && run.Ends[0].Style == want && run.Ends[0].How == GrindExit.End) ok++;
                        }
            Assert.That(100.0 * ok / n, Is.GreaterThan(90));
        }
    }
}
