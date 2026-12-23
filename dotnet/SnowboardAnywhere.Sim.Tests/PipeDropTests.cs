using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Dropping in to a halfpipe off its deck, rolling and in the air. Every test prints what it measured.</summary>
    public class PipeDropTests
    {
        static void Say(string text) => TestContext.WriteLine(text);

        /// <summary>on the deck of `side`, `off` m outside its lip, at `speed` and `yaw` degrees to the lip toward the pipe</summary>
        static PipeRun OnDeck(PipeRun run, int side, double yaw, double speed, double off)
        {
            var r = run.R;
            var deck = run.Pipe.FrameAt(default);
            run.Pipe.Point(40, side * (run.Pipe.HalfWidth + off), run.Pipe.Spec.Wall, out double x, out double y, out double z);
            r.Reset(x, y, deck.ToMap(-side * yaw * D));
            r.Surface.Groomed = 1;
            r.Z = z;
            deck.Velocity(-side * Math.Sin(yaw * D) * speed, Math.Cos(yaw * D) * speed, out r.Vx, out r.Vy, out r.Vz);
            r.Speed = speed;
            return run;
        }

        /// <summary>metres inside the nearer lip, and the speed toward the pipe's middle</summary>
        static (double inside, double inward) Lip(PipeRun run)
        {
            var r = run.R;
            run.Pipe.Section(r.X, r.Y, r.Z, out _, out double across, out _);
            return (run.Pipe.HalfWidth - Math.Abs(across), -Math.Sign(across) * run.Pipe.FrameAt(default).Across(r.Vx, r.Vy, r.Vz));
        }

        /// <summary>his speed as a share of what the start's speed and the drop give with nothing lost</summary>
        static double Kept(PipeRun run, double energy) => run.True / Math.Sqrt(2 * (energy - Tuning.G * run.R.Z));

        [Test]
        public void RollingInKeepsHisSpeedAndHisLine([Values(1, 3, 6)] double speed, [Values(30, 60, 90)] double yaw, [Values(-1, 1)] int side)
        {
            var run = OnDeck(new PipeRun(), side, yaw, speed, 0.2);
            var r = run.R;
            var deck = run.Pipe.FrameAt(default);
            double had = 0, line = 0, lag = 0;
            run.Ride(3, null, () =>
            {
                Assert.That(r.OnGround, "on the snow");
                if (r.InPipe) return true;
                had = run.True;
                line = Math.Atan2(deck.Across(r.Vx, r.Vy, r.Vz), deck.Down(r.Vx, r.Vy, r.Vz));
                lag = angle(run.Yaw - run.Travel);
                return false;
            });
            Say($"{f(had)} m/s at {f(line / D, 0)} deg on the deck is {f(run.True)} at {f(run.Travel / D, 0)} on {f(run.Wall, 0)} deg of wall, "
                + $"board {f(angle(run.Yaw - run.Travel), 1)} deg off his travel, {f(lag, 1)} on the deck");
            Assert.That(r.InPipe, "in the pipe");
            Assert.That(run.True, Is.EqualTo(had).Within(0.25), "a step of gravity at most");
            Assert.That(Math.Abs(angle(run.Travel - line)), Is.LessThan(6));
            Assert.That(Math.Abs(angle(run.Yaw - run.Travel)), Is.LessThan(Math.Abs(lag) + 0.5), "the lip turns his board no further off his travel");
        }

        [Test]
        public void TheDropBecomesSpeedAtTheBottom([Values(1, 3, 6)] double speed, [Values(60, 90)] double yaw)
        {
            var run = OnDeck(new PipeRun(), 1, yaw, speed, 0.2);
            double e0 = run.Energy;
            run.Ride(4, null, () => run.R.InPipe && Math.Abs(run.R.Pipe.U) < run.Pipe.Spec.Flat / 2);
            double kept = Kept(run, e0);
            Say($"{speed} m/s in at {yaw} deg: {f(run.True, 1)} m/s across the flat, {f(kept * 100, 0)}% of what the drop gives; falls {run.Falls} {run.Why}");
            Assert.That(run.R.InPipe && run.Falls == 0);
            Assert.That(kept, Is.GreaterThan(0.8));
        }

        [Test]
        public void AHopInCarriesHisSpeedDownTheWall([Values(1, 2)] double speed, [Values(60, 90)] double yaw)
        {
            var run = OnDeck(new PipeRun(), 1, yaw, speed, 0.3);
            var r = run.R;
            LandingQuality? how = null;
            r.Landed += l => how = l.Quality;
            r.JumpCharge = 0.3;
            var input = new Input { JumpHeld = true };
            double e0 = 0;
            run.Ride(4, input, () =>
            {
                if (r.OnGround && how == null) input.JumpHeld = !(input.JumpReleased = Lip(run).inside > -0.1);
                if (!r.OnGround) e0 = run.Energy;
                return how != null;
            });
            double kept = Kept(run, e0);
            Say($"{speed} m/s at {yaw} deg: {how} on {f(Math.Abs(run.Wall), 0)} deg of wall, {f(run.True, 1)} m/s on, {f(kept * 100, 0)}% of his speed, "
                + $"board {f(angle(run.Yaw - run.Travel), 1)} deg off his travel");
            Assert.That(r.InPipe && run.Falls == 0);
            Assert.That(how, Is.EqualTo(LandingQuality.Clean));
            Assert.That(Math.Abs(run.Wall), Is.GreaterThan(20), "on the wall");
            Assert.That(kept, Is.GreaterThan(0.6));
            Assert.That(Math.Abs(angle(run.Yaw - run.Travel)), Is.LessThan(6), "turned with his line");
        }

        [Test]
        public void AJumpLetGoOnTheLipIsAHopOffTheDeck()
        {
            var run = OnDeck(new PipeRun(), 1, 90, 3, 0.01);
            var r = run.R;
            r.JumpCharge = 0.5;
            run.Ride(DT, new Input { JumpReleased = true });
            double inward = Lip(run).inward;
            Say($"up at {f(r.Vz)} m/s, in at {f(inward)}");
            Assert.That(r.OnGround, Is.False);
            Assert.That(r.Vz, Is.GreaterThan(Tuning.JumpPopReal.Base));
            Assert.That(inward, Is.EqualTo(3).Within(0.3), "not pushed off the wall");
            run.Ride(DT);
            Assert.That(r.Pipe.Air, Is.Not.Null, "and in the pipe's air from there");
        }

        [TestCase("", 8)]
        [TestCase("roll=0", 3)]
        public void TooFastToRollHeFliesOut(string knobs, double speed)
        {
            var run = OnDeck(new PipeRun(knobs), 1, 90, speed, 0.2);
            var r = run.R;
            run.Ride(1, null, () => !r.OnGround);
            Assert.That(r.Pipe.Air, Is.Not.Null, "in the pipe's air");
            run.Ride(4, null, () => r.OnGround);
            Say($"{speed} m/s: down on {f(Math.Abs(run.Wall), 0)} deg of wall at {f(run.True, 1)} m/s, shock {f(r.LandingShock)}; falls {run.Falls} {run.Why}");
            Assert.That(r.InPipe && run.Falls == 0, "it hurts and he rides away");
            if (speed > 6) Assert.That(Math.Abs(run.Wall) < 5 && r.LandingShock > 0.8, "hard, in the flat");
        }

        [Test]
        public void AReleaseJustAfterHeFliesOutIsNoPop()
        {
            var run = OnDeck(new PipeRun(), 1, 90, 8, 0.2);
            var r = run.R;
            r.JumpCharge = 0.5;
            run.Ride(1, new Input { JumpHeld = true }, () => !r.OnGround);
            run.Ride(3 * DT, new Input { JumpHeld = true });
            double vz = r.Vz, inward = Lip(run).inward;
            run.Ride(DT, new Input { JumpReleased = true });
            Say($"climbs at {f(vz)} m/s before and {f(r.Vz)} after, in at {f(inward)} and {f(Lip(run).inward)}");
            Assert.That(r.Pipe.Air, Is.Not.Null);
            Assert.That(r.Vz, Is.EqualTo(vz - Tuning.G * DT).Within(1e-9), "only gravity");
            Assert.That(Lip(run).inward, Is.EqualTo(inward).Within(1e-9), "and his roll is not turned into height");
        }

        [Test]
        public void SkimmingTheCornerHeIsNotStoppedByIt()
        {
            // a step that ends a hair inside the lip, too little for the wall to have fallen away as far as he has
            var run = OnDeck(new PipeRun(), 1, 90, 3, 3 * DT - 1e-6);
            var r = run.R;
            r.OnGround = false; r.Vz = -0.05;
            run.Ride(DT);
            Say($"{f(run.True)} m/s, {(r.OnGround ? "down" : "in the air")}");
            Assert.That(run.True, Is.GreaterThan(2.9));
        }

        [Test]
        public void RidingAlongTheDeckIsAsWithNoPipe()
        {
            (double, double, double, double, double, double) Ride(bool pipe)
            {
                var run = OnDeck(new PipeRun(), 1, 0, 5, 1);
                if (!pipe) run.R.Pipes = null;
                run.Ride(2);
                var r = run.R;
                return (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Heading);
            }
            Assert.That(Ride(true), Is.EqualTo(Ride(false)));
        }

        /// <summary>Arcade reads no knob of the drop-in's: whatever it says, the ride in is the same to the bit</summary>
        [Test]
        public void ArcadeDropsInAsItDid()
        {
            (double, double, double, double, double, double) Ride(string knobs)
            {
                var run = OnDeck(new PipeRun(knobs, PipeRun.Pitch, JumpMode.Arcade), 1, 60, 3, 0.2);
                run.Ride(1);
                var r = run.R;
                return (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Heading);
            }
            Assert.That(Ride(""), Is.EqualTo(Ride("roll=0")));
        }
    }
}
