using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// What a rider in the air flies into on Realistic: a trunk, a wall or a person met square and fast is a crash, a glance turns
    /// him, and over the top, past a tree's thin top or on Arcade the flight is the one he would have had with nothing there.
    /// </summary>
    public class AirHitTests
    {
        const double Hill = 15, Up = 6, Ahead = 5;

        public enum Obstacle { Trunk, Wall, Person }

        static IGround Slope() => ParkPlane.Falling(Hill);

        /// <summary>in the air over the slope at the origin, `up` over the snow, level, going +y at `speed`</summary>
        static Rider Fly(ICollider solid, double speed, double up = Up, JumpMode mode = JumpMode.Real, IGround ground = null)
        {
            var r = new Rider(ground ?? Slope(), solid) { JumpMode = mode, PressMode = PressMode.Off };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateOpen);
            r.Z += up - 0.5; r.Vy = speed;
            return r;
        }

        /// <summary>something solid `Ahead` m on, its centre `side` m to his right, reaching `over` m above where he starts</summary>
        static Collider Solid(Obstacle what, double side = 0, double over = 8)
        {
            var c = new Collider();
            double z = Slope().groundHeight(0, 0) + Up;
            if (what == Obstacle.Wall) c.addWall(side - 6, Ahead, side + 6, Ahead, z - 14, z + over);
            else if (what == Obstacle.Trunk) c.add(side, Ahead, 0.4, z + over - 21, z + over, tapers: true);
            else c.add(side, Ahead, 0.45, z - 14, z + over);
            return c;
        }

        static (double, double, double, double, double, double, double) State(Rider r) => (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.Heading);

        static void Step(Rider r, Input input = null) => r.Update(DT, input ?? new Input { Squat = !r.OnGround }); // legs bent: these are 6 m drops

        /// <summary>steps until he hits something; false when he comes down without</summary>
        static bool Hits(Rider r)
        {
            r.LastHit = "";
            while (!r.OnGround && r.LastHit == "") Step(r);
            return r.LastHit != "";
        }

        /// <summary>the same flight and landing as with nothing in the collider, step for step</summary>
        static void FliesAsWithNothingThere(Collider solid, double speed, JumpMode mode = JumpMode.Real, double up = Up)
        {
            Rider r = Fly(solid, speed, up, mode), clear = Fly(null, speed, up, mode);
            int steps = 0;
            for (; !clear.OnGround; steps++)
            {
                Step(r); Step(clear);
                Assert.That(State(r), Is.EqualTo(State(clear)), $"step {steps}");
            }
            Assert.That(r.Y, Is.GreaterThan(Ahead + 1), "he got past it");
            Assert.That((r.LastHit, r.Crashed), Is.EqualTo(("", 0.0)));
        }

        [Test]
        public void SquareAndFastIsACrashAndHeFalls([Values] Obstacle what, [Values(-6.0, 0, 5)] double climb)
        {
            var r = Fly(Solid(what), 14);
            r.Vz = climb;
            int falls = 0;
            r.Fell += _ => falls++;
            Assert.That(Hits(r));
            Assert.That((r.LastHit, falls, r.OnGround), Is.EqualTo(("wall", 1, false)));
            Assert.That(r.HitSpeed, Is.EqualTo(14).Within(0.01));
            Assert.That(r.Vz, Is.LessThan(climb), "still climbing or dropping as he was");
            Assert.That(r.Vz, Is.GreaterThan(climb - Tuning.G * 0.5));
            double worst = 0;
            for (int i = 0; i < 1200 && r.Crashed > 0; i++)
            {
                double x = r.X, y = r.Y, z = r.Z, had = Geom2D.Length(r.Vx, r.Vy, r.Vz);
                Step(r);
                worst = Math.Max(worst, Geom2D.Length(r.X - x, r.Y - y, r.Z - z) - Math.Max(had, Geom2D.Length(r.Vx, r.Vy, r.Vz)) * DT);
            }
            TestContext.WriteLine($"up again after {f(r.CrashT)} s, at most {f(worst * 100, 1)} cm past his speed in a step");
            Assert.That(worst, Is.LessThan(0.03), "the fall never jolts him off the thing he hit");
            for (int i = 0; i < 240; i++) Step(r);
            Assert.That((r.Crashed, falls), Is.EqualTo((0.0, 1)), "up, once");
        }

        [Test]
        public void SquareAndSlowBouncesHimOff([Values] Obstacle what)
        {
            var r = Fly(Solid(what), 6.5);
            Assert.That(Hits(r));
            Assert.That((r.LastHit, r.Crashed), Is.EqualTo(("wall", 0.0)));
            Assert.That(r.Vy, Is.InRange(-2.0, 0), "back off it");
            Assert.That(r.Heading, Is.EqualTo(0), "only a glance turns the board");
        }

        [Test]
        public void AGlanceTurnsHimAndHeLandsStraight([Values(Obstacle.Trunk, Obstacle.Person)] Obstacle what, [Values(-1, 1)] int side,
            [Values(0.0, Math.PI)] double spun)
        {
            // the trunk is 0.57 m to touch this high up it, the person 0.85
            var r = Fly(Solid(what, side * (what == Obstacle.Trunk ? 0.52 : 0.78)), 14);
            r.Spin = spun; r.Heading += spun;
            Landing? landed = null;
            r.Landed += l => landed = l;
            Assert.That(Hits(r));
            Assert.That((r.LastHit, r.Crashed), Is.EqualTo(("graze", 0.0)));
            double turned = Math.Atan2(r.Vx, r.Vy);
            Assert.That(-side * turned, Is.InRange(5 * D, 30 * D), "away from it");
            Assert.That(RiderMath.Wrap(r.Heading - spun - turned), Is.EqualTo(0).Within(1e-9), "the board with the line");
            Assert.That(r.Spin, Is.EqualTo(spun), "and no spin in the trick for it");
            Assert.That(Geom2D.Length(r.Vx, r.Vy), Is.InRange(0.7 * 14, 0.86 * 14));
            while (!r.OnGround) Step(r);
            TestContext.WriteLine($"turned {f(turned / D, 0)} deg, landed {f(landed.Value.Off, 1)} deg off, {landed.Value.Quality}");
            Assert.That(landed.Value.Quality, Is.EqualTo(LandingQuality.Clean));
            Assert.That(landed.Value.Off, Is.LessThan(6)); // across the slope, meeting it turns his line a little more
        }

        [Test]
        public void AGlanceAlongAWallCostsOnce()
        {
            var c = new Collider();
            double z = Slope().groundHeight(0, 0);
            c.addWall(1, 0, -1, 60, z - 30, z + 20); // closing on him at 2 deg
            var r = Fly(c, 14, 10);
            r.X = 0.2;
            int hits = 0;
            while (!r.OnGround)
            {
                r.LastHit = "";
                Step(r);
                if (r.LastHit != "") hits++;
            }
            TestContext.WriteLine($"{hits} hits, {f(r.Vy)} m/s after");
            Assert.That(hits, Is.EqualTo(1));
        }

        [Test]
        public void OverTheTopIsACleanFlight([Values] Obstacle what) => FliesAsWithNothingThere(Solid(what, 0, -1.8), 14);

        /// <summary>a 20 m tree, 0.4 m at the foot, is 5 cm thick (its radius) 2.5 m under its top</summary>
        [Test]
        public void ATreesThinTopIsNothingAndTheStemUnderItIsNot()
        {
            FliesAsWithNothingThere(Solid(Obstacle.Trunk, 0, 1.7), 14);
            var r = Fly(Solid(Obstacle.Trunk, 0, 2.6), 14);
            Assert.That(Hits(r));
            Assert.That(r.Crashed, Is.GreaterThan(0));
        }

        [Test]
        public void ATrunkIsAsWideAtItsFootAsOnTheSnowAndThinsOutAbove()
        {
            var c = new Collider();
            c.add(0, 0, 0.4, 99, 120, tapers: true);
            double Reach(double z, Aloft aloft)
            {
                double x = 1;
                while (x > 0 && c.resolve(x, 0, z, 0.001, aloft) == null) x -= 0.001;
                return x;
            }
            foreach (var aloft in new[] { Aloft.Flying, Aloft.Falling })
            {
                Assert.That(Reach(100, aloft), Is.EqualTo(Reach(100, Aloft.No)).Within(1e-9), "at the foot");
                Assert.That(Reach(110, aloft), Is.EqualTo(0.2).Within(0.003), "half way up");
                Assert.That(Reach(117.6, aloft), Is.LessThanOrEqualTo(0), "the thin top");
            }
            Assert.That(Reach(117.6, Aloft.No), Is.EqualTo(0.4).Within(0.003), "the snow step's is as TS");
        }

        /// <summary>rocks are as they were in the air: no wall to a flying rider, boulder (kind 0) or rideable (1)</summary>
        [Test]
        public void ARockIsNoWallInTheAirButATrunkBesideItIs([Values(0, 1)] int kind)
        {
            double z = Slope().groundHeight(0, 0) + Up;
            Collider Rock()
            {
                var c = new Collider();
                c.add(0, Ahead, 1.5, z - 14, z + 1, kind, z - 7);
                return c;
            }
            // the dome of a rideable one is ground, so it stands under his line here
            var low = new Collider();
            low.add(0, Ahead, 1.5, z - 14, z - 4, kind, z - 7);
            FliesAsWithNothingThere(kind == 0 ? Rock() : low, 14);
            Assert.That(Rock().resolve(0, Ahead - 1, z, Tuning.BodyR, Aloft.Falling), Is.Not.Null, "a crashed body still stops on it");
            var both = kind == 0 ? Rock() : low;
            both.add(0, Ahead, 0.4, z - 13, z + 8, tapers: true);
            both.add(0.1, Ahead, 1.5, z - 14, z + 1, 0, z - 7);
            var r = Fly(both, 14);
            Assert.That(Hits(r));
            Assert.That(r.Crashed, Is.GreaterThan(0));
        }

        [Test]
        public void ArcadeFliesThroughAsEver([Values] Obstacle what) => FliesAsWithNothingThere(Solid(what), 14, JumpMode.Arcade);

        static Collider Building(double top)
        {
            var c = new Collider();
            var walls = new[] { new double[] { -8, 2 }, new double[] { 8, 2 }, new double[] { 8, 30 }, new double[] { -8, 30 } };
            c.addFootprint(walls, top - 20, top);
            return c;
        }

        /// <summary>dropping faster than the roof check's 5 cm a step, at every height within a step, riding or already crashed</summary>
        [Test]
        public void HeLandsOnARoofAndNeverInsideTheBuilding([Values] bool crashed, [Range(0, 6)] int phase)
        {
            double top = Slope().groundHeight(0, 0) + 8;
            var r = Fly(Building(top), 4, 14 + phase * 0.02);
            r.Y = 10; r.Vz = -9;
            if (crashed) r.Crash(1.3);
            for (int i = 0; i < 240 && !(r.OnGround && !r.CrashAir); i++) Step(r);
            Assert.That(r.Z, Is.EqualTo(top).Within(0.05), "on the roof");
            Assert.That((r.X, r.LastHit), Is.EqualTo((0.0, "")));
            Assert.That(r.Y, Is.InRange(10, 20));
        }

        [Test]
        public void IntoTheSideOfABuildingIsACrash()
        {
            var r = Fly(Building(Slope().groundHeight(0, 0) + 8), 14);
            Assert.That(Hits(r));
            Assert.That(r.Crashed, Is.GreaterThan(0));
            Assert.That(r.Y, Is.EqualTo(2 - Tuning.BodyR).Within(1e-6));
        }

        /// <summary>a trunk right where he comes down: one fall, on the landing or the step after</summary>
        [Test]
        public void LandingAgainstATrunkIsOneFall()
        {
            var scout = Fly(null, 14);
            while (!scout.OnGround) Step(scout);
            for (double at = -0.3; at <= 0.3; at += 0.05)
            {
                var c = new Collider();
                c.add(0, scout.Y + Tuning.BodyR + 0.4 + at, 0.4, scout.Z - 1, scout.Z + 20, tapers: true);
                var r = Fly(c, 14);
                int falls = 0;
                r.Fell += _ => falls++;
                for (int i = 0; i < 480; i++) Step(r);
                Assert.That(falls, Is.EqualTo(1), $"trunk {at:F2} m past the landing");
                Assert.That(r.Z, Is.EqualTo(r.Pack.groundHeight(r.X, r.Y)).Within(0.01));
            }
        }

        /// <summary>off a park jump's lip, by the ride itself: past a trunk beside the flight, and into one in it</summary>
        [Test]
        public void OffAKickerHeHitsWhatStandsInTheFlight()
        {
            var jump = JumpShape.Build(JumpSize.Medium, 0, 10, 0, Hill);
            var g = ParkPlane.Falling(Hill);
            g.Edits = new TerrainEdits();
            g.Edits.Add(jump);
            string Ride(double side)
            {
                jump.PointAt(jump.LipS + 5, out double x, out double y);
                var c = new Collider();
                c.add(x + side, y, 0.4, g.groundHeight(x, y) - 5, g.groundHeight(x, y) + 15, tapers: true);
                var r = Fly(c, jump.ClearSpeed, 0, JumpMode.Real, g);
                r.OnGround = true; r.Vz = -Math.Tan(Hill * D) * r.Vy;
                bool flew = false;
                for (int i = 0; i < 480 && !(flew && r.OnGround); i++) { Step(r); flew |= !r.OnGround; }
                return r.LastHit;
            }
            Assert.That(Ride(0), Is.EqualTo("wall"));
            Assert.That(Ride(1.5), Is.EqualTo(""));
        }

        [Test]
        public void FlyingThroughTheTreesAllocatesNothing()
        {
            var c = Solid(Obstacle.Trunk, 0.52);
            var input = new Input();
            long Flight()
            {
                var r = Fly(c, 14);
                long was = GC.GetAllocatedBytesForCurrentThread();
                while (!r.OnGround) r.Update(DT, input);
                return GC.GetAllocatedBytesForCurrentThread() - was;
            }
            Flight();
            Assert.That(Flight(), Is.EqualTo(0));
        }
    }
}
