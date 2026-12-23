using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Park rails and boxes (FEAT-555): the snow built round a jib, and the grind: riding onto a buried end, sliding off the
    /// far end, a boardslide, square entries and side hits crashing, the balance tipping you off unless you steer, and a
    /// spin carried on and off the rail.
    /// </summary>
    public partial class GrindTests
    {
        const double Hill = 15;
        static readonly JibProfile[] Profiles = (JibProfile[])Enum.GetValues(typeof(JibProfile));

        static JibShape Jib(JibType type = JibType.Rail, JibProfile profile = JibProfile.Down, double length = 8, double hill = Hill,
            double heading = 0, double y = 20)
            => JibShape.Build(type, profile, length, 0, y, heading, hill, -Math.Tan(hill * D) * y);

        sealed class Run
        {
            public Rider R;
            public IGround Ground;
            public readonly List<GrindEnded> Ends = new List<GrindEnded>();
            public readonly List<FallReason> Falls = new List<FallReason>();
            public readonly List<string> Tricks = new List<string>();
            public int LockStep = -1;
        }

        static Run Start(JibShape j, double x, double y, double heading, double speed, PressMode press = PressMode.Off, double hill = Hill)
        {
            var g = ParkPlane.Falling(hill);
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            var r = new Rider(g, null) { PressMode = press, Jibs = new[] { j } };
            r.Surface.Groomed = 1;
            r.Reset(x, y, heading);
            r.Vx = Math.Sin(heading) * speed; r.Vy = Math.Cos(heading) * speed;
            var run = new Run { R = r, Ground = g };
            r.GrindEnded += e => run.Ends.Add(e);
            r.Fell += f => run.Falls.Add(f);
            r.TrickLanded += t => run.Tricks.Add(t);
            return run;
        }

        /// <summary>up to `seconds` of steps under `input` (fed the rider each step), until `until` holds</summary>
        static void Ride(Run run, double seconds, Func<Rider, Input> input = null, Func<Rider, bool> until = null)
        {
            var inp = new Input();
            for (int i = 0; i < seconds * 120; i++)
            {
                var step = input?.Invoke(run.R) ?? inp;
                run.R.Update(DT, step);
                if (run.LockStep < 0 && run.R.Grinding) run.LockStep = i;
                if (until != null && until(run.R)) return;
            }
        }

        // ---- the snow round a jib

        [Test]
        public void TheSnowOnlyFillsAndBuriesTheUphillEnd([ValueSource(nameof(Profiles))] JibProfile profile)
        {
            foreach (var type in new[] { JibType.Rail, JibType.Box })
                foreach (double hill in new[] { 3.0, 15, 25 })
                {
                    var j = Jib(type, profile, 8, hill);
                    Assert.That(j, Is.Not.Null);
                    for (double s = -12; s < j.PlanLength + 25; s += 0.1)
                        for (double t = -6; t <= 6; t += 0.5)
                        {
                            j.Point(s, t, out double x, out double y);
                            Assert.That(j.Offset(x, y, out _, out _), Is.GreaterThanOrEqualTo(0), $"{type} {profile} {hill} fills at s {s:F1} t {t}");
                        }
                    j.Point(0, 0, out double x0, out double y0);
                    double snow0 = j.Z0 + j.Offset(x0, y0, out _, out _);
                    Assert.That(j.TopAt(0, out _) - snow0, Is.EqualTo(JibShape.Buried).Within(1e-9), "the uphill end is buried");
                    double mid = j.PlanLength / 2, hillAt = j.Z0 - Math.Tan(hill * D) * mid;
                    j.Point(mid, 0, out double xm, out double ym);
                    Assert.That(j.TopAt(mid, out _) - (hillAt + j.Offset(xm, ym, out _, out _)), Is.EqualTo(j.Stand).Within(1e-6), "the deck under the middle");
                }
        }

        [Test]
        public void TheOutrunIsALevelPadBeforeTheRunOut()
        {
            var j = Jib(profile: JibProfile.Flat);
            double Over(double s) { j.Point(s, 0, out double x, out double y); return j.Offset(x, y, out _, out _); }
            double end = Over(j.PlanLength - 0.01);
            Assert.That(Over(j.PlanLength + JibShape.OutPad - 0.01), Is.EqualTo(end).Within(0.02), "the deck runs on past the end");
            Assert.That(Over(j.PlanLength + JibShape.OutPad + 2), Is.LessThan(end), "then falls back to the hill");
        }

        [TestCase(-4.0, true)]
        [TestCase(-7.0, false)]
        [TestCase(31.0, false)]
        public void ALittleUphillBenchIsFilledLevel(double hill, bool builds)
        {
            var j = Jib(profile: JibProfile.Flat, hill: hill);
            Assert.That(j != null, Is.EqualTo(builds));
            if (j == null) return;
            for (double s = 0; s <= j.PlanLength; s += 0.5)
            {
                j.Point(s, 0, out double x, out double y);
                Assert.That(j.Offset(x, y, out _, out _), Is.GreaterThanOrEqualTo(0), $"fills at {s} m");
                Assert.That(j.TopAt(s, out _) - (j.Z0 - Math.Tan(hill * D) * s + j.Offset(x, y, out _, out _)), Is.EqualTo(j.StandAt(s)).Within(1e-6));
            }
        }

        [Test]
        public void TheProfilesRunAsNamed()
        {
            Jib(profile: JibProfile.Flat).TopAt(4, out double flat);
            Assert.That(flat, Is.EqualTo(0), "flat is level");
            Jib(profile: JibProfile.Down).TopAt(4, out double down);
            Assert.That(-down, Is.EqualTo(Math.Tan(Hill * D)).Within(1e-9), "down falls at the hill's grade");
            var fd = Jib(profile: JibProfile.FlatDown);
            fd.TopAt(1, out double a); fd.TopAt(fd.PlanLength - 1, out double b);
            Assert.That((a, b < 0), Is.EqualTo((0.0, true)), "flat then down");
            var rb = Jib(profile: JibProfile.Rainbow);
            Assert.That(rb.TopAt(rb.PlanLength / 2, out _) - rb.TopAt(0, out _), Is.EqualTo(JibShape.Arch).Within(1e-9), "the arch");
            var steep = Jib(profile: JibProfile.Down, hill: 60);
            Assert.That(steep, Is.Null, "too steep to build");
            Assert.That(JibShape.Build(JibType.Box, JibProfile.Flat, 0, 0, 0, 0, 10, 0), Is.Null, "no length");
            Assert.That(JibShape.Build(JibType.Box, JibProfile.Flat, double.NaN, 0, 0, 0, 10, 0), Is.Null, "NaN length");
        }

        [Test]
        public void TheOffsetsSlopeIsItsGradient()
        {
            var j = JibShape.Build(JibType.Box, JibProfile.FlatDown, 8, 4, -3, 0.7, 12, 0);
            var rng = new Random(3);
            const double e = 1e-5;
            int n = 0;
            while (n < 400)
            {
                double s = rng.NextDouble() * (j.PlanLength + 14) - 6, t = (rng.NextDouble() - 0.5) * 10;
                j.Point(s, t, out double x, out double y);
                double h = j.Offset(x, y, out double gx, out double gy);
                if (h < 0.02) continue;
                double nx = (j.Offset(x + e, y, out _, out _) - j.Offset(x - e, y, out _, out _)) / (2 * e);
                double ny = (j.Offset(x, y + e, out _, out _) - j.Offset(x, y - e, out _, out _)) / (2 * e);
                if (Math.Abs(nx - gx) > 1e-3 || Math.Abs(ny - gy) > 1e-3)
                {
                    // a crease (a kink in the profile, the deck's edge) has two one-sided slopes; skip within 1 cm of one
                    double kx = (j.Offset(x + 0.01, y, out _, out _) - j.Offset(x - 0.01, y, out _, out _)) / 0.02;
                    if (Math.Abs(kx - nx) > 1e-3) continue;
                }
                Assert.That(gx, Is.EqualTo(nx).Within(1e-3), $"x slope at s {s:F2} t {t:F2}");
                Assert.That(gy, Is.EqualTo(ny).Within(1e-3), $"y slope at s {s:F2} t {t:F2}");
                n++;
            }
        }

        [Test]
        public void NaNIsOffTheJib()
        {
            var j = Jib();
            Assert.That(j.Offset(double.NaN, 3, out double gx, out double gy), Is.EqualTo(0));
            Assert.That((gx, gy), Is.EqualTo((0.0, 0.0)));
        }

        // ---- the grind

        [Test]
        public void RidingOntoTheBuriedEndLocksSlidesToTheEndAndDrops()
        {
            var j = Jib();
            var run = Start(j, 0, 8, 0, 7);
            Ride(run, 4, until: r => run.Ends.Count > 0);
            Assert.That(run.LockStep, Is.GreaterThanOrEqualTo(0), "locked onto the rail");
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.End));
            Assert.That(run.Ends[0].Style, Is.EqualTo(GrindStyle.FiftyFifty));
            Assert.That(run.Ends[0].Distance, Is.GreaterThan(j.Length - 1.5), "most of the rail");
            Assert.That(run.R.OnGround, Is.False, "off the end into the air");
            Ride(run, 3, until: r => r.OnGround);
            Assert.That((run.R.OnGround, run.R.Crashed > 0, run.Falls.Count), Is.EqualTo((true, false, 0)), "lands on the run-out");
        }

        [Test]
        public void OnlyTheGrindWritesOnGroundWhileGrinding()
        {
            var run = Start(Jib(length: 12), 0, 8, 0, 7);
            var seen = new List<bool>();
            Ride(run, 4, until: r => { if (r.Grinding) seen.Add(r.OnGround); return run.Ends.Count > 0; });
            Assert.That(seen, Is.Not.Empty);
            Assert.That(seen.All(g => g), "on the rail every step");
        }

        [Test]
        public void TheGrindFollowsTheRailAtItsHeight()
        {
            var j = Jib(profile: JibProfile.DownFlatDown, length: 12, heading: 0.3);
            j.Point(-4, 0, out double x, out double y);
            var run = Start(j, x, y, 0.3, 7);
            double worst = 0;
            Ride(run, 4, until: r =>
            {
                if (r.Grinding)
                {
                    j.Local(r.X, r.Y, out double s, out double t);
                    worst = Math.Max(worst, Math.Abs(r.Z - j.TopAt(Math.Min(j.PlanLength, Math.Max(0, s)), out _)));
                }
                return run.Ends.Count > 0;
            });
            Assert.That(run.LockStep, Is.GreaterThanOrEqualTo(0));
            Assert.That(worst, Is.LessThan(1e-9), "the board on the top");
        }

        [Test]
        public void TheBoardAcrossTheRailIsABoardslide()
        {
            var j = Jib(length: 10);
            double top = j.TopAt(1, out _);
            var run = Start(j, 0, 21, Math.PI / 2, 0);
            var r = run.R;
            r.Z = top + 0.1; r.OnGround = false; r.Vy = 6; r.Vx = 0; r.Vz = -1;
            double across = 0;
            int steps = 0;
            Ride(run, 2, until: x =>
            {
                if (x.Grinding) { across = Math.Max(across, Math.Abs(angle(x.BoardYaw - x.Heading))); steps++; }
                return run.Ends.Count > 0;
            });
            Assert.That(run.Ends.Single().Style, Is.EqualTo(GrindStyle.Boardslide));
            Assert.That(across, Is.GreaterThan(80), "the board swung across the line");
            Assert.That(steps, Is.GreaterThan(30));
        }

        [Test]
        public void ASquareEntryHangsUpOnTheRail()
        {
            var j = Jib(length: 10);
            double top = j.TopAt(4, out _);
            j.Point(4, -0.2, out double x, out double y);
            var run = Start(j, x, y, Math.PI / 2, 0);
            var r = run.R;
            r.Z = top + 0.08; r.OnGround = false; r.Vx = 5; r.Vy = 1; r.Vz = -2;
            Ride(run, 0.5);
            Assert.That(run.Falls, Is.EqualTo(new[] { FallReason.Rail }));
            Assert.That(run.LockStep, Is.EqualTo(-1));
        }

        [Test]
        public void RidingIntoTheSideCrashesButTheShoulderBesideItRides()
        {
            var j = Jib(profile: JibProfile.Flat, length: 8);
            j.Point(4, -1.0, out double x, out double y);
            var across = Start(j, x, y, Math.PI / 2 - 0.4, 4);
            Ride(across, 1.5);
            Assert.That(across.Falls, Is.EqualTo(new[] { FallReason.Rail }), "rode into the rail's side");

            j.Point(-6, 0.6, out x, out y);
            var beside = Start(j, x, y, 0, 6);
            Ride(beside, 3);
            Assert.That((beside.Falls.Count, beside.LockStep), Is.EqualTo((0, -1)), "0.6 m beside the rail on its shoulder");
        }

        [Test]
        public void ARiderWithNoJibsNeverGrinds()
        {
            var j = Jib();
            var run = Start(j, 0, 8, 0, 7);
            run.R.Jibs = null;
            Ride(run, 3);
            Assert.That((run.LockStep, run.Falls.Count), Is.EqualTo((-1, 0)));
        }

        [Test]
        public void ANearMissOutsideTheSnapRadiusRidesBy()
        {
            var j = Jib(length: 10);
            double top = j.TopAt(3, out _);
            j.Point(3, GrindTune.Real.Radius + j.HalfTop + 0.1, out double x, out double y);
            j.Point(3, GrindTune.Real.Radius + j.HalfTop + GrindTune.Real.Line + 0.1, out double wx, out double wy);
            var run = Start(j, wx, wy, 0, 0);
            var r = run.R;
            r.Z = top + 0.04; r.OnGround = false; r.Vy = 6; r.Vz = -0.5;
            Ride(run, 0.3);
            Assert.That(run.LockStep, Is.EqualTo(-1), "Realistic: past the snap and the line's help");
            var arcade = Start(j, x, y, 0, 0);
            arcade.R.JumpMode = JumpMode.Arcade;
            arcade.R.Z = top + 0.04; arcade.R.OnGround = false; arcade.R.Vy = 6; arcade.R.Vz = -0.5;
            Ride(arcade, 0.3);
            Assert.That(arcade.LockStep, Is.GreaterThanOrEqualTo(0), "Arcade's wider snap catches it");
        }

        [Test]
        public void TheBalanceTipsYouOffUnlessYouSteerIt()
        {
            JibShape Long() => Jib(JibType.Box, JibProfile.Down, 30, hill: 6);
            var off = Start(Long(), 0, 12, 0, 6, PressMode.Hard, hill: 6);
            Ride(off, 8, until: r => off.Ends.Count > 0);
            Assert.That(off.Ends.Single().How, Is.EqualTo(GrindExit.Side), "Hard and no steer: off a side");
            Assert.That(off.Ends[0].Time, Is.LessThan(4));
            Ride(off, 3, until: r => r.OnGround);
            off.R.Jibs[0].Local(off.R.X, off.R.Y, out _, out double t);
            Assert.That(Math.Abs(t), Is.GreaterThan(0.3), "landed beside the box");

            var held = Start(Long(), 0, 12, 0, 6, PressMode.Hard, hill: 6);
            var steer = new Input();
            Ride(held, 12, r => { steer.Steer = -Math.Sign(r.Rail.Balance); return steer; }, r => held.Ends.Count > 0);
            Assert.That(held.Ends.Single().How, Is.EqualTo(GrindExit.End), "steering against the tip rides it out");

            var calm = Start(Long(), 0, 12, 0, 6, PressMode.Off, hill: 6);
            Ride(calm, 12, until: r => calm.Ends.Count > 0);
            Assert.That(calm.Ends.Single().How, Is.EqualTo(GrindExit.End), "Press balance Off never tips");
        }

        [Test]
        public void TooSlowOnAFlatBoxStallsOffTheSide()
        {
            var j = Jib(JibType.Box, JibProfile.Flat, 12);
            var run = Start(j, 0, 16, 0, 3);
            Ride(run, 6, until: r => run.Ends.Count > 0);
            Assert.That(run.LockStep, Is.GreaterThanOrEqualTo(0));
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Side));
            Assert.That(double.IsFinite(run.R.X) && double.IsFinite(run.R.Vx), "no NaN from the stop");
        }

        [Test]
        public void ResettingMidGrindLeavesTheRail()
        {
            var run = Start(Jib(length: 12), 0, 8, 0, 7);
            Ride(run, 3, until: r => r.Grinding);
            Assert.That(run.R.Grinding);
            run.R.Reset(0, 0, 0);
            Assert.That(run.R.Grinding, Is.False);
            Assert.That(run.R.ToggleBoard(), Is.EqualTo("").Or.EqualTo("fast"), "the board key is free again");
        }

        [Test]
        public void ARewindMidGrindPutsTheRiderBackOnTheSnow()
        {
            var run = Start(Jib(length: 12), 0, 8, 0, 7);
            var rp = new Replay();
            rp.samples.Add(new ReplaySample { t = 0, x = 0, y = 8, f = 1 });
            rp.samples.Add(new ReplaySample { t = 0.05, x = 0, y = 8.3, f = 1 });
            rp.t = 0.05;
            Ride(run, 3, until: r => r.Grinding);
            var w = new Rewind();
            w.Frame(rp, 0.02);
            Assert.That(w.Land(rp, run.R, run.Ground), Is.True);
            Assert.That(run.R.Grinding, Is.False, "the put-back is on the snow");
        }

        [Test]
        public void ASpinCarriedOntoTheRailSpinsOffItAtTheSameRate()
        {
            var j = Jib(length: 6);
            double top = j.TopAt(0.8, out _);
            var run = Start(j, 0, 20.8, Math.PI, 0);
            var r = run.R;
            // a 180 on: in the air, turned round from the travel, still wound up
            r.Z = top + 0.05; r.OnGround = false; r.Vy = 7; r.Vz = -7 * Math.Tan(Hill * D) - 0.5; r.Spin = Math.PI; r.SpinCharge = 1;
            bool wasSwitch = r.Switch;
            var inp = new Input { Steer = 1 };
            Ride(run, 0.1, _ => inp, x => x.Grinding);
            Assert.That(r.Grinding, "locked on");
            Assert.That(r.Switch, Is.Not.EqualTo(wasSwitch), "landed the 180 on switch");
            Ride(run, 2, _ => inp, x => run.Ends.Count > 0);
            Assert.That(run.Ends.Single().From, Does.EndWith("180"), "named the 180 on");
            Assert.That(r.SpinCharge, Is.EqualTo(1), "the wind-up held through the grind");
            double h0 = r.Heading;
            run.R.Update(DT, inp);
            double rate = angle(r.Heading - h0) * D / DT;
            Assert.That(rate, Is.EqualTo(Tuning.JumpPopFor(r.JumpMode).Spin).Within(1e-6), "spinning off at the full wound rate");
        }

        [Test]
        public void ALateSpinAnswersOffTheEndButNotOffASide()
        {
            double Rate(Run run)
            {
                Assert.That(run.R.OnGround, Is.False, "off it into the air");
                double h0 = run.R.Heading;
                run.R.Update(DT, new Input { Steer = 1 });
                return angle(run.R.Heading - h0) * D / DT;
            }
            var end = Start(Jib(), 0, 8, 0, 7);
            Ride(end, 4, until: r => end.Ends.Count > 0);
            Assert.That(end.Ends.Single().How, Is.EqualTo(GrindExit.End));
            Assert.That(Rate(end), Is.EqualTo(AirTune.Real.Spin * Tuning.JumpPopReal.Spin).Within(1e-6), "the late share, as off a lip");

            var side = Start(Jib(JibType.Box, JibProfile.Down, 30, hill: 6), 0, 12, 0, 6, PressMode.Hard, hill: 6);
            Ride(side, 8, until: r => side.Ends.Count > 0);
            Assert.That(side.Ends.Single().How, Is.EqualTo(GrindExit.Side));
            Assert.That(Rate(side), Is.EqualTo(0), "the steer was balancing, not spinning");
        }

        [Test]
        public void ARailCaughtInsideTheLatePopsWaitSpendsTheJump()
        {
            var j = Jib(length: 10);
            var run = Start(j, 0, 21, 0, 0);
            var r = run.R;
            r.Z = j.TopAt(1, out _) + 0.04; r.OnGround = false; r.Vy = 6; r.Vz = -1; r.JumpCharge = 1;
            r.LatePop.Left = 0.1; r.LatePop.Spent = true;
            Ride(run, 0.1, until: x => x.Grinding);
            Assert.That((r.Grinding, r.JumpCharge, r.LatePop.Left), Is.EqualTo((true, 0.0, 0.0)));
        }

        [Test]
        public void APopOffTheRailLeavesUpward([Values(JibProfile.Down, JibProfile.Flat)] JibProfile profile)
        {
            // charged on the way in and let go on the rail's first metre, where the deck under it still rises from the buried end;
            // with the help onto it off, or that would be his hop onto the rail
            var run = Start(Jib(profile: profile, length: 12), 0, 8, 0, 7, PressMode.On);
            run.R.GrindKnobs = GrindTune.Parse("set=0", JumpMode.Real);
            var held = new Input { JumpHeld = true };
            Ride(run, 3, _ => held, r => r.Grinding);
            Assert.That(run.R.Rail.S, Is.LessThan(1));
            run.R.Jibs[0].TopAt(run.R.Rail.S, out double k);
            double along = (run.R.Vy + k * run.R.Vz) / Math.Sqrt(1 + k * k);
            run.R.Update(DT, new Input { JumpReleased = true });
            Assert.That(run.Ends.Single().How, Is.EqualTo(GrindExit.Pop));
            Assert.That(run.R.OnGround, Is.False);
            double off = (-k * run.R.Vy + run.R.Vz) / Math.Sqrt(1 + k * k); // the velocity away from the rail, up its normal
            Assert.That(off, Is.GreaterThan(1), "popped up off the rail");
            // the pop goes up off the rail, not tipped by the snow under it
            Assert.That((run.R.Vy + k * run.R.Vz) / Math.Sqrt(1 + k * k), Is.EqualTo(along).Within(0.15), "no push along the rail");
        }

        [Test]
        public void TheGrindIsNamed()
        {
            Assert.That(Grind.Name(new GrindEnded(GrindStyle.FiftyFifty, GrindExit.End, false, 6, 1, "", JibType.Rail)), Is.EqualTo("50-50"));
            Assert.That(Grind.Name(new GrindEnded(GrindStyle.Boardslide, GrindExit.End, true, 6, 1, "Backside 180", JibType.Box)),
                Is.EqualTo("Backside 180 to switch boardslide"));
        }
    }
}
