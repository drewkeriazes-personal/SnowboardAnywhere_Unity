using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Pumping a halfpipe with the squat: what a stand-up is worth where, what a mistimed one costs, and a run of hits with it.
    /// Every test prints what it measured.
    /// </summary>
    public class PipePumpTests
    {
        const double Up = 90 * D;
        /// <summary>the superpipe record over the lip (m), as in <see cref="PipeAirTests"/></summary>
        const double Record = 7.3;

        static void Say(string text) => TestContext.WriteLine(text);

        static bool OnFlat(PipeRun run) => Math.Abs(run.R.Pipe.U) < run.Pipe.Spec.Flat / 2 - 0.3;

        /// <summary>
        /// Straight across the flat at `speed` and up the wall to 60 deg on a level pipe with no drag, squatted from the start
        /// (`down`) or not, then while `squat` says: the energy he gained (J/kg), and the work his legs did by the curve's push.
        /// </summary>
        static (double gained, double work) Cross(bool down, Func<PipeRun, bool> squat, string knobs = "", JumpMode mode = JumpMode.Real,
            bool jump = false, double speed = 13)
        {
            var run = new PipeRun("drag=0," + knobs, 0, mode).Put(20, -1.6, Up, speed);
            var r = run.R;
            r.Squat = down ? 1 : 0;
            double e0 = run.Energy, work = 0;
            var input = new Input { JumpHeld = jump, Squat = squat(run) };
            double push = 0, was = r.Squat;
            run.Ride(2, input, () =>
            {
                work += push * run.Pipe.Spec.Pump * (was - r.Squat);
                was = r.Squat; push = run.Pipe.At(r.Pipe.U).Curve * run.Across * run.Across;
                Assert.That(double.IsFinite(run.Energy), "no NaN");
                input.Squat = squat(run);
                return run.Wall > 60 || run.Across <= 0;
            });
            return (run.Energy - e0, work);
        }

        [Test]
        public void StandingUpAsTheWallStartsEarnsAndAnyOtherTimeDoesNot()
        {
            double none = Cross(false, _ => false).gained;
            var timed = Cross(true, OnFlat);
            double early = Cross(true, _ => false).gained, held = Cross(true, _ => true).gained;
            double late = Cross(true, run => run.Wall < 35).gained;
            var wrong = Cross(false, run => run.Wall > 5);
            Say($"energy at 60 deg of wall over no squat's, J/kg: stood up as the wall starts {f(timed.gained - none)} (the legs' work {f(timed.work)}), "
                + $"at 35 deg {f(late - none)}, on the flat {f(early - none)}, held {f(held - none)}, down into it on the wall {f(wrong.gained - none)}");
            Assert.That(timed.gained - none, Is.GreaterThan(2.5));
            Assert.That(timed.gained - none, Is.EqualTo(timed.work).Within(timed.work * 0.05), "no more than his legs put in");
            Assert.That(late - none, Is.GreaterThan(0).And.LessThan(timed.gained - none), "late is worth less");
            Assert.That(early, Is.EqualTo(none).Within(0.05), "stood up before the wall: nothing");
            Assert.That(held, Is.EqualTo(none).Within(0.05), "never stood up: nothing");
            Assert.That(wrong.gained - none, Is.InRange(-6, -2), "down into the squat in the curve costs a little");
        }

        [Test]
        public void AHeldJumpKeepsHisLegsBentAndArcadeNeverPumps()
        {
            Assert.That(Cross(true, OnFlat, jump: true).gained, Is.EqualTo(Cross(true, OnFlat, "pump=0", jump: true).gained),
                "a held jump's stand-up is its pop");
            Assert.That(Cross(true, OnFlat, "", JumpMode.Arcade).gained, Is.EqualTo(Cross(true, OnFlat, "pump=0", JumpMode.Arcade).gained));
        }

        [Test]
        public void SquattingStraightDownTheFlatEarnsNothing()
        {
            double Speed(string knobs)
            {
                var run = new PipeRun(knobs).Put(2, 0, 0, 8);
                var input = new Input();
                int n = 0;
                run.Ride(5, input, () => { input.Squat = n++ / 40 % 2 == 0; return false; });
                Assert.That(run.R.InPipe);
                return run.True;
            }
            Assert.That(Speed(""), Is.EqualTo(Speed("pump=0")));
        }

        [Test]
        public void TheCostCanStopHimButNeverThrowsHimBack([Values(4, 13)] double speed)
        {
            double gained = Cross(false, run => run.Wall > 1, "pump=1000", speed: speed).gained;
            Say($"{speed} m/s into a squat with a silly knob: {f(gained)} of {f(speed * speed / 2)} J/kg");
            Assert.That(gained, Is.LessThan(0.5));
        }

        /// <summary>a line carried wall to wall from 15 m/s, how high each air goes (m), squatting on the flat and high on the way down</summary>
        static List<double> Hits(double line, bool pump, PumpTune tune = null)
        {
            var run = new PipeRun().Put(2, 0, line * D, 15);
            var r = run.R;
            r.PumpTune = tune ?? PumpTune.Unset;
            var pilot = new PipePilot(line);
            var input = new Input();
            var tops = new List<double>();
            double high = 0;
            run.Ride(60, input, () =>
            {
                if (r.Pipe.Air != null)
                {
                    run.Pipe.Section(r.X, r.Y, r.Z, out _, out _, out double height);
                    high = Math.Max(high, height - run.Pipe.Spec.Wall);
                }
                else if (high > 0) { tops.Add(high); high = 0; }
                input.Steer = pilot.Steer(r);
                input.Squat = pump && r.InPipe && (OnFlat(run) || Math.Abs(run.Wall) > 50 && run.Across * r.Pipe.U < 0);
                // any more steer with the squat is a hard carve
                if (input.Squat) input.Steer = Math.Clamp(input.Steer, -Tuning.HardSteer, Tuning.HardSteer);
                return r.Crashed > 0 || !r.InPipe && r.Pipe.Air == null;
            });
            Say($"{line} deg, {(pump ? "pumped" : "no pump")}, his own {r.PumpTune.Auto} m: "
                + $"{string.Join(" ", tops.Select(t => f(t, 1)))} m; falls {run.Falls} {run.Why}");
            Assert.That(run.Falls, Is.EqualTo(0));
            Assert.That(tops, Has.Count.GreaterThanOrEqualTo(4));
            return tops;
        }

        [Test]
        public void ARunOfWellTimedPumpsGoesHigherAndStaysUnderTheRecord([Values(75, 80)] double line)
        {
            var with = Hits(line, true);
            var without = Hits(line, false);
            Assert.That(with.Average(), Is.GreaterThan(without.Average() + 0.3));
            Assert.That(with.Max(), Is.LessThan(Record), "believable");
        }

        [Test]
        public void HisOwnPumpGoesALittleHigherAndTimedStillStaysUnderTheRecord([Values(75, 80)] double line)
        {
            double none = Hits(line, false).Average(), own = Hits(line, false, PumpTune.Real).Average();
            var both = Hits(line, true, PumpTune.Real);
            Say($"{line} deg: {f(none)} m with no pump, {f(own)} with his own, {f(both.Average())} timed too");
            Assert.That(own, Is.GreaterThan(none + 0.05));
            Assert.That(both.Average(), Is.GreaterThan(own));
            Assert.That(both.Max(), Is.LessThan(Record), "believable");
        }

        [Test]
        public void PumpOffIsTheSquatsPumpOffToo()
        {
            var run = new PipeRun().Put(20, -1.6, Up, 13);
            var bare = new PipeRun("pump=0").Put(20, -1.6, Up, 13);
            run.R.PumpTune = bare.R.PumpTune = PumpTune.Off;
            run.R.Squat = bare.R.Squat = 1;
            run.Ride(1);
            bare.Ride(1);
            Assert.That((run.R.X, run.R.Z, run.True), Is.EqualTo((bare.R.X, bare.R.Z, bare.True)));
            Assert.That(run.R.Legs.Hips, Is.EqualTo(0));
        }

        [Test]
        public void HisLegsStandIntoTheWall()
        {
            var run = new PipeRun().Put(2, 0, 75 * D, 15);
            var r = run.R;
            r.PumpTune = PumpTune.Real;
            var pilot = new PipePilot(75);
            var input = new Input();
            var moved = new List<double>();
            double low = double.NaN, high = double.NegativeInfinity;
            run.Ride(60, input, () =>
            {
                input.Steer = pilot.Steer(r);
                if (r.InPipe && OnFlat(run)) { low = double.IsNaN(low) ? r.Legs.Hips : Math.Min(low, r.Legs.Hips); high = double.NegativeInfinity; }
                else if (r.InPipe && run.Across * r.Pipe.U > 0) high = Math.Max(high, r.Legs.Hips);
                else if (r.Pipe.Air != null && !double.IsNaN(low)) { moved.Add(high - low); low = double.NaN; }
                return r.Crashed > 0 || !r.InPipe && r.Pipe.Air == null;
            });
            Say($"his hips rise into each wall: {string.Join(" ", moved.Select(m => f(m)))} m");
            Assert.That(moved, Has.Count.GreaterThanOrEqualTo(4));
            Assert.That(moved.Skip(1), Has.All.GreaterThan(0.1), "after the first wall, where he starts already on the flat");
        }

        [Test]
        public void TheKnobsGoOverTheSuperpipe()
        {
            var s = PipeSpec.Parse("pump=0.3,roll=4");
            Assert.That((s.Pump, s.Roll, s.Mu), Is.EqualTo((0.3, 4.0, 0.05)));
        }
    }
}
