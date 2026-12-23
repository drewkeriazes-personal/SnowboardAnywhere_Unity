using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What a pull means: the finger's own limits, what he is after by how it moves, and the stick held with it.</summary>
    public class PullTests
    {
        static readonly SnowTriggers[] Both = { SnowTriggers.Swing, SnowTriggers.Dig };

        [Test]
        public void ATrembleMovesNothingAndARealMoveIsNotLate()
        {
            double d = Finger.Depth(0, 0.5), first = d;
            for (int k = 0; k < 50; k++) d = Finger.Depth(d, 0.5 + (k % 2 == 0 ? 0.006 : -0.006));
            Assert.That(d, Is.EqualTo(first));
            Assert.That(Finger.Depth(d, 0.7), Is.EqualTo(0.7 / 0.97).Within(0.01), "in one step");
            Assert.That(Finger.Depth(0, 0.004), Is.GreaterThan(0), "the first touch");
            Assert.That(Finger.Depth(0.9, 0.98), Is.EqualTo(1), "a pad that never reads 1");
        }

        static double Braking(SwingHands h)
        {
            double v = h.R.Speed;
            h.Ride(DT);
            return (v - h.R.Speed) / DT;
        }

        [Test]
        public void WorkingTheTopOfThePullMovesTheBiteAndNotTheBoard([ValueSource(nameof(Both))] SnowTriggers how)
        {
            double At(double depth) => Braking(new SwingHands(25, how).Ride(0.8, s => s.R2 = s.T < 0.5 ? 0.8 : depth));
            var steps = new[] { 0.8, 0.85, 0.9, 0.95, 1 }.Select(At).ToArray();
            for (int k = 1; k < steps.Length; k++)
                Assert.That(steps[k] - steps[k - 1], Is.GreaterThan(0.12 * (steps[4] - steps[0])), $"every bit counts, step {k}");
            Assert.That(steps[4], Is.GreaterThan(1.5 * steps[0]));

            var h = new SwingHands(28, how).Ride(0.7, s => s.R2 = 0.8);
            double least = 99, most = 0, left = 99, right = 0;
            for (int k = 0; k < 90; k++)
            {
                h.R2 = 0.87 - 0.12 * Math.Cos(2 * Math.PI * 3 * k * DT); h.Each = null;
                double b = Braking(h);
                least = Math.Min(least, b); most = Math.Max(most, b);
                left = Math.Min(left, h.Off); right = Math.Max(right, h.Off);
            }
            Assert.That(most - least, Is.GreaterThan(0.7 * (steps[4] - steps[0])), "pulsed three times a second");
            Assert.That(right - left, Is.LessThan(1), "eased to 75% the board stays across");
        }

        [Test]
        public void EasedPastTheTopTheBoardComesBackWithTheFinger()
        {
            var h = new SwingHands(20, SnowTriggers.Dig).Ride(1.2, s => s.R2 = s.T < 0.5 ? 0.9 : 0.5);
            Assert.That(h.Off, Is.EqualTo(new SwingHands(20, SnowTriggers.Dig).Ride(1.2, s => s.R2 = 0.5).Off).Within(2.5));
        }

        /// <summary>the finger down for `held` s: how far the board went, and where it was `after` s</summary>
        static (double most, double last, SwingHands h) Flick(SnowTriggers how, double held, double after, double depth = 1, Action<SwingHands> and = null)
        {
            double most = 0;
            var h = new SwingHands(15, how).Ride(after, s =>
            {
                s.R2 = s.T < held ? depth : 0;
                and?.Invoke(s);
                most = Math.Max(most, s.Off);
            });
            return (most, h.Off, h);
        }

        [Test]
        public void ThrownInAndLetGoIsAWholeSpeedCheck([ValueSource(nameof(Both))] SnowTriggers how)
        {
            var (most, last, h) = Flick(how, 0.13, 0.75);
            Assert.That(most, Is.InRange(40, 60), "out");
            Assert.That(last, Is.EqualTo(0).Within(0.5), "and back in line");
            double lost = new SwingHands(15, how).Ride(0.75).R.Speed - h.R.Speed;
            Assert.That(lost, Is.InRange(0.3, 1.5), "it costs some speed, not much");
            Assert.That(Flick(how, 0.13, 0.75, 0.3).most, Is.LessThan(20), "a light touch is only that");
        }

        [Test]
        public void ASpeedCheckGivesWayToWhatHeDoesNext()
        {
            var other = new SwingHands(15, SnowTriggers.Dig).Ride(0.65, s => { s.R2 = s.T < 0.13 ? 1 : 0; s.L2 = s.T > 0.2 ? 0.8 : 0; });
            Assert.That(other.Off, Is.LessThan(-60), "the other side");
            double jumped = Flick(SnowTriggers.Dig, 0.13, 0.4, and: s => s.Now.Jump = s.T > 0.16 ? 1 : 0).most;
            Assert.That(jumped, Is.LessThan(30), "a jump");
            Assert.That(Flick(SnowTriggers.Dig, 0.13, 1.2, and: s => { if (s.T > 0.5) s.R2 = 0.2; }).last, Is.EqualTo(8).Within(2), "a light squeeze after it");
        }

        [Test]
        public void TheSamePullInTheSamePlaceIsAlwaysAnsweredTheSame()
        {
            double[] After(double before)
            {
                var h = new SwingHands(15, SnowTriggers.Dig).Ride(3, s => { s.R2 = s.T < before ? 1 : 0; });
                h.R.Vy = 15; h.R.Vx = 0; h.R.Heading = h.R.BoardYaw = h.R.TravelYaw = 0; h.R.SquareBoard();
                var off = new double[60];
                for (int k = 0; k < 60; k++) { h.Each = null; h.R2 = 0.9; h.Step(); off[k] = h.Off; }
                return off;
            }
            Assert.That(After(0.13), Is.EqualTo(After(0)).Within(0.3), "whatever he did before");
        }

        [Test]
        public void HeSwingsSlowerTheFasterHeGoes()
        {
            double At(double v) => new SwingHands(v, SnowTriggers.Dig).Ride(0.3, s => s.R2 = 0.8).Off;
            Assert.That(At(5), Is.GreaterThan(At(25) + 3));
        }

        [Test]
        public void ABoardThrownAcrossACarveAlwaysCostsMoreThanTheCarve([ValueSource(nameof(Both))] SnowTriggers how, [Values(10, 15, 20, 25)] double v)
        {
            double After(double pull) =>
                new SwingHands(v, how).Ride(2, s => { s.X = 1; s.L2 = s.T > 1 ? pull : 0; }).R.Speed;
            double carve = After(0), last = carve;
            foreach (double pull in new[] { 0.3, 0.5, 0.8, 1 })
            {
                double now = After(pull);
                Assert.That(now, Is.LessThan(last), $"{pull}: the deeper the more");
                if (pull >= 0.5) Assert.That(now, Is.LessThan(carve - 1), $"{pull}: clearly more than the carve");
                last = now;
            }
        }

        [Test]
        public void TheBiteFollowsHisAnklesOnceTheEdgeHasSet()
        {
            var h = new SwingHands(25, SnowTriggers.Dig).Ride(0.7, s => s.R2 = 0.8);
            h.Each = null; h.R2 = 1; h.Ride(0.08);
            double soon = Braking(h);
            h.Ride(0.4);
            Assert.That(soon, Is.GreaterThan(0.9 * Braking(h)), "not built up again");
        }

        /// <summary>
        /// the stick hard over and a trigger, on each snow at each speed: his line goes the stick's way, further than half the plain
        /// turn even against it and further than it with the board thrown in
        /// </summary>
        [Test]
        public void TheStickAndATriggerAddUp([Values(5, 10, 15, 25)] double v, [Values(0, 1, 2)] int on, [Values(0.5, 1)] double stick)
        {
            double Turned(double pull, double side)
            {
                double most = 0;
                var h = new SwingHands(v, SnowTriggers.Dig, (On)on).Ride(1.3, s =>
                {
                    s.X = s.T > 0.2 ? stick : 0;
                    double p = s.T > 0.4 ? pull : 0;
                    s.R2 = side > 0 ? p : 0; s.L2 = side < 0 ? p : 0;
                    if (s.R.Speed > 1.5) most = Math.Max(most, s.Turned);
                });
                Assert.That(h.Falls, Is.Empty);
                return most;
            }
            double alone = Turned(0, 1);
            foreach (double pull in new[] { 0.3, 0.5, 0.8 })
            {
                Assert.That(Turned(pull, 1), Is.GreaterThan((v < 10 ? 0.8 : 0.93) * alone), $"into it, {pull}");
                // at walking pace a drift's scrub all but stops him, so the board has less way to come round
                Assert.That(Turned(pull, -1), Is.GreaterThan((v < 10 ? 0.45 : 0.5) * alone), $"a drift, {pull}");
            }
            if (v >= 10 && !(on == 1 && v == 25)) Assert.That(Turned(1, 1), Is.GreaterThan(alone), "dug in");
            if (v >= 10) Assert.That(Turned(1, -1), Is.GreaterThan(0.5 * alone), "dug in against it");
        }
    }
}
