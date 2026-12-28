using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Pumping the snow's shape for speed (<see cref="Pump"/>): what rollers and a side hit are worth with no pump, his own and a
    /// timed squat, what gives nothing, and his legs as he does it. Every test prints what it measured.
    /// </summary>
    public class PumpTests
    {
        const double Hill = 7, Top = 10;
        static readonly Input Idle = new Input();

        static void Say(string text) => TestContext.WriteLine(text);

        static Func<Rider, bool> Timed()
        {
            var pilot = new PumpPilot();
            return r => pilot.Squat(r, DT);
        }

        /// <summary>the squat at just the wrong moments: up over the top and down in the dip</summary>
        static Func<Rider, bool> Backwards()
        {
            var timed = Timed();
            return r => !timed(r);
        }

        /// <summary>five rollers from y 10 down a hill, as a hill that has them in its map or as built snow</summary>
        static ParkPlane Rollers(bool built = false, double height = 1, double hill = Hill)
        {
            var rollers = new RollerShape(0, Top, 0, height: height);
            var plain = ParkPlane.Falling(hill);
            if (built)
            {
                plain.Edits = new TerrainEdits();
                plain.Edits.Add(rollers);
                return plain;
            }
            return new ParkPlane((x, y) => plain.groundHeight(x, y) + rollers.Offset(x, y, out _, out _),
                (x, y) => { rollers.Offset(x, y, out double gx, out double gy); return (gx, gy - Math.Tan(hill * D)); });
        }

        static Rider On(IGround g, PumpTune tune, double speed = 8, double heading = 0, double x = 0)
        {
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0, PumpTune = tune };
            r.Surface.Groomed = 1;
            r.Reset(x, 0, heading);
            r.Z = g.groundHeight(x, 0);
            r.Vx = Math.Sin(heading) * speed; r.Vy = Math.Cos(heading) * speed; r.Speed = speed;
            var n = g.groundNormal(x, 0);
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            return r;
        }

        /// <summary>his speed over the map once he is past y `to`</summary>
        static double Past(Rider r, double to = Top + 5 * 14 + 5, Func<Rider, bool> squat = null, Action each = null)
        {
            var input = new Input();
            for (int i = 0; i < 60 * 120 && r.Y < to; i++)
            {
                input.Squat = squat?.Invoke(r) ?? false;
                r.Update(DT, input);
                Assert.That(double.IsFinite(r.Vx + r.Vy + r.Vz + r.Legs.Hips), "no NaN");
                each?.Invoke();
            }
            Assert.That(r.Y >= to && r.Crashed <= 0, Is.True, "he got there");
            return r.Speed;
        }

        [Test]
        public void RollersComeOutEvenWithNoPumpFasterWithHisOwnAndMoreWhenTimed([Values] bool built, [Values(8, 12)] double speed)
        {
            double plain = Past(On(ParkPlane.Falling(Hill), PumpTune.Off, speed));
            double none = Past(On(Rollers(built), PumpTune.Off, speed)), own = Past(On(Rollers(built), PumpTune.Real, speed));
            double timed = Past(On(Rollers(built), PumpTune.Real, speed), squat: Timed());
            double sameHands = Past(On(Rollers(built), PumpTune.Off, speed), squat: Timed());
            double wrong = Past(On(Rollers(built), PumpTune.Real, speed), squat: Backwards());
            double wrongHands = Past(On(Rollers(built), PumpTune.Off, speed), squat: Backwards());
            Say($"{speed} m/s onto five 1 m rollers, {(built ? "built" : "natural")}: "
                + $"the bare hill {f(plain)}, no pump {f(none)}, his own {f(own)}, "
                + $"timed {f(timed)} (the squat alone {f(sameHands)}), backwards {f(wrong)} (the squat alone {f(wrongHands)})");
            Assert.That(none, Is.EqualTo(plain).Within(0.3), "about even");
            Assert.That(own - none, Is.InRange(0.08, 0.5), "his own: a little");
            Assert.That(timed, Is.GreaterThan(own + 0.05), "timed: more");
            Assert.That(timed - sameHands, Is.InRange(0.15, 1), "and it is the pump, not the squat's thinner air");
            Assert.That(wrong, Is.LessThan(wrongHands), "backwards costs");
        }

        [Test]
        public void HoldingTheSquatEarnsNothing()
        {
            double with = Past(On(Rollers(), PumpTune.Real), squat: _ => true);
            double without = Past(On(Rollers(), PumpTune.Off), squat: _ => true);
            Say($"squat held over them: {f(with, 3)} with the pump on, {f(without, 3)} off");
            Assert.That(with, Is.EqualTo(without).Within(0.03));
        }

        [Test]
        public void ANaturalSideHitPaysToo()
        {
            // a bank beside the run, with no built snow, taken at 45 degrees and come back down off
            const double from = 5, wide = 12, high = 1.2, k = 2 * Math.PI / wide;
            double fall = Math.Tan(Hill * D);
            bool On1(double x) => x > from && x < from + wide;
            var g = new ParkPlane((x, y) => -fall * y + (On1(x) ? high * (1 - Math.Cos(k * (x - from))) / 2 : 0),
                (x, y) => (On1(x) ? high * k * Math.Sin(k * (x - from)) / 2 : 0, -fall));
            double After(PumpTune tune)
            {
                var r = On(g, tune, 9, 45 * D);
                for (int i = 0; i < 1200 && r.X < from + wide + 2; i++) r.Update(DT, Idle);
                Assert.That(r.X, Is.GreaterThan(from + wide), "over it");
                return r.Speed;
            }
            double none = After(PumpTune.Off), own = After(PumpTune.Real);
            Say($"one side hit at 9 m/s: {f(none, 3)} with no pump, {f(own, 3)} with his own");
            Assert.That(own, Is.GreaterThan(none + 0.01));
        }

        static ParkPlane Curve(double radius) => new ParkPlane((x, y) => -y * y / (2 * radius), (x, y) => (0, -y / radius));

        static readonly TestCaseData[] NoShape =
        {
            new TestCaseData(ParkPlane.Falling(0)).SetName("the flat"),
            new TestCaseData(ParkPlane.Falling(12)).SetName("an even slope"),
            new TestCaseData(Curve(100)).SetName("a long gentle roll of the hill"),
        };

        /// <summary>squats through every gate (a held jump, a brake) and S-turns: to the last bit the ride with no pump</summary>
        [TestCaseSource(nameof(NoShape))]
        public void NoShapeNoSpeed(IGround g)
        {
            (double, double, double, double) Ride(PumpTune tune)
            {
                var r = On(g, tune, 6);
                var input = new Input();
                double hips = 0;
                for (int i = 0; i < 20 * 120; i++)
                {
                    input.Squat = i / 40 % 2 == 0;
                    input.JumpHeld = i / 100 % 3 == 1;
                    input.Steer = 0.5 * Math.Sign(Math.Sin(i * DT * 2));
                    input.Brake = i / 120 % 6 == 5;
                    r.Update(DT, input);
                    hips = Math.Max(hips, Math.Abs(r.Legs.Hips));
                }
                Assert.That(hips, Is.EqualTo(0), "his legs stay where they are");
                return (r.X, r.Y, r.Vx, r.Vy);
            }
            Assert.That(Ride(PumpTune.Real), Is.EqualTo(Ride(PumpTune.Off)));
        }

        [Test]
        public void RoughSnowIsNotAPumpTrack([Values(8, 14)] double speed)
        {
            // 5 cm of noise at every metre, smooth between, as a lidar map has it
            double At(int i, int j) => 0.05 * Math.Sin(i * 127.1 + j * 311.7 + 40 * Math.Sin(i * 3.7 + j * 1.3));
            double Rough(double x, double y)
            {
                int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
                double u = Geom2D.SmoothStep(x - i, 0, 1), v = Geom2D.SmoothStep(y - j, 0, 1);
                double near = At(i, j) + (At(i + 1, j) - At(i, j)) * u, far = At(i, j + 1) + (At(i + 1, j + 1) - At(i, j + 1)) * u;
                return near + (far - near) * v - Math.Tan(Hill * D) * y;
            }
            var g = FnGround.Central(Rough, 0.05);
            double none = Past(On(g, PumpTune.Off, speed), 200), own = Past(On(g, PumpTune.Real, speed), 200);
            Say($"200 m of 5 cm noise at {speed} m/s: {f(none, 3)} with no pump, {f(own, 3)} with his own");
            Assert.That(own, Is.EqualTo(none).Within(0.08));
        }

        [Test]
        public void HeFoldsOverTheTopsAndStandsInTheDips()
        {
            var r = On(Rollers(), PumpTune.Real, 10);
            double low = 0, high = -1, lowAt = 0, highAt = 0;
            Past(r, each: () =>
            {
                double s = r.Y - Top;
                if (s < 14 || s > 56) return;
                if (r.Legs.Hips < low) { low = r.Legs.Hips; lowAt = s % 14; }
                if (r.Legs.Hips > high) { high = r.Legs.Hips; highAt = s % 14; }
            });
            Say($"hips {f(low)} m at {f(lowAt, 1)} m of a 14 m roller, {f(high)} m at {f(highAt, 1)} m");
            Assert.That(high - low, Is.GreaterThan(0.2), "enough to see");
            Assert.That(lowAt, Is.InRange(5, 12), "lowest over the top and just past it");
            Assert.That(highAt < 5 || highAt > 12, Is.True, "longest through the dip");
        }

        [Test]
        public void ArcadeAndARiderNobodySetsNeverPump()
        {
            double none = Past(On(Rollers(), PumpTune.Off));
            Assert.That(Past(On(Rollers(), PumpTune.Unset)), Is.EqualTo(none), "as every test and trace that sets nothing");
            var arcade = On(Rollers(), PumpTune.Real);
            arcade.JumpMode = JumpMode.Arcade;
            var off = On(Rollers(), PumpTune.Off);
            off.JumpMode = JumpMode.Arcade;
            Assert.That(Past(arcade), Is.EqualTo(Past(off)));
        }

        [Test]
        public void AHeldJumpKeepsHisLegsForItsPop()
        {
            double Speed(PumpTune tune)
            {
                var r = On(Rollers(), tune);
                var input = new Input { JumpHeld = true };
                for (int i = 0; i < 600; i++) r.Update(DT, input);
                Assert.That(r.Legs.Hips, Is.EqualTo(0));
                return r.Speed;
            }
            Assert.That(Speed(PumpTune.Real), Is.EqualTo(Speed(PumpTune.Off)));
        }

        [Test]
        public void ACrawlHasNoPumpAndASillyKnobTimedWrongStopsHimAtMost()
        {
            var slow = On(Rollers(hill: 0, height: 0.3), PumpTune.Real, 1.5);
            for (int i = 0; i < 600; i++) { slow.Update(DT, Idle); Assert.That(slow.Legs.At, Is.EqualTo(0)); }
            var r = On(Rollers(), PumpTune.Parse("strength=1000", JumpMode.Real), 8);
            var wrong = Backwards();
            var input = new Input();
            double least = 1;
            for (int i = 0; i < 1200; i++)
            {
                input.Squat = wrong(r);
                r.Update(DT, input);
                Assert.That(double.IsFinite(r.Vy));
                least = Math.Min(least, r.Vy);
            }
            Assert.That(least, Is.GreaterThan(-0.05), "never thrown back up the hill");
        }

        [Test]
        public void AMissingTileAheadIsNoShape()
        {
            var g = new ParkPlane((x, y) => y > 20 ? double.NaN : -0.1 * y, (x, y) => (0, -0.1));
            double Ride(PumpTune tune) => Past(On(g, tune), 19);
            Assert.That(Ride(PumpTune.Real), Is.EqualTo(Ride(PumpTune.Off)));
        }

        [Test]
        public void HisLegsRestOffTheSnowAndAfterAReset()
        {
            Rider Folded()
            {
                var r = On(Rollers(), PumpTune.Real, 10);
                Past(r, Top + 9);
                Assert.That(r.Legs.Hips, Is.LessThan(-0.1), "folded over the first");
                return r;
            }
            var reset = Folded();
            reset.Reset(0, 0, 0);
            Assert.That((reset.Legs.At, reset.Legs.Hips), Is.EqualTo((0.0, 0.0)));
            var fell = Folded();
            double was = fell.Legs.Hips;
            fell.Crash(2);
            fell.Update(DT, Idle);
            Assert.That(fell.Legs.Hips, Is.InRange(was, was * 0.8), "eased, not snapped");
            for (int i = 0; i < 120; i++) fell.Update(DT, Idle);
            Assert.That(fell.Legs.Hips, Is.EqualTo(0).Within(0.01));
        }

        [Test]
        public void HeDoesNotFoldAtAKickersLip([Values] JumpSize size)
        {
            const double hill = 14;
            var j = JumpLine.At(ParkPlane.Falling(hill), 0, 0, 0, size, out _);
            var g = ParkPlane.Falling(hill);
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            var r = On(g, PumpTune.Real, j.FlowSpeed);
            double at = double.NaN;
            for (int i = 0; i < 2000 && r.OnGround; i++) { at = r.Legs.At; r.Update(DT, Idle); }
            Say($"{size}: legs {f(at)} at the lip, s {f(r.Y)} of {f(j.LipS)}");
            Assert.That(r.Y, Is.GreaterThan(j.LipS - 0.5), "off the lip");
            Assert.That(at, Is.GreaterThan(0), "long, not folded");
        }

        [Test]
        public void AReplayAndAMenuTakeKeepHisLegs()
        {
            var r = On(Rollers(), PumpTune.Real, 10);
            Past(r, Top + 9);
            double hips = r.Legs.Hips;
            var replay = new Replay();
            for (int i = 0; i < 2; i++) { var s = ReplaySample.of(r, false, i * 0.05); replay.samples.Add(s); }
            var shown = On(Rollers(), PumpTune.Real);
            replay.overlay(shown, replay.at(0.02), shown.Pack);
            Assert.That(shown.Legs.Hips, Is.EqualTo(hips).Within(1e-12));
            replay.restore(shown);
            Assert.That(shown.Legs.Hips, Is.EqualTo(0));
            var take = AttractTake.parse(AttractTake.Of(replay, 0, 1, "synth", "board", "regular", "").ToJson());
            Assert.That(take.replay.samples[0].ph, Is.EqualTo(hips).Within(1e-4));
            foreach (var s in replay.samples) s.ph = 0;
            string old = AttractTake.Of(replay, 0, 1, "synth", "board", "regular", "").ToJson();
            Assert.That(old, Does.Not.Contain("\"ph\""), "a take with no pump is written as it always was");
            Assert.That(AttractTake.parse(old).replay.samples[0].ph, Is.EqualTo(0));
        }

        [Test]
        public void TheKnobsGoOverRealistics()
        {
            var twice = PumpTune.Parse("strength=2", JumpMode.Real);
            Assert.That((twice.Auto, twice.Timed, twice.Pipe), Is.EqualTo((2 * PumpTune.Real.Auto, 2 * PumpTune.Real.Timed, 2.0)));
            var some = PumpTune.Parse("auto=0, pipe=0.5", JumpMode.Real);
            Assert.That((some.Auto, some.Timed, some.Pipe), Is.EqualTo((0.0, PumpTune.Real.Timed, 0.5)));
            Assert.That(PumpTune.Parse(null, JumpMode.Real).ToString(), Is.EqualTo(PumpTune.Real.ToString()));
            Assert.That(PumpTune.Parse("Off", JumpMode.Real), Is.SameAs(PumpTune.Off));
            Assert.That(PumpTune.Parse("auto=0.2", JumpMode.Arcade), Is.SameAs(PumpTune.Off));
            foreach (string bad in new[] { "hard", "auto=-1", "auto=NaN", "leg=1" })
                Assert.Throws<FormatException>(() => PumpTune.Parse(bad, JumpMode.Real), bad);
        }
    }
}
