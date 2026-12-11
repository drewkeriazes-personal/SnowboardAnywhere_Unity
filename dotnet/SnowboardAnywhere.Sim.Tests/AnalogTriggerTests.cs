using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tuning;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The brake and tuck depths (trigger travel, 0..1) on exact planes: a part brake swings the board part way and
    /// scrubs speed, a part tuck drags between standing and a full tuck, and a depth of 1 rides as the booleans alone.
    /// </summary>
    public class AnalogTriggerTests
    {
        static Input Braking(double depth) => new Input { Brake = true, BrakeDepth = depth };
        static Input Tucking(double depth) => new Input { Tuck = true, TuckDepth = depth };

        static Rider Ride(Rider r, double seconds, Input input)
        {
            for (int i = (int)Math.Round(seconds / DT); i > 0; i--) r.Update(DT, input);
            return r;
        }

        static void AssertSameRide(Rider a, Rider b, string what)
        {
            Assert.That((a.X, a.Y, a.Vx, a.Vy, a.Heading, a.BoardYaw, a.BrakeAmt, a.BrakeSide),
                Is.EqualTo((b.X, b.Y, b.Vx, b.Vy, b.Heading, b.BoardYaw, b.BrakeAmt, b.BrakeSide)), what);
        }

        static double TimeToStop(Rider r, Input input)
        {
            double t = 0;
            do { r.Update(DT, input); t += DT; } while (r.Speed >= 0.3 && t < 10); // Speed is set by the first step
            return t;
        }

        [Test]
        public void HalfBrakeScrubsWithoutAFullStop()
        {
            double fullStop = TimeToStop(brakeStart(15, 10), Braking(1));
            Rider half = brakeStart(15, 10), coasting = brakeStart(15, 10);
            double swung = 0;
            for (double t = 0; t < fullStop; t += DT)
            {
                half.Update(DT, Braking(0.5)); coasting.Update(DT, input());
                swung = Math.Max(swung, half.BrakeAmt);
            }
            check("a half brake swings the board half way and no further", half.BrakeAmt == 0.5 && swung == 0.5,
                $"brake amount {f(half.BrakeAmt)}, peak {f(swung, 3)}");
            check("a half brake scrubs speed", half.Speed < coasting.Speed - 2,
                $"{f(half.Speed, 1)} m/s against {f(coasting.Speed, 1)} coasting");
            check("a half brake is still riding where a full one has stopped", half.Speed > 5,
                $"{f(half.Speed, 1)} m/s at {f(fullStop)} s");
        }

        [Test]
        public void FullBrakeIsTodaysHockeyStop()
        {
            var today = Ride(brakeStart(15, 10), 2, new Input { Brake = true });
            AssertSameRide(Ride(brakeStart(15, 10), 2, Braking(3)), today, "a depth over 1 is a full brake");
        }

        [Test]
        public void EasingOffTheTriggerSwingsPartWayBack()
        {
            var r = Ride(brakeStart(15, 15), 0.5, Braking(1));
            Assert.That(r.BrakeAmt, Is.EqualTo(1));
            r.Update(DT, Braking(0.5));
            Assert.That(r.BrakeAmt, Is.EqualTo(1 - DT / SwingOut).Within(1e-12), "it eases off at the release rate, not at once");
            Ride(r, SwingOut, Braking(0.5));
            Assert.That(r.BrakeAmt, Is.EqualTo(0.5), "and stops at the new depth");
            Assert.That(r.BrakeSide, Is.Not.Zero, "still braking on the same side");
        }

        [Test]
        public void HalfBrakeReleasesClean()
        {
            var r = Ride(brakeStart(15, 15), 0.5, Braking(0.5));
            Ride(r, 0.5, input());
            check("the board swings back onto the heading after a half brake",
                r.BrakeAmt == 0 && r.BrakeSide == 0 && r.BoardYaw == r.Heading && r.Speed > 5,
                $"amount {f(r.BrakeAmt)}, side {r.BrakeSide}, {f(r.Speed, 1)} m/s");
        }

        [Test]
        public void ZeroDepthBrakeIsNoBrake()
        {
            var r = Ride(brakeStart(15, 10), 1, Braking(0));
            Assert.That(r.BrakeSide, Is.Zero, "no stance picked");
            AssertSameRide(r, Ride(brakeStart(15, 10), 1, input()), "a held brake at depth 0 rides as no brake");
        }

        [Test]
        public void HalfPloughSlowsLessThanAFullOne()
        {
            Rider Skier(Input input) => Ride(brakeStart(5, 3, 0, Discipline.Ski), 1, input);
            Rider none = Skier(input()), half = Skier(Braking(0.5)), full = Skier(Braking(1));
            check("the skier snowploughs", half.BrakeGamma == 0 && full.BrakeGamma == 0, "");
            check("a half snowplough slows between none and a full one", full.Speed < half.Speed - 0.1 && half.Speed < none.Speed - 0.1,
                $"{f(full.Speed)} m/s full, {f(half.Speed)} half, {f(none.Speed)} none");
        }

        /// <summary>the speed left after one step at 30 m/s on the flat, squatting first when asked</summary>
        static double SpeedAfterAStep(Input input, bool squat = false)
        {
            var r = brakeStart(0, 30);
            if (squat) { Ride(r, 1, new Input { Squat = true }); r.Vx = 0; r.Vy = 30; }
            input.Squat = squat;
            r.Update(DT, input);
            return r.Speed;
        }

        [Test]
        public void HalfTuckDragIsHalfWay()
        {
            double standing = SpeedAfterAStep(input()), half = SpeedAfterAStep(Tucking(0.5)), full = SpeedAfterAStep(Tucking(1));
            check("a tuck loses less speed than standing", full > standing + 0.01, $"{f(full, 4)} against {f(standing, 4)} m/s");
            check("a half tuck's drag is midway between standing and a full tuck", Math.Abs((half - standing) - (full - half)) < 1e-9,
                $"{f(half, 4)} m/s between {f(standing, 4)} and {f(full, 4)}");
        }

        [Test]
        public void FullTuckIsTodaysTuck()
        {
            var today = Ride(brakeStart(15, 10), 2, new Input { Tuck = true });
            AssertSameRide(Ride(brakeStart(15, 10), 2, Tucking(5)), today, "a depth over 1 is a full tuck");
            Assert.That(SpeedAfterAStep(Tucking(-1)), Is.EqualTo(SpeedAfterAStep(input())), "a depth under 0 drags as standing");
            Assert.That(SpeedAfterAStep(Tucking(double.NaN)), Is.EqualTo(SpeedAfterAStep(input())), "a NaN depth drags as standing");
        }

        [Test]
        public void LightTuckNeverAddsDragToASquat()
        {
            double squat = SpeedAfterAStep(input(), true), light = SpeedAfterAStep(Tucking(0.1), true);
            double deep = SpeedAfterAStep(Tucking(0.6), true);
            check("a light tuck under a squat keeps the squat's drag", light == squat, $"{f(light, 5)} against {f(squat, 5)} m/s");
            check("a tuck deeper than the squat cuts the drag further", deep > squat, $"{f(deep, 5)} against {f(squat, 5)} m/s");
        }
    }
}
