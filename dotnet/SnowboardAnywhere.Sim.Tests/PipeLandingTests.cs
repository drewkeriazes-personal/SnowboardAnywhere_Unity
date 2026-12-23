using System;
using System.Collections.Generic;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What happens to a rider just after he comes down on a pipe's wall, over many airs with the hands a person has.</summary>
    public class PipeLandingTests
    {
        /// <summary>
        /// 300 airs off the right wall with a spin started and stopped anywhere, squat held, then `steer` for a while on the snow:
        /// how many landed clean, and how many of those caught an edge in the next second (a full hard carve may still wash out).
        /// </summary>
        static (int clean, int caught) Airs(double steer)
        {
            int clean = 0, caught = 0;
            for (int seed = 0; seed < 300; seed++)
            {
                var rng = new Random(seed);
                double Of(double a, double b) => a + (b - a) * rng.NextDouble();
                var run = PipeAirTests.UnderTheLip(new PipeRun(), Of(60, 85), Of(5, 12), Of(0.5, 2));
                var r = run.R;
                double spin = Of(-1, 1), until = Of(0.1, 1), hold = Of(0.1, 0.8), after = 0;
                steer = -steer;
                LandingQuality? how = null;
                r.Landed += l => how ??= l.Quality;
                run.Ride(5, new Input(), () => !r.OnGround);
                var input = new Input { Squat = true, Grab = true };
                run.Ride(5, input, () =>
                {
                    if (how != null) after += DT;
                    input.Steer = how == null ? r.AirTime < until ? spin : 0 : after < hold ? steer : 0;
                    return after > 1 || run.Falls > 0 || how != null && how != LandingQuality.Clean;
                });
                if (how != LandingQuality.Clean) continue;
                clean++;
                if (run.Why.StartsWith("Catch")) caught++;
            }
            TestContext.WriteLine($"steer {f(Math.Abs(steer), 1)} after a clean landing: {caught} of {clean} caught");
            return (clean, caught);
        }

        [Test]
        public void ACleanLandingIsNotCaughtByTheFirstTouchOfSteer([Values(0.1, 0.3, 1)] double steer)
        {
            var (clean, caught) = Airs(steer);
            Assert.That(clean, Is.GreaterThan(100));
            Assert.That(caught, Is.EqualTo(0));
        }

        /// <summary>once the landing has settled, a board sideways to its travel on a set edge is still caught</summary>
        [Test]
        public void ASidewaysBoardStillCatchesItsEdge()
        {
            int caught = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var run = new PipeRun().Put(20 + seed, 3, 0, 9);
                run.R.Heading += 0.9; run.R.BoardYaw += 0.9;
                run.R.Edge = -0.4;
                run.Ride(0.2, new Input { Steer = -1 }, () => run.Falls > 0);
                if (run.Why == "Catch ") caught++;
            }
            TestContext.WriteLine($"{caught} of 40 caught");
            Assert.That(caught, Is.GreaterThan(0));
        }

        /// <summary>
        /// Riding, in the air, down and falling, near both lips and both ends: never further in a step than his speed takes him.
        /// </summary>
        [Test]
        public void NoStepMovesHimFurtherThanHisSpeed([Values] JumpMode mode, [Values] bool squat)
        {
            double worst = 0;
            string at = "";
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 400; seed++)
            {
                var rng = new Random(seed);
                double Of(double a, double b) => a + (b - a) * rng.NextDouble();
                int side = seed % 2 * 2 - 1;
                var run = new PipeRun("", PipeRun.Pitch, mode);
                run.Put(new[] { 2, 40, 120, 140 }[seed / 2 % 4], side * (run.Pipe.LipU - Of(0.3, 3)), side * Of(55, 90) * D, Of(3, 13));
                var r = run.R;
                double steer = Of(-1, 1), until = Of(0, 1.2), fall = seed % 3 == 0 ? Of(0, 2.5) : 9;
                var input = new Input();
                bool flew = false;
                for (double t = 0; t < 4; t += DT)
                {
                    flew |= !r.OnGround;
                    input.Steer = r.OnGround || r.AirTime < until ? steer : 0;
                    input.Squat = input.Grab = squat && flew;
                    run.Pipe.Section(r.X, r.Y, r.Z, out _, out double across, out _);
                    // out past the deck he is the hill's, which puts a body hit in the air on its snow, as TS does
                    if (t >= fall && t < fall + DT && Math.Abs(across) < run.Pipe.HalfWidth) r.Crash(1.3);
                    double x = r.X, y = r.Y, z = r.Z, had = run.True;
                    run.Ride(DT, input);
                    if (!r.InPipe && r.Pipe.Air == null && r.Crashed <= 0) break; // off it: the hill's
                    seen.Add(r.Crashed > 0 ? r.CrashAir ? "falling" : "sliding" : r.InPipe ? "riding" : "air");
                    double over = Geom2D.Length(r.X - x, r.Y - y, r.Z - z) - Math.Max(had, run.True) * DT;
                    if (over > worst) (worst, at) = (over, $"seed {seed} at {f(t)} s");
                }
            }
            TestContext.WriteLine($"{mode}, squat {squat}: at most {f(worst * 100, 1)} cm further than his speed, {at}; "
                + string.Join(", ", seen));
            Assert.That(seen, Has.Count.EqualTo(4), "every state");
            Assert.That(worst, Is.LessThan(0.05));
        }

        [Test]
        public void AFallWritesOneLine()
        {
            var lines = new List<string>();
            var run = new PipeRun().Put(40, 5, 90 * D, 8);
            _ = new FallLog(run.R, lines.Add);
            run.R.Crash(1.3);
            run.Ride(0.5);
            var hill = new PipeRun();
            _ = new FallLog(hill.R, lines.Add);
            hill.R.Reset(80, 0, 0);
            hill.R.Z += 25; hill.R.OnGround = false; hill.R.Flip = 2;
            hill.Ride(5, null, () => hill.Falls > 0);
            foreach (var line in lines) TestContext.WriteLine(line);
            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(lines[0], Does.StartWith("fall: Crash, riding").And.Contain("in the pipe 40 m down, 4.9 m across"));
            Assert.That(lines[1], Does.Contain("0.00 s after a Crash landing (impact ").And.Contain("flip 115").And.Not.Contain("pipe"));
        }
    }
}
