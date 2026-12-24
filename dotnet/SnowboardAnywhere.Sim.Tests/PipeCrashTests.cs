using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.PipeAirTests;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Down in the halfpipe: the body's slide and fall, and getting up or off the board there. Every test prints what it measured.
    /// </summary>
    public class PipeCrashTests
    {
        const double Up = 90 * D;

        static void Say(string text) => TestContext.WriteLine(text);

        [Test]
        public void ABodyUpAWallSlidesByTrueGravityAllTheWayDown([Values(0, 3, 6, 9)] double up, [Values(0.5, 2, 4)] double under)
        {
            var run = UnderTheLip(new PipeRun("", 0), 90, Math.Max(up, 0.001), under);
            var r = run.R;
            double e0 = run.Energy, most = 0, off = 0, across = 0, height = 0;
            r.Crash(1.3, 0);
            run.Ride(8, null, () =>
            {
                run.Pipe.Section(r.X, r.Y, r.Z, out _, out across, out height);
                most = Math.Max(most, run.Energy - e0);
                if (!r.CrashAir && Math.Abs(across) < run.Pipe.HalfWidth)
                    off = Math.Max(off, Math.Abs(height - run.Pipe.Under(across, out _).Height));
                return r.Crashed <= 0;
            });
            bool deck = Math.Abs(across) >= run.Pipe.HalfWidth;
            string where = deck ? "on the deck" : f(height) + " m up";
            Say($"{up} m/s up it {under} m under the lip: energy gained at most {f(most, 3)} J/kg; up again {where} "
                + $"at {f(run.True)} m/s after {f(r.CrashT, 1)} s");
            Assert.That(most, Is.LessThan(0.5), "a slide only loses");
            Assert.That(off, Is.LessThan(0.02), "on the snow when not in the air");
            Assert.That(r.Crashed, Is.LessThanOrEqualTo(0), "up again");
            Assert.That(run.True, Is.LessThan(Tuning.CrashUpSpeed + 0.5), "and not while still sliding fast");
            Assert.That(deck || height < 0.5, "down on the flat, not standing up on the wall");
        }

        [Test]
        public void ACrashInTheAirFallsBackToThePipesSnow()
        {
            var run = UnderTheLip(new PipeRun("", 0), 90, 9);
            var r = run.R;
            run.Ride(2, null, () => r.AirTime > 0.5);
            Assert.That(r.Pipe.Air, Is.Not.Null);
            double e0 = run.Energy, z = r.Z, most = 0, jump = 0;
            r.Flip = Math.PI;
            r.Crash(1.3);
            run.Ride(8, null, () =>
            {
                most = Math.Max(most, run.Energy - e0); jump = Math.Max(jump, Math.Abs(r.Z - z)); z = r.Z;
                return r.Crashed <= 0;
            });
            Say($"energy gained at most {f(most, 2)} J/kg, at most {f(jump, 3)} m of height in a step; up again at {f(run.True)} m/s");
            Assert.That(jump, Is.LessThan(0.2), "falls, never snaps to the snow");
            Assert.That(most, Is.LessThan(1.5));
            Assert.That(r.Crashed, Is.LessThanOrEqualTo(0));
            run.Ride(1);
            Assert.That(run.Falls, Is.EqualTo(1), "the half flip he was hit in is over: getting up is not another fall");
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
        public void ACrashOnTheWallLeavesThePipeAndGettingUpTakesItUpAgain()
        {
            var run = new PipeRun().Put(20, 0, 60 * D, 12);
            var r = run.R;
            run.Ride(2, null, () => run.Wall > 45);
            double board = run.Frame.ToMap(run.Yaw), drawn = r.Heading;
            r.Crash(1.3);
            run.Ride(DT);
            Say($"the board {f(angle(board), 1)} deg over the map, drawn at {f(angle(drawn), 1)}; down at {f(angle(r.Heading), 1)}");
            Assert.That(r.InPipe, Is.False, "down");
            Assert.That(angle(r.Heading - board), Is.EqualTo(0).Within(1),
                "his heading is over the map again, as the snow and the way back in read it");
            run.Ride(10, null, () => r.Crashed <= 0);
            run.Ride(0.1);
            Say($"up again at {f(r.Speed)} m/s, wall {f(run.Wall, 0)} deg");
            Assert.That(r.InPipe, "riding again");
            Assert.That(double.IsFinite(r.X + r.Z + r.Heading));
        }

        [Test]
        public void OffTheBoardInThePipeHeIsOutOfItAndStrappedInRidesAgain()
        {
            var run = new PipeRun("", 0).Put(20, 0, 0, 1);
            var r = run.R;
            run.Ride(0.1);
            Assert.That(r.InPipe);
            Assert.That(r.ToggleBoard(), Is.Empty);
            run.Ride(DT);
            Assert.That(r.InPipe, Is.False, "on foot he is on the snow, not in the ride");
            run.Ride(3, null, () => r.IsOnFoot);
            run.Ride(1);
            Assert.That(r.ToggleBoard(), Is.Empty);
            run.Ride(5, null, () => !r.Unstrapped);
            run.Ride(0.1);
            Assert.That(r.InPipe, "strapped in: riding it again");
        }
    }
}
