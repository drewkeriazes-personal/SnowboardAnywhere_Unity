using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The halfpipe's spike: does the speed trade for height as physics says, does carving carry over to a wall, and are the
    /// ends seamless. Every test prints what it measured.
    /// </summary>
    public class PipeTests
    {
        const double Up = 90 * D;

        static void Say(string text) => TestContext.WriteLine(text);

        // ---- energy and height

        [Test]
        public void WithNoDragTheEnergyHoldsWallToWall([Values] JumpMode mode)
        {
            var run = new PipeRun("drag=0", 0, mode).Put(20, 0, Up, 10);
            double e0 = run.Energy, worst = 0, top = 0;
            int walls = 0, side = 0, turns = 0;
            bool sw = false;
            run.Ride(20, null, () =>
            {
                worst = Math.Max(worst, Math.Abs(run.Energy - e0));
                top = Math.Max(top, run.Height);
                int now = run.Wall > 45 ? 1 : run.Wall < -45 ? -1 : 0;
                if (now != 0 && now != side) { walls++; side = now; }
                if (run.R.Switch != sw) { sw = run.R.Switch; turns++; }
                return !run.R.InPipe;
            });
            Say($"{mode}: {walls} walls in 20 s, top {f(top, 3)} m (v^2/2g {f(100 / 2 / Tuning.G, 3)}), energy off by at most {f(worst / 50 * 100, 4)}% "
                + $"of the start's, {turns} fakie turns");
            Assert.That(run.R.InPipe, "still in the pipe");
            Assert.That(walls, Is.GreaterThan(4));
            Assert.That(turns, Is.GreaterThan(2), "down each wall fakie, so the turn round is in here");
            Assert.That(worst, Is.LessThan(50 * 0.01), "within 1%");
        }

        [Test]
        public void WithNoDragTheEnergyHoldsDownThePitch()
        {
            var run = new PipeRun("drag=0").Put(1, 0, 0, 8);
            double e0 = run.Energy, worst = 0, v = 0;
            run.Ride(20, null, () =>
            {
                if (!run.R.InPipe) return true;
                worst = Math.Max(worst, Math.Abs(run.Energy - e0)); v = run.True;
                return false;
            });
            Say($"8 m/s to {f(v)} m/s down the flat, energy off by at most {f(worst / 32 * 100, 4)}% of the start's");
            Assert.That(worst, Is.LessThan(32 * 0.01));
        }

        /// <summary>on the pitch a flat board slides down the pipe, which costs; it must never gain</summary>
        [Test]
        public void ADiagonalRunNeverGainsEnergy([Values(30, 60, 90)] double yaw)
        {
            var run = new PipeRun("drag=0").Put(5, 0, yaw * D, 12);
            double e0 = run.Energy, most = 0, least = 0;
            run.Ride(6, null, () =>
            {
                if (!run.R.InPipe) return true;
                most = Math.Max(most, run.Energy - e0); least = Math.Min(least, run.Energy - e0);
                return false;
            });
            Say($"from {yaw} deg: gained at most {f(most / 72 * 100, 3)}%, lost at most {f(-least / 72 * 100, 1)}% to sliding; falls {run.Falls} {run.Why}");
            Assert.That(most, Is.LessThan(72 * 0.01));
        }

        [Test]
        public void StraightAcrossReachesTheHeightThePhysicsSays()
        {
            double want = 12 * 12 / 2 / Tuning.G;
            double Top(string knobs)
            {
                var run = new PipeRun("wall=9,width=24," + knobs, 0).Put(20, 0, Up, 12);
                double top = 0;
                run.Ride(3, null, () => { top = Math.Max(top, run.Height); return run.Across <= 0; });
                Assert.That(run.R.InPipe);
                return top;
            }
            double free = Top("drag=0"), snow = Top("drag=1");
            Say($"12 m/s straight up a 9 m wall: {f(free, 3)} m with no drag, {f(snow, 3)} m on snow; v^2/2g is {f(want, 3)} m");
            Assert.That(free, Is.EqualTo(want).Within(want * 0.01));
            Assert.That(snow, Is.LessThan(free).And.GreaterThan(want * 0.8), "snow and air take a little");
        }

        [Test]
        public void TheSpeedLeftAtTheLip([Values(13, 14, 15, 16)] double speed)
        {
            double AtLip(double drag)
            {
                var run = new PipeRun("drag=" + drag, 0).Put(20, 0, Up, speed);
                double v = 0;
                run.Ride(3, null, () => { if (run.Across <= 0) return true; v = run.Across; return false; });
                return v;
            }
            double want = Math.Sqrt(speed * speed - 2 * Tuning.G * 6.7), free = AtLip(0), snow = AtLip(1);
            Say($"{speed} m/s at the bottom leaves {f(free)} m/s at the lip with no drag (physics {f(want)}), {f(snow)} on snow: "
                + $"{f(free * free / 2 / Tuning.G)} and {f(snow * snow / 2 / Tuning.G)} m of air to come");
            // the last step before the lip is up to a step short of it
            Assert.That(free, Is.EqualTo(want).Within(0.2));
        }

        // ---- carving

        /// <summary>up the right wall at 45 deg, then half a second of `steer` from 30 deg of wall</summary>
        static (double board, double travel, double slip, double before, double after, PipeRun run) Climb(double steer)
        {
            var run = new PipeRun().Put(20, 0, 45 * D, 12);
            run.Ride(2, null, () => run.Wall > 30);
            double yaw = run.Yaw, travel = run.Travel, before = run.Energy, slip = 0;
            var input = new Input { Steer = steer };
            run.Ride(0.5, input, () => { slip = Math.Max(slip, Math.Abs(wrap(run.Yaw - run.Travel))); return !run.R.InPipe || run.R.Crashed > 0; });
            return (angle(run.Yaw - yaw), angle(run.Travel - travel), slip / D, before, run.Energy, run);
        }

        [Test]
        public void ACarveOnTheWallTurnsTheRider()
        {
            var down = Climb(-1); var none = Climb(0); var up = Climb(1);
            foreach (var (name, c) in new[] { ("down the wall", down), ("not steered", none), ("up the wall", up) })
                Say($"{name}: the board turned {f(c.board, 1)} deg, the travel {f(c.travel, 1)}, slip at most {f(c.slip, 1)} deg, "
                    + $"energy lost {f(c.before - c.after, 1)} of 72 J/kg, now {f(c.run.Height)} m up on {f(c.run.Wall, 0)} deg, falls {c.run.Falls}");
            Assert.That(down.run.Falls + none.run.Falls + up.run.Falls, Is.EqualTo(0));
            Assert.That(down.board, Is.LessThan(none.board - 15), "steering down the wall turns the board that way");
            Assert.That(up.board, Is.GreaterThan(none.board + 15), "and up it the other way");
            Assert.That(down.travel, Is.LessThan(none.travel - 10), "and the travel goes with the board: a carve, not a spin");
            Assert.That(up.travel, Is.GreaterThan(none.travel + 10));
        }

        /// <summary>the same full carve on a wide pipe's flat and on the hill beside it</summary>
        [Test]
        public void TheFlatCarvesAsTheHillDoes()
        {
            var input = new Input { Steer = 1 };
            var pipe = new PipeRun("flat=100,width=120").Put(5, 0, 0, 12);
            var hill = new PipeRun("flat=100,width=120").Put(5, 0, 0, 12);
            hill.R.Pipes = null;
            pipe.Ride(1, input); hill.Ride(1, input);
            double p = pipe.Frame.ToMap(pipe.Yaw) / D, h = angle(hill.R.Heading);
            Say($"a full carve for 1 s: {f(p, 1)} deg in the pipe, {f(h, 1)} on the hill; speed {f(pipe.R.Speed)} and {f(hill.R.Speed)}");
            Assert.That(pipe.R.InPipe && !hill.R.InPipe);
            Assert.That(p, Is.EqualTo(h).Within(Math.Abs(h) * 0.15));
        }

        /// <summary>
        /// The question of the spike: a rider who only points the board at the other wall once he is up this one links walls all
        /// the way down, on snow, with everything Realistic has that can throw him.
        /// </summary>
        [TestCase(45)]
        [TestCase(55)]
        [TestCase(65)]
        public void CarvesLinkWallToWallDownThePipe(double yaw)
        {
            var run = new PipeRun().Put(2, 0, yaw * D, 12);
            int aim = 1, walls = 0;
            double top = 0, t = 0, slip = 0, fastest = 0, u = 0;
            var input = new Input();
            var line = $"at {yaw} deg:";
            while (t < 40)
            {
                run.Ride(DT, input);
                t += DT;
                if (!run.R.InPipe || run.R.Crashed > 0) break;
                top = Math.Max(top, Math.Abs(run.Wall)); fastest = Math.Max(fastest, run.True);
                slip = Math.Max(slip, Math.Abs(wrap(run.Yaw - run.Travel)));
                if (run.Wall * aim > 40) { aim = -aim; walls++; }
                if (run.R.Pipe.U * u < 0) line += $" {f(run.True, 1)}";
                u = run.R.Pipe.U;
                input.Steer = Math.Max(-1, Math.Min(1, wrap(aim * yaw * D - run.Yaw) * 2.5));
            }
            Say($"{line} m/s across the flat");
            Say($"{walls} walls over 40 deg in {f(t, 1)} s and {f(run.R.Pipe.S, 0)} m, steepest {f(top, 0)} deg, fastest {f(fastest, 1)} m/s, "
                + $"most slip {f(slip / D, 0)} deg, falls {run.Falls} {run.Why}");
            Assert.That(run.Falls, Is.EqualTo(0), "rode it out");
            Assert.That(walls, Is.GreaterThanOrEqualTo(4));
        }

        // ---- the ends and the edges of the state

        [TestCase(0)]
        [TestCase(10)]
        public void TheEndsHaveNoJump(double yaw)
        {
            // a flat wide enough to stay on: off a wall the end is into the air (below)
            var run = new PipeRun("length=30,flat=12,width=28");
            var r = run.R;
            r.Reset(-15 * Math.Tan(yaw * D), 5, yaw * D);
            r.Vx = Math.Sin(yaw * D) * 8; r.Vy = Math.Cos(yaw * D) * 8; r.Vz = -Math.Tan(PipeRun.Pitch * D) * r.Vy;
            r.Z = run.Ground.groundHeight(r.X, r.Y);
            double dv = 0, dx = 0, dSpeed = 0;
            string ends = "";
            bool was = false, rode = false;
            double x = r.X, y = r.Y, z = r.Z, vx = r.Vx, vy = r.Vy, vz = r.Vz, speed = 8;
            run.Ride(6, null, () =>
            {
                double v = Geom2D.Length(r.Vx - vx, r.Vy - vy, r.Vz - vz);
                double p = Geom2D.Length(r.X - x - (vx + r.Vx) / 2 * DT, r.Y - y - (vy + r.Vy) / 2 * DT, r.Z - z - (vz + r.Vz) / 2 * DT);
                dv = Math.Max(dv, v); dx = Math.Max(dx, p); dSpeed = Math.Max(dSpeed, Math.Abs(r.Speed - speed));
                if (r.InPipe != was) ends += $" {(was ? "out" : "in")} at y {f(r.Y)}: {f(v, 4)} m/s, {f(p * 1000, 3)} mm, reads {f(r.Speed - speed, 4)} m/s more;";
                rode |= r.InPipe; was = r.InPipe;
                (x, y, z, vx, vy, vz, speed) = (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.Speed);
                Assert.That(r.OnGround, "on the snow all the way");
                return rode && !r.InPipe && r.Y > 60;
            });
            Say($"{yaw} deg off straight:{ends} the most in any step: {f(dv, 4)} m/s, {f(dx * 1000, 3)} mm");
            Assert.That(rode && !r.InPipe, "in and out again");
            Assert.That(dv, Is.LessThan(0.25), "a step's worth of grip and gravity");
            Assert.That(dSpeed, Is.LessThan(0.25));
            Assert.That(dx, Is.LessThan(0.01));
        }

        [Test]
        public void OffTheEndOfAWallIsIntoTheAirAsHeWas()
        {
            var run = new PipeRun("length=30").Put(28.5, 7, 0, 10);
            double vx = 0, vy = 0, vz = 0, z = 0;
            run.Ride(1, null, () =>
            {
                if (!run.R.InPipe) return true;
                (vx, vy, vz, z) = (run.R.Vx, run.R.Vy, run.R.Vz, run.R.Z);
                return false;
            });
            var r = run.R;
            double dv = Geom2D.Length(r.Vx - vx, r.Vy - vy, r.Vz - vz), over = r.Z - run.Ground.groundHeight(r.X, r.Y);
            Say($"off the end {f(over)} m over the snow, velocity changed by {f(dv, 3)} m/s, height by {f(r.Z - z, 3)} m");
            Assert.That(r.OnGround, Is.False);
            Assert.That(dv, Is.LessThan(0.3));
            Assert.That(Math.Abs(r.Z - z), Is.LessThan(0.2));
        }

        [Test]
        public void TheLipHoldsHimForNow()
        {
            var run = new PipeRun("drag=0", 0).Put(20, 0, Up, 16);
            double e0 = run.Energy, most = double.NegativeInfinity, far = 0;
            run.Ride(6, null, () =>
            {
                Assert.That(run.R.OnGround && run.R.InPipe, "no lip air in step 1");
                most = Math.Max(most, run.Energy - e0); far = Math.Max(far, Math.Abs(run.R.Pipe.U));
                return false;
            });
            Say($"16 m/s at the lip: held at u {f(far, 3)} of {f(run.Pipe.LipU, 3)}, energy gained {f(most, 3)} J/kg");
            Assert.That(far, Is.EqualTo(run.Pipe.LipU).Within(1e-9), "to the lip and no further");
            Assert.That(most, Is.LessThan(1.28), "1% of the start's");
        }

        [Test]
        public void RollingInOverALipAddsNoSpeed()
        {
            var run = new PipeRun("drag=0");
            var r = run.R;
            run.Pipe.Point(40, run.Pipe.HalfWidth + 1, run.Pipe.Spec.Wall, out double x, out double y, out double z);
            r.Reset(x, y, -Up);
            r.Vx = -3; r.Z = z;
            double e0 = 4.5 + Tuning.G * z, most = double.NegativeInfinity, first = 0;
            bool rode = false;
            run.Ride(3, null, () =>
            {
                if (!r.InPipe) return false;
                if (!rode) first = run.True;
                rode = true; most = Math.Max(most, run.Energy - e0);
                return false;
            });
            Say($"3 m/s over the lip is {f(first)} m/s on the wall; energy gained at most {f(most)} J/kg");
            Assert.That(rode, "into the pipe");
            Assert.That(most, Is.LessThan(2), "the hill's pitch under a deck ridden across gives a little");
        }

        [Test]
        public void ALandingOnTheWallKeepsItsSpeed()
        {
            var run = new PipeRun().Put(40, 9, -Up, 6);
            var r = run.R;
            var f0 = run.Pipe.FrameAt(run.Pipe.At(9));
            r.X += f0.Nx * 0.2; r.Y += f0.Ny * 0.2; r.Z += f0.Nz * 0.2;
            r.Vx -= f0.Nx * 2; r.Vy -= f0.Ny * 2; r.Vz -= f0.Nz * 2;
            r.OnGround = false;
            LandingQuality? how = null;
            r.Landed += l => how = l.Quality;
            run.Ride(1, null, () => r.InPipe);
            Say($"down onto a {f(run.Wall, 0)} deg wall at 6 m/s along it: {how}, rides on at {f(run.True)} m/s, board {f(angle(run.Yaw - run.Travel), 1)} deg off its travel");
            Assert.That(r.InPipe, "back on the wall");
            Assert.That(how, Is.EqualTo(LandingQuality.Clean));
            Assert.That(run.True, Is.GreaterThan(4.5));
        }

        [Test]
        public void APopOffTheWallKeepsTheClimbAndTheLine([Values] JumpMode mode)
        {
            var run = new PipeRun("", PipeRun.Pitch, mode).Put(40, 4, Up, 10);
            var r = run.R;
            run.Ride(0.25, new Input { JumpHeld = true });
            double climb = r.Vz, wall = run.Wall, nz = r.Normal[2];
            Assert.That(r.InPipe && climb > 1, "still climbing");
            run.Ride(DT, new Input { JumpReleased = true });
            double plan = Geom2D.Length(r.Vx, r.Vy), along = (r.Vx * Math.Sin(r.Heading) + r.Vy * Math.Cos(r.Heading)) / plan;
            Say($"{mode}: a pop on {f(wall, 0)} deg, climbing {f(climb)} m/s before and {f(r.Vz)} after; the board along {f(along, 3)} of its travel over the map");
            Assert.That(r.OnGround, Is.False);
            Assert.That(r.InPipe, Is.False);
            Assert.That(r.Vz, Is.GreaterThan(climb + 0.5 * nz), "the climb and the pop's own lift");
            Assert.That(along, Is.GreaterThan(0.8));
        }

        [Test]
        public void ATeleportOrAResetLeavesThePipe()
        {
            var run = new PipeRun().Put(20, 0, Up, 10);
            run.Ride(0.8);
            Assert.That(run.R.InPipe);
            run.R.X += 60;
            run.Ride(DT);
            Assert.That(run.R.InPipe, Is.False, "moved from outside");
            run.Put(20, 0, Up, 10).Ride(0.8);
            Assert.That(run.R.InPipe);
            run.R.Reset(60, 0, 0);
            Assert.That(run.R.InPipe, Is.False, "reset");
        }

        [Test]
        public void ARewindPartWayUpAWallRidesOnFromThere()
        {
            var run = new PipeRun().Put(20, 0, Up, 11);
            var r = run.R;
            var replay = new Replay();
            r.OnStep += () => replay.step(r, false);
            run.Ride(0.9);
            Assert.That(Math.Abs(run.Wall), Is.GreaterThan(45), "part way up");
            Assert.That(new Rewind().Land(replay, r, run.Ground));
            var s = replay.samples[replay.samples.Count - 1];
            double was = Geom2D.Length(s.vx, s.vy, s.vz);
            run.Ride(DT);
            Say($"recorded at {f(was)} m/s, rides on at {f(run.True)} on {f(run.Wall, 0)} deg, board {f(angle(run.Yaw - run.Travel), 1)} deg off its travel");
            Assert.That(r.InPipe);
            Assert.That(run.True, Is.EqualTo(was).Within(0.5));
            Assert.That(Math.Abs(angle(run.Yaw - run.Travel)), Is.LessThan(15));
        }

        [Test]
        public void ACrashOnTheWallLeavesThePipeAndGettingUpTakesItUpAgain()
        {
            var run = new PipeRun().Put(20, 0, Up, 11);
            run.Ride(0.9);
            run.R.Crash(1.3);
            run.Ride(DT);
            Assert.That(run.R.InPipe, Is.False, "down");
            run.Ride(10, null, () => run.R.Crashed <= 0);
            run.Ride(0.1);
            Say($"up again at {f(run.R.Speed)} m/s, wall {f(run.Wall, 0)} deg");
            Assert.That(run.R.InPipe, "riding again");
            Assert.That(double.IsFinite(run.R.X + run.R.Z + run.R.Heading));
        }

        [Test]
        public void AWashoutGoesDownWhereHeIsOnTheWall()
        {
            var run = new PipeRun().Put(20, 0, 60 * D, 12);
            run.Ride(2, null, () => run.Wall > 40);
            var r = run.R;
            double x = r.X, y = r.Y;
            r.Washout = 2;
            run.Ride(DT, new Input { Steer = 1, Squat = true });
            Say($"{run.Why}: moved {f(Geom2D.Length(r.X - x, r.Y - y), 3)} m, {f(r.Z - run.Ground.groundHeight(r.X, r.Y), 4)} m over the snow");
            Assert.That(run.Why, Is.EqualTo("Washout "));
            Assert.That(Geom2D.Length(r.X - x, r.Y - y), Is.LessThan(0.2));
            Assert.That(r.Z, Is.EqualTo(run.Ground.groundHeight(r.X, r.Y)).Within(0.02));
        }

        [Test]
        public void ThePipeKeepsTheSnowsBookkeeping()
        {
            var run = new PipeRun().Put(20, 0, 0, 8);
            run.R.LandingShock = 1;
            double before = run.R.Distance;
            run.Ride(0.5);
            Say($"after 0.5 s: shock {f(run.R.LandingShock)}, {f(run.R.Distance - before)} m further, fastest {f(run.R.MaxSpeed)} m/s");
            Assert.That(run.R.LandingShock, Is.EqualTo(0));
            Assert.That(run.R.Distance - before, Is.GreaterThan(3));
            Assert.That(run.R.MaxSpeed, Is.GreaterThan(7));
        }

        [Test]
        public void ARiderNowhereNearAPipeRidesAsWithout()
        {
            Rider Ride(bool pipes)
            {
                var run = new PipeRun();
                var r = run.R;
                if (!pipes) r.Pipes = null;
                r.Reset(80, 0, 0.3);
                r.Vx = 3; r.Vy = 9;
                for (int i = 0; i < 1200; i++)
                    r.Update(DT, new Input { Steer = Math.Sin(i * 0.02), Squat = i % 400 > 300, JumpHeld = i % 500 > 420 && i % 500 < 480, JumpReleased = i % 500 == 480 });
                return r;
            }
            var a = Ride(true); var b = Ride(false);
            Assert.That((a.X, a.Y, a.Z, a.Vx, a.Vy, a.Vz, a.Heading, a.Edge, a.Speed), Is.EqualTo((b.X, b.Y, b.Z, b.Vx, b.Vy, b.Vz, b.Heading, b.Edge, b.Speed)));
        }
    }
}
