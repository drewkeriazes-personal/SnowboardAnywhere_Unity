using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.GameplayWorld;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The ride's fixed clock at the frames that trip one: a hitch, a frame too short to hold a step, a board press on
    /// either, a lift that lets him off mid-frame, and a rider held while the chase goes on. And what is drawn between steps.
    /// </summary>
    public class RideStepsTests
    {
        static readonly LiftLine Chair = LIFTS[0];
        /// <summary>240 fps: every other frame has no step</summary>
        const double Half = Tuning.Step / 2;
        static readonly double PerStep = Chair.speed * LiftRide.RIDE_SPEEDUP * Tuning.Step;

        Rider _rider;
        RideSteps _clock;
        LiftRide _lift;
        int _stepped;
        readonly Input _input = new Input();

        [SetUp]
        public void AtTheChair()
        {
            _rider = new Rider(ground, null);
            _rider.Reset(Chair.bottom[0], Chair.bottom[1], Math.PI);
            _lift = new LiftRide(ground, features().Buildings, network, blocked);
            _clock = new RideSteps(_rider) { Lift = _lift };
            _stepped = 0;
            _clock.Stepped += () => _stepped++;
        }

        void Ride(double dt, bool e = false) => _clock.Ride(dt, _input, e);

        void Board()
        {
            Ride(Tuning.Step, e: true);
            Assert.That(_clock.OnLift, "boarded");
        }

        (double x, double y, double z) Drawn()
        {
            _rider.ApplyRenderPose();
            try { return (_rider.X, _rider.Y, _rider.Z); }
            finally { _rider.RestoreSimPose(); }
        }

        [Test]
        public void AHitchDropsTimeAndAFrameOfNoTimeTakesNoStep()
        {
            Ride(5);
            Assert.That(_stepped, Is.EqualTo(12), "0.1 s at most");
            foreach (double dt in new[] { 0, -1, double.NaN }) Ride(dt);
            Assert.That(_stepped, Is.EqualTo(12));
            Ride(1.0 / 30);
            Assert.That(_stepped, Is.EqualTo(16), "and the clock still runs after them");
        }

        [Test]
        public void ABoardPressOnAFrameWithNoStepWaitsForTheNext()
        {
            Ride(Half, e: true);
            Assert.That((_stepped, _clock.OnLift), Is.EqualTo((0, false)));
            Ride(Half);
            Assert.That((_stepped, _clock.OnLift), Is.EqualTo((1, true)));
            Ride(Half);
            Assert.That(_clock.OnLift, "a frame with no step keeps him on the lift");
        }

        [Test]
        public void ABoardPressCountsOnceHoweverManyStepsTheFrameHas()
        {
            Ride(1.0 / 30, e: true);
            Assert.That(_clock.OnLift, "boarded, not boarded and skipped to the top");
            Assert.That(_lift.up, Is.EqualTo(3 * PerStep).Within(1e-9), "and carried by the frame's other steps");
        }

        [Test]
        public void TheHandsAreReadAheadOfEachStepOverTheWholeFrame()
        {
            var shares = new List<double>();
            _clock.Reading = shares.Add;
            foreach (double dt in new[] { 1.0 / 30, Half, Tuning.Step, 0.1 })
            {
                shares.Clear();
                int before = _stepped;
                Ride(dt);
                Assert.That(shares.Count, Is.EqualTo(_stepped - before), "once a step");
                for (int i = 0; i < shares.Count; i++) Assert.That(shares[i], Is.EqualTo((i + 1.0) / shares.Count).Within(1e-9));
                if (shares.Count > 0) Assert.That(shares.Last(), Is.EqualTo(1), "the last has the hands as they are now");
            }
            shares.Clear();
            _clock.Hold(0.1);
            _clock.Carry(0.1);
            Assert.That(shares, Is.Empty, "held or behind the map nobody asks");
        }

        [Test]
        public void AReleaseIsTakenOnceWithALogToo()
        {
            _clock.Log = new RunLog(_rider);
            _input.JumpReleased = true;
            Ride(1.0 / 30);
            Assert.That(_input.JumpReleased, Is.False, "the step cleared it, as with no log");
            Assert.That(_clock.Log.Parts.Single().Steps.Count, Is.EqualTo(4));
        }

        [TestCase("map")]
        [TestCase("held")]
        [TestCase("placed")]
        public void AWaitingPressGoesWithTheFrameItWasMadeFor(string then)
        {
            Ride(Half, e: true);
            if (then == "map") _clock.Carry(Half);
            else if (then == "held") _clock.Hold(Half);
            else _clock.Clear();
            Ride(Tuning.Step);
            Assert.That(_clock.OnLift, Is.False);
        }

        [Test]
        public void OffTheLiftMidFrameHeRidesTheRestOfIt()
        {
            Board();
            _lift.up = network.rideLength(Chair) - 1.5 * PerStep;
            Ride(1.0 / 30);
            Assert.That(_clock.OnLift, Is.False, "off on the second step");
            Assert.That(_rider.Steps, Is.EqualTo(3), "and he takes that one and the two after it");
        }

        [Test]
        public void ATowerPassedOnTheFramesFirstStepIsHeardOnce()
        {
            Board();
            _lift.up = Chair.towerUp[0] - LiftLine.LOAD_OFFSET - PerStep / 2;
            Ride(1.0 / 30);
            Assert.That(_lift.passedTower, Is.False, "the last step passed none");
            Assert.That(_clock.TowerPassed);
            Ride(Half);
            Assert.That(_clock.TowerPassed, Is.False, "a frame with no step does not repeat it");
        }

        [Test]
        public void HeldTheChaseStepsOnAndHeDoesNot()
        {
            Board();
            double up = _lift.up;
            _clock.Hold(1.0 / 30);
            Assert.That((_stepped, _clock.OnLift, _lift.riding, _lift.up), Is.EqualTo((5, false, true, up)));
            Ride(Tuning.Step);
            Assert.That(_clock.OnLift, "and the chair waited for him");
        }

        [Test]
        public void HaltedHeTakesNoMoreOfTheFramesSteps()
        {
            void Catch() { if (_stepped == 2) _clock.Halt(); }
            _clock.Stepped += Catch;
            Ride(1.0 / 30);
            Assert.That((_rider.Steps, _stepped), Is.EqualTo((2, 4)));
            Ride(1.0 / 30);
            Assert.That(_rider.Steps, Is.EqualTo(6), "the next frame is his again");
        }

        [Test]
        public void SeatedHeIsDrawnBetweenTheLastTwoSteps()
        {
            Board();
            Ride(Tuning.Step);
            double y0 = _rider.Y, up0 = _lift.up, cable0 = _lift.cableY;
            Ride(Tuning.Step + Half);
            Assert.That(_clock.Alpha, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(Drawn().y, Is.EqualTo((y0 + _rider.Y) / 2).Within(1e-9));
            Assert.That(_lift.upAt(_clock.Alpha), Is.EqualTo((up0 + _lift.up) / 2).Within(1e-9));
            Assert.That(_lift.cableAt(_clock.Alpha), Is.EqualTo((cable0 + _lift.cableY) / 2).Within(1e-9));
        }

        [Test]
        public void SittingDownAndSteppingOffAreNotDrawnAsASlide()
        {
            Ride(Tuning.Step + Half, e: true);
            Assert.That(Drawn(), Is.EqualTo((_rider.X, _rider.Y, _rider.Z)), "in the seat at once");
            Assert.That(_lift.cableAt(_clock.Alpha), Is.EqualTo(_lift.cableY));
            Ride(Half, e: true);
            Ride(Half);
            Assert.That(_clock.OnLift, Is.False, "skipped to the top");
            Assert.That(Geom2D.Length(Drawn().x - _rider.X, Drawn().y - _rider.Y), Is.LessThan(0.1), "not half way down the line");
        }

        [Test]
        public void StandingStillHeIsDrawnStandingStill()
        {
            _lift = _clock.Lift = null;
            _rider.Vy = 10;
            Ride(1.0 / 30);
            _clock.Carry(Tuning.Step + Half);
            Assert.That(Drawn(), Is.EqualTo((_rider.X, _rider.Y, _rider.Z)), "behind the map");
            _clock.Hold(Tuning.Step);
            Assert.That(Drawn(), Is.EqualTo((_rider.X, _rider.Y, _rider.Z)), "held");
        }
    }
}
