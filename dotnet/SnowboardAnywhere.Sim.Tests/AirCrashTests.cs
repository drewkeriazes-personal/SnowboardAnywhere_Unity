using System;
using System.Collections.Generic;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Crashes that start off the snow, on the hill: the body falls from where it was hit, at the speed the hit left it, comes
    /// down, and gets up riding. Every test prints what it measured.
    /// </summary>
    public class AirCrashTests
    {
        const double Hill = 15, Edge = 30, Drop = 8;

        public enum Obstacle { Trunk, Wall, Person }

        /// <summary>a slope falling toward +y with a cliff `Drop` m high across it at `Edge`, a metre from top to foot</summary>
        static IGround Cliff()
        {
            double t = Math.Tan(Hill * D);
            return RideGround.Central((x, y) => -t * y - Drop * Math.Clamp(y - Edge, 0, 1));
        }

        static ParkPlane Kicker(out JumpShape jump)
        {
            jump = JumpShape.Build(JumpSize.Medium, 0, 10, 0, Hill);
            var g = ParkPlane.Falling(Hill);
            g.Edits = new TerrainEdits();
            g.Edits.Add(jump);
            return g;
        }

        /// <summary>something solid whose near side touches a rider at (0, y), about the height z</summary>
        static Collider Solid(Obstacle what, double y, double z)
        {
            var c = new Collider();
            double near = y + Tuning.BodyR - 0.01;
            if (what == Obstacle.Wall) c.addWall(-6, near, 6, near, z - 12, z + 12);
            else
            {
                double radius = what == Obstacle.Trunk ? 0.3 : 0.45; // StaticPeople's body
                c.add(0, near + radius, radius, z - 12, z + (what == Obstacle.Trunk ? 10 : 1.1));
            }
            return c;
        }

        /// <summary>a ride, and the furthest any step moved him past what his speed covers</summary>
        sealed class Run
        {
            public readonly Rider R;
            public int Falls;
            public double Worst;
            public readonly List<string> Tricks = new List<string>();
            public int Landings;

            public Run(IGround ground, ICollider solid, JumpMode mode, double speed)
            {
                R = new Rider(ground, solid) { JumpMode = mode, PressMode = PressMode.Off };
                R.Surface.Groomed = 1;
                R.Fell += _ => Falls++;
                R.Landed += _ => Landings++;
                R.TrickLanded += Tricks.Add;
                R.Reset(0, 0, 0);
                R.Z = ground.groundHeight(0, 0);
                R.Vy = speed; R.Vz = -Math.Tan(Hill * D) * speed;
            }

            public double True => Geom2D.Length(R.Vx, R.Vy, R.Vz);
            public double Over => R.Z - R.Pack.groundHeight(R.X, R.Y, R.Z);

            public Run Ride(double seconds, Func<bool> until = null)
            {
                var input = new Input();
                for (int i = 0; i < seconds * 120; i++)
                {
                    double x = R.X, y = R.Y, z = R.Z, had = True;
                    R.Update(DT, input);
                    if (R.Crashed > 0)
                        Worst = Math.Max(Worst, Geom2D.Length(R.X - x, R.Y - y, R.Z - z) - Math.Max(had, True) * DT);
                    if (until != null && until()) break;
                }
                return this;
            }

            /// <summary>one crashed step after the hit: in the air, his speed as the hit left it but for gravity</summary>
            public void FallsAsHeWas()
            {
                double vx = R.Vx, vy = R.Vy, vz = R.Vz, z = R.Z;
                Ride(DT);
                TestContext.WriteLine($"hit {f(Over)} m over the snow at ({f(vx)}, {f(vy)}, {f(vz)}) m/s; the first step "
                    + $"moved him {f(R.Z - z, 3)} m up or down, {f(Worst * 100, 1)} cm past his speed");
                Assert.That(R.CrashAir, "falling");
                Assert.That(R.Vz, Is.EqualTo(vz - Tuning.G * DT).Within(1e-9), "his climb or drop kept");
                Assert.That((R.Vx, R.Vy), Is.EqualTo((vx, vy)), "and his speed over the map");
            }

            /// <summary>down, sliding, up, and riding two seconds more with nothing left of the air he was hit in</summary>
            public void ComesDownAndRidesOn()
            {
                int falls = Falls, landings = Landings;
                Ride(10, () => !R.CrashAir);
                Assert.That(R.CrashAir, Is.False, "down");
                Assert.That(Over, Is.EqualTo(0).Within(1e-9), "on the snow");
                Assert.That(R.OnGround, "and known to be");
                Assert.That((R.Spin, R.Flip, R.FlipRate, R.AirTime), Is.EqualTo((0.0, 0.0, 0.0, 0.0)), "the air's turns are over");
                Assert.That(R.LatePop.Left, Is.EqualTo(0), "and the pop he had left");
                Ride(10, () => R.Crashed <= 0);
                Assert.That(R.Crashed, Is.LessThanOrEqualTo(0), "up");
                TestContext.WriteLine($"up after {f(R.CrashT)} s at {f(R.Speed)} m/s; at most {f(Worst * 100, 1)} cm past his speed in a step");
                Ride(2);
                Assert.That(Falls, Is.EqualTo(falls), "no second fall");
                Assert.That(Landings, Is.EqualTo(landings), "getting up is no landing");
                Assert.That(Tricks, Is.Empty, "nor a trick");
                Assert.That(double.IsFinite(R.X + R.Z + R.Heading));
                Assert.That(Worst, Is.LessThan(0.05));
            }
        }

        /// <summary>
        /// The one way a tree, wall or person throws a rider off the snow in play: the collision is the snow step's, so it is
        /// the step that takes him off a lip or an edge.
        /// </summary>
        [Test]
        public void AHitOnTheStepOffTheSnowFalls([Values] Obstacle what, [Values] JumpMode mode, [Values] bool cliff)
        {
            JumpShape jump = null;
            IGround ground = cliff ? Cliff() : Kicker(out jump);
            double speed = cliff ? 14 : jump.ClearSpeed;
            var scout = new Run(ground, null, mode, speed);
            scout.Ride(10, () => !scout.R.OnGround);
            var run = new Run(ground, Solid(what, scout.R.Y, scout.R.Z), mode, speed);
            run.Ride(10, () => run.Falls > 0);
            Assert.That(run.R.OnGround, Is.False, "hit as he left the snow");
            Assert.That(run.R.LastHit, Is.EqualTo("wall"));
            if (!cliff) run.FallsAsHeWas(); // a cliff's edge throws him 2 cm up and dropping: down again inside the step
            run.ComesDownAndRidesOn();
        }

        /// <summary>over a park jump and off a cliff, climbing or dropping, upright or half way round a flip and a spin</summary>
        [Test]
        public void ACrashInTheAirFallsFromWhereItStarted([Values] JumpMode mode, [Values] bool cliff,
            [Values(0.05, 0.3, 0.7)] double after, [Values] bool turning)
        {
            JumpShape jump = null;
            IGround ground = cliff ? Cliff() : Kicker(out jump);
            var run = new Run(ground, null, mode, cliff ? 14 : jump.ClearSpeed);
            var r = run.R;
            run.Ride(10, () => !r.OnGround && r.AirTime > after);
            Assert.That(r.OnGround, Is.False);
            if (turning) { r.Flip = Math.PI; r.Spin = 2.5; r.Heading += 2.5; }
            r.Crash(1.3);
            run.FallsAsHeWas();
            run.ComesDownAndRidesOn();
        }

        [Test]
        public void ABodyFallingIntoSomethingStopsAgainstItAndFallsOn([Values] Obstacle what)
        {
            var ground = Cliff();
            // stood in his way 4 m out from the cliff, reaching up past him
            double y = Edge + 4, foot = ground.groundHeight(0, y);
            var c = Solid(what, y, foot + (what == Obstacle.Person ? Drop : 0));
            var run = new Run(ground, c, JumpMode.Real, 14);
            var r = run.R;
            run.Ride(10, () => !r.OnGround && r.Y > Edge + 1);
            r.Crash(1.3);
            run.Ride(3, () => r.Vy < 3);
            TestContext.WriteLine($"stopped at y {f(r.Y)}, {f(run.Over)} m up, {f(r.Vy)} m/s on and {f(r.Vz)} m/s down");
            Assert.That(r.CrashAir, "still falling");
            Assert.That(r.Vz, Is.LessThan(-1));
            Assert.That(r.Y, Is.LessThan(y));
            Assert.That(r.LastHit, Is.EqualTo("wall"));
            run.ComesDownAndRidesOn();
        }

        static (Run run, JibShape jib) OnRail(JumpMode mode, double speed)
        {
            var jib = JibShape.Build(JibType.Rail, JibProfile.Down, 10, 0, 20, 0, Hill, -Math.Tan(Hill * D) * 20);
            var ground = ParkPlane.Falling(Hill);
            ground.Edits = new TerrainEdits();
            ground.Edits.Add(jib);
            var run = new Run(ground, null, mode, speed);
            run.R.Jibs = new[] { jib };
            return (run, jib);
        }

        /// <summary>hung up across a rail out of the air, and mid-flip onto one: both throw him off it, over the snow</summary>
        [Test]
        public void ThrownOffARailHeFalls([Values] JumpMode mode, [Values] bool flipping)
        {
            var (run, jib) = OnRail(mode, 0);
            var r = run.R;
            double top = jib.TopAt(4, out _);
            jib.Point(4, flipping ? 0 : -0.2, out r.X, out r.Y);
            r.Z = top + 0.08; r.OnGround = false; r.Vz = -2;
            if (flipping) { r.Vy = 6; r.Flip = Math.PI; }
            else { r.Vx = 5; r.Vy = 1; r.Heading = Math.PI / 2; }
            run.Ride(0.5, () => run.Falls > 0);
            Assert.That(run.Falls, Is.EqualTo(1));
            Assert.That(r.Grinding, Is.False);
            run.FallsAsHeWas();
            run.ComesDownAndRidesOn();
        }

        /// <summary>crashed while sliding a rail, as Arcade's press slams him there: it held him up, so he falls off it</summary>
        [Test]
        public void ACrashOnARailFallsOffIt()
        {
            var (run, jib) = OnRail(JumpMode.Arcade, 6);
            var r = run.R;
            run.Ride(6, () => r.Grinding && r.Rail.S > 3);
            Assert.That(r.Grinding);
            r.Crash(1.3);
            Assert.That(r.OnGround, Is.False);
            run.FallsAsHeWas();
            run.ComesDownAndRidesOn();
        }

        [Test]
        public void ASecondCrashWhileFallingOnlyKeepsHimDownLonger()
        {
            var run = new Run(Cliff(), null, JumpMode.Real, 14);
            var r = run.R;
            run.Ride(10, () => !r.OnGround && r.AirTime > 0.2);
            r.Crash(1.3);
            run.Ride(0.2);
            var was = (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.CrashT);
            r.Crash(2);
            Assert.That((r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.CrashT), Is.EqualTo(was));
            Assert.That((r.CrashAir, run.Falls), Is.EqualTo((true, 1)));
            run.ComesDownAndRidesOn();
        }

        /// <summary>a slam is a crash on the snow: his board is down when it starts, so the slide has him from the first step</summary>
        [Test]
        public void AHardLandingSlidesAtOnce()
        {
            var run = new Run(Cliff(), null, JumpMode.Real, 14);
            var r = run.R;
            run.Ride(10, () => !r.OnGround);
            r.Flip = Math.PI;
            run.Ride(10, () => run.Falls > 0);
            Assert.That(r.OnGround);
            bool air = false;
            run.Ride(10, () => { air |= r.CrashAir; return r.Crashed <= 0; });
            Assert.That(air, Is.False);
            Assert.That(run.Worst, Is.LessThan(0.05));
        }

        [Test]
        public void AFallAllocatesNothing()
        {
            var run = new Run(Cliff(), null, JumpMode.Real, 14);
            var r = run.R;
            var input = new Input();
            long Fall()
            {
                run.Ride(10, () => !r.OnGround);
                r.Crash(1.3);
                long was = GC.GetAllocatedBytesForCurrentThread();
                while (r.Crashed > 0) r.Update(DT, input);
                return GC.GetAllocatedBytesForCurrentThread() - was;
            }
            Fall();
            r.Reset(0, 0, 0); r.Vy = 14; r.Vz = -Math.Tan(Hill * D) * 14;
            Assert.That(Fall(), Is.EqualTo(0));
        }
    }
}
