using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The air out of the halfpipe: how high and how long, where it comes back, what a bad takeoff and a bad landing cost, the
    /// tricks, and a run that links hits. Every test prints what it measured.
    /// </summary>
    public class PipeAirTests
    {
        const double Up = 90 * D;

        static void Say(string text) => TestContext.WriteLine(text);

        /// <summary>One air, from the step he leaves the snow to the step he is back on it.</summary>
        sealed class Hit
        {
            /// <summary>the true speed as he left, as he came down and a moment after (m/s)</summary>
            public double Off, Into, After;
            /// <summary>the most height over the lip, and how far under it he landed (m, square to the hill), and the air's time (s)</summary>
            public double Top = double.NegativeInfinity, Under, Time;
            /// <summary>how far outside the lip he landed (m, negative inside)</summary>
            public double Out;
            /// <summary>the rider's own spin and flip (degrees)</summary>
            public double Spin, Flip;
            public LandingQuality? How;
            public bool SwitchBefore, SwitchAfter, Pipe;
            /// <summary>the board off its travel after the landing (degrees)</summary>
            public double OffLine;

            public override string ToString() => $"off at {f(Off)} m/s, {f(Top)} m over the lip, {f(Time)} s, down {f(Under)} m under it and {f(Out)} m outside, "
                + $"{How}, {f(Into)} m/s in and {f(After)} on, board {f(OffLine, 1)} deg off its travel";
        }

        /// <summary>rides `ground` to the takeoff, then `air` (both told the rider) to the snow again</summary>
        static Hit Fly(PipeRun run, Func<Rider, Input> ground = null, Func<Rider, Input> air = null, Action<Rider> atTakeoff = null)
        {
            var r = run.R;
            var hit = new Hit();
            void Down(Landing l) { hit.How = l.Quality; hit.Spin = l.Spin; hit.Flip = l.Flip; hit.Time = l.Air; }
            r.Landed += Down;
            for (int i = 0; i < 600 && r.OnGround; i++) run.Ride(DT, ground?.Invoke(r));
            Assert.That(r.OnGround, Is.False, "off the snow");
            atTakeoff?.Invoke(r);
            hit.Off = run.True; hit.SwitchBefore = r.Switch;
            double across = 0, height = 0;
            for (int i = 0; i < 1200 && !r.OnGround; i++)
            {
                hit.Into = run.True;
                run.Ride(DT, air?.Invoke(r));
                run.Pipe.Section(r.X, r.Y, r.Z, out _, out across, out height);
                hit.Top = Math.Max(hit.Top, height - run.Pipe.Spec.Wall);
                Assert.That(double.IsFinite(r.X + r.Y + r.Z + r.Heading + r.BoardYaw + r.Vx + r.Vy + r.Vz), "no NaN");
            }
            r.Landed -= Down;
            Assert.That(r.OnGround, "down again");
            hit.Under = run.Pipe.Spec.Wall - height; hit.Out = Math.Abs(across) - run.Pipe.HalfWidth;
            hit.After = run.True; hit.SwitchAfter = r.Switch; hit.Pipe = r.InPipe;
            hit.OffLine = r.InPipe ? angle(run.Yaw - run.Travel) : angle(r.Heading - Math.Atan2(r.Vx, r.Vy));
            return hit;
        }

        /// <summary>on the right wall `under` metres of snow below the lip, on a line of `yaw` degrees, `across` m/s of it up the wall</summary>
        static PipeRun UnderTheLip(PipeRun run, double yaw, double across, double under = 1)
            => run.Put(40, run.Pipe.LipU - under, yaw * D, across / Math.Sin(yaw * D));

        /// <summary>jump held (with `steer`) up the wall and let go `before` seconds before the lip; a negative one, that long after it</summary>
        static (Func<Rider, Input> ground, Func<Rider, Input> air) Jump(PipeRun run, double before, double steer = 0, Func<Rider, Input> after = null)
        {
            bool let = false;
            Input Go(bool now)
            {
                var input = let ? new Input() : new Input { JumpHeld = !now, JumpReleased = now, Steer = steer };
                let |= now;
                return input;
            }
            return (r => Go(!let && before >= 0 && run.Pipe.LipU - Math.Abs(r.Pipe.U) <= Math.Abs(run.Across) * before),
                r => !let ? Go(before < 0 && r.AirTime >= -before) : after?.Invoke(r));
        }

        // ---- the height, the time and the way back

        [Test]
        public void TheHeightAndTimeOfTheAirArePhysics([Values(13, 14, 15, 16)] double speed)
        {
            var hit = Fly(new PipeRun("", 0).Put(20, 0, Up, speed));
            double top = hit.Off * hit.Off / 2 / Tuning.G, time = (hit.Off + Math.Sqrt(hit.Off * hit.Off + 2 * Tuning.G * hit.Under)) / Tuning.G;
            Say($"{speed} m/s at the bottom: {hit}; physics says {f(top)} m and {f(time)} s");
            Assert.That(hit.Top, Is.EqualTo(top).Within(top * 0.03 + 0.02));
            Assert.That(hit.Time, Is.EqualTo(time).Within(0.03));
            Assert.That(hit.Pipe && hit.How == LandingQuality.Clean, "back on the wall, clean");
        }

        [Test]
        public void AStraightAirComesBackJustInsideTheLip([Values(50, 60, 70, 80, 90)] double yaw, [Values(3, 6, 10)] double across, [Values] JumpMode mode)
        {
            var run = UnderTheLip(new PipeRun("", PipeRun.Pitch, mode), yaw, across + 2);
            var hit = Fly(run);
            Say($"{mode}, a line of {yaw} deg: {hit}");
            Assert.That(hit.Pipe, "back in the pipe");
            Assert.That(hit.How, Is.EqualTo(LandingQuality.Clean));
            Assert.That(hit.Under, Is.InRange(0.2, 1.0), "just inside the lip");
            Assert.That(Math.Abs(hit.OffLine), Is.LessThan(5), "the board along his travel, with no steering");
            run.Ride(1);
            Assert.That(run.Falls, Is.EqualTo(0), "and rides on: " + run.Why);
            Assert.That(run.R.InPipe);
        }

        [Test]
        public void ALineShortOfStraightUpTurnsNoseFirstAndStraightUpComesBackFakie()
        {
            var line = Fly(UnderTheLip(new PipeRun(), 60, 8));
            var up = Fly(UnderTheLip(new PipeRun("", 0), 90, 8));
            Say($"60 deg: switch {line.SwitchBefore} to {line.SwitchAfter}; straight up: {up.SwitchBefore} to {up.SwitchAfter}");
            Assert.That(line.SwitchAfter, Is.EqualTo(line.SwitchBefore));
            Assert.That(up.SwitchAfter, Is.Not.EqualTo(up.SwitchBefore));
        }

        [Test]
        public void SkisAlwaysComeDownForwards()
        {
            var run = UnderTheLip(new PipeRun("", 0), 90, 8);
            run.R.Discipline = Discipline.Ski;
            var hit = Fly(run);
            Say($"skis, straight up: {hit}");
            Assert.That(hit.Pipe && hit.How == LandingQuality.Clean);
            Assert.That(Math.Abs(hit.OffLine), Is.LessThan(5));
        }

        [Test]
        public void OverTheLipAtACrawlIsAHopBackIn()
        {
            var run = new PipeRun("drag=0", 0);
            // only just enough to reach the lip
            double rise = run.Pipe.Spec.Wall - run.Pipe.At(run.Pipe.LipU - 1).Height;
            var hit = Fly(UnderTheLip(run, 90, Math.Sqrt(2 * Tuning.G * rise) + 0.02));
            Say(hit.ToString());
            Assert.That(hit.Off, Is.LessThan(1.5));
            Assert.That(hit.Pipe);
        }

        [Test]
        public void ACleanReEntryKeepsTheSpeed([Values(4, 7, 10)] double across)
        {
            var hit = Fly(UnderTheLip(new PipeRun(), 65, across + 1.5));
            Say($"{hit}: keeps {f(hit.After / hit.Into * 100, 1)}% of the speed he came down at, {f(hit.After / hit.Off * 100, 1)}% of the speed he left with");
            Assert.That(hit.How, Is.EqualTo(LandingQuality.Clean));
            Assert.That(hit.After, Is.GreaterThan(hit.Into * 0.9));
            Assert.That(hit.After, Is.LessThanOrEqualTo(hit.Into + 0.1), "and gains none");
        }

        // ---- the takeoff

        [Test]
        public void HowFarOffTheLineATakeoffCanBe()
        {
            double In(double steer, JumpMode mode, out string text)
            {
                var run = UnderTheLip(new PipeRun("", PipeRun.Pitch, mode), 60, 9, 2);
                double edge = 0;
                var hit = Fly(run, r => { edge = r.Edge / D; return new Input { Steer = steer }; });
                text = $"steer {f(steer, 1)} up the wall, {f(edge, 0)} deg of edge at the lip: {f(hit.Out)} m outside it, {(hit.Pipe ? "the pipe" : "the deck")}, {hit.How}";
                Assert.That(hit.Pipe, Is.EqualTo(hit.Out < 0));
                return hit.Out;
            }
            double worst = double.NegativeInfinity, last = 0;
            for (double steer = 0; steer < 1.05; steer += 0.1)
            {
                last = In(steer, JumpMode.Real, out string text);
                Say(text);
                Assert.That(last, Is.GreaterThan(worst - 0.2), "further off the line never lands much further in");
                worst = Math.Max(worst, last);
                if (steer == 0) Assert.That(last, Is.LessThan(0), "calm: inside");
            }
            Assert.That(last, Is.GreaterThan(0.5), "a hard edge up the wall: out on the deck");
            Assert.That(In(1, JumpMode.Arcade, out string arcade), Is.LessThan(0), "Arcade always comes back");
            Say("Arcade, " + arcade);
        }

        [Test]
        public void ABoardAcrossItsTravelAtTheLipGoesToTheDeckToo()
        {
            var run = UnderTheLip(new PipeRun(), 60, 9);
            var hit = Fly(run, r => new Input { Brake = true });
            Say($"braking over the lip: {hit}");
            Assert.That(hit.Pipe, Is.False);
            Assert.That(hit.Top, Is.GreaterThan(0.2));
        }

        [Test]
        public void OnTheDeckHeLandsAlongHisTravelAndRidesOn([Values(60, 80)] double yaw)
        {
            var run = UnderTheLip(new PipeRun(), yaw, 9, 2);
            var hit = Fly(run, r => new Input { Steer = 1 });
            Say($"{yaw} deg: {hit}");
            Assert.That(hit.Pipe, Is.False);
            Assert.That(hit.Out, Is.InRange(0, PipeSnow.Deck));
            Assert.That(hit.How, Is.EqualTo(LandingQuality.Clean));
            Assert.That(Math.Abs(hit.OffLine), Is.LessThan(10));
            Assert.That(run.R.Pipe.Air, Is.Null);
            run.Ride(0.3);
            Assert.That(run.Falls, Is.EqualTo(0), run.Why);
            Assert.That(run.R.Z, Is.EqualTo(run.Ground.groundHeight(run.R.X, run.R.Y)).Within(0.3), "on the snow");
        }

        [Test]
        public void AWoundUpSpinUpTheWallIsNotABadTakeoff()
        {
            var run = UnderTheLip(new PipeRun(), 60, 12, 4);
            var (ground, air) = Jump(run, -0.05, 1); // held over the lip, where the edge would count
            var hit = Fly(run, ground, air);
            Say($"wound up the wall: {hit}");
            Assert.That(hit.Pipe, "back in the pipe");
        }

        [Test]
        public void APopAtTheLipGoesUpAndComesBackIn([Values] JumpMode mode)
        {
            Hit Pop(double? before)
            {
                var run = UnderTheLip(new PipeRun("", PipeRun.Pitch, mode), 70, 10, 4);
                if (before == null) return Fly(run);
                var (ground, air) = Jump(run, before.Value);
                return Fly(run, ground, air);
            }
            var none = Pop(null);
            Say($"{mode}, no jump: {none}");
            foreach (double before in new[] { 0.1, DT * 0.99, -0.05 })
            {
                var hit = Pop(before);
                Say($"let go {f(before)} s before the lip: {hit}");
                Assert.That(hit.Top, Is.GreaterThan(none.Top + 0.3), "higher");
                Assert.That(hit.Pipe && hit.How == LandingQuality.Clean, "and still back on the wall");
            }
        }

        [Test]
        public void AJumpHeldThroughTheLipIsSpentByTheLanding()
        {
            var run = UnderTheLip(new PipeRun(), 70, 10, 4);
            Fly(run, r => new Input { JumpHeld = true });
            Assert.That((run.R.LatePop.Left, run.R.JumpCharge), Is.EqualTo((0.0, 0.0)));
        }

        // ---- the tricks

        /// <summary>a spin of `turn` degrees off the right wall, wound up on it or started in the air, down the pipe or up it</summary>
        static Hit Spin(double turn, bool wound, double steer, out PipeRun run)
        {
            run = UnderTheLip(new PipeRun(), 60, 12.5, 4);
            Input Turn(Rider r) => new Input { Steer = Math.Abs(r.Spin) < turn * D ? steer : 0 };
            var (ground, air) = Jump(run, 0.05, wound ? steer : 0, Turn);
            return Fly(run, ground, air);
        }

        [Test]
        public void SpinsLandClean([Values(180, 360)] double turn, [Values(-1, 1)] double steer)
        {
            var hit = Spin(turn, true, steer, out var run);
            Say($"{f(hit.Spin, 0)} deg: {hit}");
            Assert.That(hit.Spin, Is.EqualTo(turn).Within(10));
            Assert.That(hit.Pipe && hit.How == LandingQuality.Clean);
            Assert.That(hit.SwitchAfter != hit.SwitchBefore, Is.EqualTo(turn == 180), "a 180 lands the other way round, a 360 as he left");
            Assert.That(Math.Abs(hit.OffLine), Is.LessThan(15));
        }

        [Test]
        public void ASpinStartedInTheAirAnswers()
        {
            var hit = Spin(180, false, -1, out _);
            Say($"with no wind-up, {f(hit.Spin, 0)} deg: {hit}");
            Assert.That(hit.Spin, Is.EqualTo(180).Within(10));
            Assert.That(hit.Pipe && hit.How == LandingQuality.Clean);
        }

        [Test]
        public void ASpinQuarterRoundIsRiddenAwayFromTheWallAtHalfTheSpeed()
        {
            var hit = Spin(90, true, -1, out var run);
            Say($"{f(hit.Spin, 0)} deg: {hit}, keeps {f(hit.After / hit.Into * 100, 0)}%");
            Assert.That(hit.How, Is.EqualTo(LandingQuality.Sketchy));
            Assert.That(run.Falls, Is.EqualTo(0), run.Why);
            Assert.That(hit.After, Is.LessThan(hit.Into * 0.65));
        }

        /// <summary>a backflip off a loaded tail, let go so it coasts to a stop `left` degrees short of all the way round</summary>
        static Hit Backflip(double left, out PipeRun run)
        {
            run = UnderTheLip(new PipeRun(), 75, 13, 4);
            bool done = false;
            return Fly(run, r => new Input { Lean = -1 }, r =>
            {
                done |= Math.Abs(r.Flip) + Math.Abs(r.FlipRate) / Tuning.FlipDecay > (360 - left) * D;
                return new Input { Brake = !done };
            });
        }

        [Test]
        public void AFlipAllTheWayRoundLandsCleanAndAShortOneIsAFall()
        {
            var full = Backflip(0, out _);
            var half = Backflip(120, out var run);
            Say($"{f(full.Flip, 0)} deg: {full}");
            Say($"{f(half.Flip, 0)} deg: {half}; {run.Why}");
            Assert.That(full.Flip, Is.EqualTo(360).Within(35));
            Assert.That(full.Pipe && full.How == LandingQuality.Clean);
            Assert.That(half.How, Is.EqualTo(LandingQuality.Crash));
            Assert.That(run.Falls, Is.EqualTo(1));
        }

        // ---- landing low

        /// <summary>straight up out of the pipe at `up` m/s, thrown in so he comes down in the middle of the flat</summary>
        static Hit IntoTheFlat(double up, double spin, out PipeRun run)
        {
            var pipe = run = new PipeRun("", 0);
            UnderTheLip(run, 90, Math.Sqrt(up * up + 2 * Tuning.G), 1);
            return Fly(run, null, r => new Input { Steer = Math.Abs(r.Spin) < spin * D ? 1 : 0 }, r =>
            {
                double time = (r.Vz + Math.Sqrt(r.Vz * r.Vz + 2 * Tuning.G * pipe.Pipe.Spec.Wall)) / Tuning.G;
                r.Vx = -pipe.Pipe.HalfWidth / time;
            });
        }

        [Test]
        public void ALandingLowInTheFlatIsHard()
        {
            var low = IntoTheFlat(2.5, 0, out var a);
            double shock = a.R.LandingShock;
            var high = IntoTheFlat(8, 0, out var b);
            var off = IntoTheFlat(2.5, 90, out var c);
            Say($"from {f(low.Top)} m over the lip: {low}, shock {f(shock)}");
            Say($"from {f(high.Top)} m over it: {high}, {b.Why}");
            Say($"the low one 90 deg round: {off}, {c.Why}");
            Assert.That(low.Under, Is.GreaterThan(6), "in the flat");
            Assert.That(a.Falls, Is.EqualTo(0), "it hurts and he rides away");
            Assert.That(shock, Is.GreaterThan(0.9));
            Assert.That(b.Falls, Is.EqualTo(1), "from high over the lip he goes down");
            Assert.That(c.Falls, Is.EqualTo(1), "and off line he does from any height");
        }

        // ---- runs of hits

        [Test]
        public void ARunOfHitsWithNoDragNeverGainsEnergy([Values(0, 18)] double pitch)
        {
            var run = new PipeRun("drag=0,length=2000", pitch).Put(20, 0, Up, 15);
            var r = run.R;
            double e0 = run.Energy, most = double.NegativeInfinity;
            int hits = 0;
            bool air = false;
            run.Ride(30, null, () =>
            {
                if (!r.OnGround && !air) hits++;
                air = !r.OnGround;
                most = Math.Max(most, run.Energy - e0);
                return r.Crashed > 0 || (r.OnGround && !r.InPipe);
            });
            Say($"pitch {pitch}: {hits} hits, {f(run.R.Pipe.S, 0)} m down, gained at most {f(most, 3)} of {f(15 * 15 / 2.0, 0)} J/kg, ends {f(run.Energy - e0, 1)}; falls {run.Falls} {run.Why}");
            Assert.That(hits, Is.GreaterThanOrEqualTo(pitch == 0 ? 3 : 1), "down the pitch an unsteered board lets the fall line have it");
            Assert.That(most, Is.LessThan(15 * 15 / 2.0 * 0.01));
        }

        /// <summary>the superpipe record, 7.3 m over the lip (Guseli, Laax, 2021): nobody passes it on speed alone</summary>
        const double Record = 7.3;

        /// <summary>
        /// Drew's run: one line carried wall to wall (<see cref="PipePilot"/>), with no pump and no jump, entered at `speed`, or
        /// at 0 rolled in from 40 m above as -pipeTest starts it.
        /// </summary>
        [TestCase(80, 15)]
        [TestCase(75, 15)]
        [TestCase(70, 15)]
        [TestCase(80, 0)]
        [TestCase(75, 0)]
        public void ALinkedRunOfHitsDownThePipe(double line, double speed)
        {
            var run = new PipeRun();
            var r = run.R;
            if (speed > 0) run.Put(2, 0, line * D, speed);
            else
            {
                r.Reset(0, PipeRun.Start - 40, 0);
                run.Ride(20, new Input { Tuck = true, TuckDepth = 1 }, () => r.InPipe);
                Say($"rolls in at {f(run.True, 1)} m/s");
            }
            var pilot = new PipePilot(line);
            int hits = 0, clean = 0;
            double t = 0, high = 0, highest = 0, fastest = 0;
            bool air = false;
            string tops = "";
            r.Landed += l => { if (l.Quality == LandingQuality.Clean) clean++; };
            var input = new Input();
            while (t < 60)
            {
                input.Steer = pilot.Steer(r);
                run.Ride(DT, input);
                t += DT;
                if (r.Crashed > 0) break;
                if (r.OnGround)
                {
                    if (air)
                    {
                        tops += $" {f(high, 1)}";
                        highest = Math.Max(highest, high); high = 0;
                    }
                    air = false;
                    if (!r.InPipe) break;
                    fastest = Math.Max(fastest, run.True);
                    continue;
                }
                if (r.Pipe.Air == null) break; // out past the end
                if (!air) hits++;
                air = true;
                run.Pipe.Section(r.X, r.Y, r.Z, out _, out _, out double h);
                high = Math.Max(high, h - run.Pipe.Spec.Wall);
            }
            run.Pipe.Section(r.X, r.Y, r.Z, out double s, out _, out _);
            Say($"a line of {line} deg: {hits} hits, {clean} clean, in {f(t, 1)} s and {f(s, 0)} m; over the lip by{tops} m; fastest {f(fastest, 1)} m/s; falls {run.Falls} {run.Why}");
            Assert.That(run.Falls, Is.EqualTo(0), "rode it out");
            Assert.That(hits, Is.GreaterThanOrEqualTo(5));
            Assert.That(clean, Is.GreaterThanOrEqualTo(hits - 1), "all but one that may still be up past the end");
            Assert.That(s, Is.GreaterThan(140), "to the bottom");
            Assert.That(highest, Is.InRange(1, Record), "believable");
        }

        [Test]
        public void RollingInOffTheMiddleIsNoKicker([Values(-5, -3.5, 3.5, 5)] double off)
        {
            var run = new PipeRun();
            var r = run.R;
            r.Reset(off, PipeRun.Start - 40, 0);
            double air = 0, before = 0;
            run.Ride(20, new Input { Tuck = true, TuckDepth = 1 }, () =>
            {
                if (r.OnGround && !r.InPipe) before = r.Speed;
                air = Math.Max(air, r.OnGround ? 0 : r.AirTime);
                return r.InPipe;
            });
            Say($"{off} m off the middle: in at {f(r.Speed, 1)} m/s after {f(before, 1)}, {f(air)} s in the air");
            Assert.That(r.InPipe && run.Falls == 0);
            Assert.That(air, Is.LessThan(0.15), "rolls in on the snow");
            Assert.That(r.Speed, Is.GreaterThan(before - 1), "with his speed");
        }

        [Test]
        public void TheSnowsFrictionGrowsWithTheWeightPastTheHills()
        {
            double Lost(string knobs, double u, double across)
            {
                var run = new PipeRun(knobs, 0).Put(20, u, Up, across);
                double e0 = run.Energy, d = 0;
                run.Ride(0.1, null, () => { d += run.True * DT; return false; });
                return (e0 - run.Energy) / d;
            }
            var pipe = new PipeRun().Pipe;
            double curve = pipe.Spec.Flat / 2 + 1;
            double flat = Lost("", -1.5, 10) - Lost("mu=0", -1.5, 10);
            double wall = Lost("", curve, 10) - Lost("mu=0", curve, 10);
            double weight = Math.Cos(pipe.At(curve + 0.5).Wall) + pipe.At(curve + 0.5).Curve * 100 / Tuning.G;
            Say($"past the hill's own drag: {f(flat, 4)} m/s2 on the flat, {f(wall, 3)} in the curve at {f(weight, 1)} g");
            Assert.That(flat, Is.EqualTo(0).Within(1e-3), "the flat rides as the hill beside it");
            Assert.That(wall, Is.EqualTo(0.05 * Tuning.G * (weight - 1)).Within(0.15), "the base's share of the weight past 1 g");
        }

        [Test]
        public void AReplayedAirIsPosedOnTheWallAndPutBack()
        {
            var run = UnderTheLip(new PipeRun(), 60, 9);
            var r = run.R;
            var tape = new Replay();
            r.OnStep += () => tape.step(r, false);
            run.Ride(2, null, () => r.AirTime > 0.6);
            double at = tape.t;
            Assert.That(r.Pipe.Air, Is.Not.Null);
            double n0 = r.Normal[0], n2 = r.Normal[2];
            run.Ride(3, null, () => r.OnGround && Math.Abs(run.Wall) < 1);
            Assert.That(r.InPipe && r.Pipe.Air == null, "on the flat");
            double u = r.Pipe.U;
            tape.overlay(r, tape.at(at), run.Ground);
            Assert.That(r.Pipe.Air, Is.Not.Null, "in the air in the replay");
            Assert.That((r.Normal[0], r.Normal[2]), Is.EqualTo((n0, n2)).Using<(double, double)>((p, q) =>
                Math.Abs(p.Item1 - q.Item1) + Math.Abs(p.Item2 - q.Item2) < 0.05), "square to the wall");
            tape.restore(r);
            Assert.That(r.InPipe && r.Pipe.Air == null && r.Pipe.U == u, "and the live ride goes on where it was");
        }

        // ---- leaving the state

        [Test]
        public void PastTheEndTheOrdinaryAirTakesOverAsHeWas()
        {
            var run = new PipeRun().Put(145, new PipeRun().Pipe.LipU - 1, 45 * D, 12);
            var r = run.R;
            double most = 0, vx = 0, vy = 0, vz = 0;
            bool pipe = false, after = false;
            run.Ride(6, null, () =>
            {
                if (r.OnGround) { vx = vy = vz = 0; return after; }
                if (vz != 0) most = Math.Max(most, Geom2D.Length(r.Vx - vx, r.Vy - vy, r.Vz - vz));
                (vx, vy, vz) = (r.Vx, r.Vy, r.Vz);
                if (r.Pipe.Air != null) pipe = true; else after = pipe;
                return false;
            });
            Say($"the most the velocity changed in a step of the air: {f(most, 3)} m/s");
            Assert.That(pipe && after, "in the pipe's air, then the hill's");
            Assert.That(most, Is.LessThan(0.2));
            Assert.That(r.OnGround && double.IsFinite(r.X + r.Z + r.Heading));
        }

        [Test]
        public void ATeleportOrAResetInTheAirLeavesThePipesAir()
        {
            var run = UnderTheLip(new PipeRun(), 60, 9);
            run.Ride(2, null, () => run.R.AirTime > 0.3);
            Assert.That(run.R.Pipe.Air, Is.Not.Null);
            run.R.X += 60;
            run.Ride(DT);
            Assert.That(run.R.Pipe.Air, Is.Null, "moved from outside");
            UnderTheLip(run, 60, 9).Ride(2, null, () => run.R.AirTime > 0.3);
            Assert.That(run.R.Pipe.Air, Is.Not.Null);
            run.R.Reset(60, 0, 0);
            Assert.That(run.R.Pipe.Air, Is.Null, "reset");
        }

        // ---- a crashed body

        [Test]
        public void ABodyUpAWallSlidesByTrueGravity()
        {
            var run = new PipeRun("", 0).Put(20, 0, Up, 11);
            var r = run.R;
            run.Ride(2, null, () => run.Wall > 45);
            r.Crash(1.3);
            run.Ride(DT);
            double e0 = run.Energy, most = 0, top = 0, off = 0, bottom = 0;
            run.Ride(6, null, () =>
            {
                run.Pipe.Section(r.X, r.Y, r.Z, out _, out double across, out double height);
                most = Math.Max(most, run.Energy - e0); top = Math.Max(top, height);
                if (!r.CrashAir) off = Math.Max(off, Math.Abs(height - run.Pipe.Under(across, out _).Height));
                bottom = height;
                return r.Crashed <= 0;
            });
            Say($"energy gained at most {f(most, 3)} J/kg, up to {f(top)} m, up again {f(bottom)} m up at {f(run.True)} m/s after {f(r.CrashT, 1)} s");
            Assert.That(most, Is.LessThan(0.5), "a slide only loses");
            Assert.That(off, Is.LessThan(0.02), "on the snow all the way");
            Assert.That(r.Crashed, Is.LessThanOrEqualTo(0), "up again");
            Assert.That(run.True, Is.LessThan(Tuning.CrashUpSpeed + 0.5), "and not while still sliding fast");
        }

        [Test]
        public void ACrashInTheAirFallsBackToThePipesSnow()
        {
            var run = UnderTheLip(new PipeRun("", 0), 90, 9);
            var r = run.R;
            run.Ride(2, null, () => r.AirTime > 0.5);
            Assert.That(r.Pipe.Air, Is.Not.Null);
            r.Crash(1.3);
            run.Ride(DT);
            double e0 = run.Energy, z = r.Z, most = 0, jump = 0;
            run.Ride(8, null, () =>
            {
                most = Math.Max(most, run.Energy - e0); jump = Math.Max(jump, Math.Abs(r.Z - z)); z = r.Z;
                return r.Crashed <= 0;
            });
            Say($"energy gained at most {f(most, 2)} J/kg, at most {f(jump, 3)} m of height in a step; up again at {f(run.True)} m/s");
            Assert.That(jump, Is.LessThan(0.2), "falls, never snaps to the snow");
            Assert.That(most, Is.LessThan(1.5));
            Assert.That(r.Crashed, Is.LessThanOrEqualTo(0));
        }

        [Test]
        public void ABodyOverTheLipComesDownOnTheDeck()
        {
            var run = UnderTheLip(new PipeRun("", 0), 90, 12, 2);
            var r = run.R;
            r.Crash(1.3, 0);
            bool air = false;
            run.Ride(6, null, () => { air |= r.CrashAir; return air && !r.CrashAir; });
            run.Pipe.Section(r.X, r.Y, r.Z, out _, out double across, out double height);
            Say($"down {f(across - run.Pipe.HalfWidth)} m outside the lip, {f(height - run.Pipe.Spec.Wall)} m over it");
            Assert.That(air);
            Assert.That(across, Is.GreaterThan(run.Pipe.HalfWidth));
            Assert.That(height, Is.EqualTo(run.Pipe.Spec.Wall).Within(0.05));
        }

        [Test]
        public void TheAirsKnobsGoOverTheSuperpipe()
        {
            var s = PipeSpec.Parse("aim=30,drop=1,pop=0.2,land=1,hard=1,mu=0.1");
            Assert.That((s.Aim, s.Drop, s.Pop, s.Land, s.Hard, s.Mu, s.Wall), Is.EqualTo((30.0, 1.0, 0.2, 1.0, 1.0, 0.1, 6.7)));
        }
    }
}
