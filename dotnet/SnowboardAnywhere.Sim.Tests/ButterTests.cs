using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The stick's fore-aft on the snow, and a press turned by a trigger.</summary>
    public class ButterTests
    {
        /// <summary>weight on an end, then the trigger until the board has turned `aim` degrees</summary>
        static SwingHands Butter(double v, double end, double side, double aim, double seconds = 3, On on = On.Groomer)
        {
            bool go = true;
            return new SwingHands(v, SnowTriggers.Dig, on).Ride(seconds, s =>
            {
                s.Y = s.T > 0.2 && s.Tricks.Count == 0 ? end * 0.95 : 0;
                if (Math.Abs(s.R.Triggers.Turned) > aim * D) go = false;
                double t = go && s.T > 0.5 ? 1 : 0;
                s.L2 = side < 0 ? t : 0; s.R2 = side > 0 ? t : 0;
            });
        }

        /// <summary>the press lasts until its balance is lost, for good if he eases back as it tips over the end</summary>
        [Test]
        public void TheStickIsAPressAndItsBalance([Values(-1, 1)] int end, [Values(1, 2, 3)] int seed)
        {
            var h = new SwingHands(8, SnowTriggers.Dig, On.Groomer, PressMode.On, seed * 7.3);
            h.Ride(6, s => s.Y = s.R.PressBalance * end < 0.25 ? end : 0.5 * end);
            Assert.That((h.R.Pressing, h.R.PressDir, h.Falls.Count), Is.EqualTo((true, (double)end, 0)));
            h.Ride(0.6, s => s.Y = 0);
            Assert.That((h.R.Pressing, h.Falls.Count), Is.EqualTo((false, 0)));
        }

        [Test]
        public void AHardCarveWithTheThumbOffLevelPressesNothing([Values(-1, 1)] int side, [Values(-50, 50)] double off)
        {
            bool pressed = false;
            new SwingHands(15, SnowTriggers.Dig).Ride(3, s =>
            {
                s.X = side * Math.Cos(off * D); s.Y = Math.Sin(off * D);
                pressed |= s.R.Pressing || s.R.Triggers.Press != 0;
            });
            Assert.That(pressed, Is.False);
        }

        [Test]
        public void AFlickOfTheStickPressesNothing()
        {
            var h = new SwingHands(10, SnowTriggers.Dig) { Raw = true };
            for (int k = 0; k < 10; k++) { h.Y = 1; h.Step(); Assert.That(h.R.Triggers.Press, Is.EqualTo(0)); }
        }

        [Test]
        public void APressAndASwingComeRoundToA180([Values(-1, 1)] int end, [Values(-1, 1)] int side, [Values(4, 12, 20)] double v)
        {
            var h = Butter(v, end, side, 110);
            Assert.That(h.Tricks, Is.EqualTo(new[] { (end > 0 ? "Nose" : "Tail") + " butter 180" }));
            Assert.That((h.R.Switch, h.R.Pressing, h.R.Triggers.Buttering, h.Falls.Count), Is.EqualTo((true, false, false, 0)));
            Assert.That(Math.Abs(h.Turned), Is.LessThan(3), "he goes on the way he was going");
        }

        [Test]
        public void RoundWithTheStickStillOverItLiesFlatUntilTheStickHasBeenBack()
        {
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(2.5, s =>
            {
                s.Y = 1; s.R2 = s.T > 0.5 && s.R.Triggers.Turned < 110 * D && s.T < 1.2 ? 1 : 0;
            });
            Assert.That((h.Tricks.Count, h.R.Pressing), Is.EqualTo((1, false)));
            h.Ride(0.2, s => s.Y = 0);
            h.Ride(0.6, s => s.Y = 1);
            Assert.That(h.R.Pressing);
        }

        [Test]
        public void HeldForwardOrBackTheStickNeitherTucksNorBrakes([Values(-1, 1)] int end)
        {
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(0.5, s => s.Y = end);
            var i = h.Map.Map(h.Now, h.R);
            Assert.That((i.Tuck, i.Brake), Is.EqualTo((false, false)));
        }

        [Test]
        public void AcrossTheHillItEndsAlongHisTravel()
        {
            var h = new SwingHands(6, SnowTriggers.Dig);
            h.R.Heading = h.R.BoardYaw = 70 * D; h.R.Vx = 6 * Math.Sin(70 * D); h.R.Vy = 6 * Math.Cos(70 * D);
            h.Each = s => { s.Y = 1; s.R2 = s.T > 0.3 && s.R.Triggers.Turned < 110 * D ? 1 : 0; };
            while (h.Tricks.Count == 0 && h.T < 3) h.Step();
            Assert.That(h.Tricks.Count, Is.EqualTo(1));
            Assert.That(angle(h.Off * D * 2) / 2, Is.EqualTo(0).Within(4), "degrees off his line, which the hill has bent");
        }

        [Test]
        public void LetGoBeforeHalfWayItComesBack([Values(-1, 1)] int side)
        {
            var h = Butter(8, 1, side, 50, 1.6);
            Assert.That((h.R.Switch, h.R.Triggers.Buttering, h.Tricks.Count, h.Falls.Count), Is.EqualTo((false, false, 0, 0)));
            Assert.That(Math.Abs(h.Off), Is.LessThan(3));
        }

        [Test]
        public void HungAcrossAtSpeedItCatches() => Assert.That(Butter(25, 1, 1, 110).Falls, Is.EqualTo(new[] { FallReason.Catch }));

        [Test]
        public void TheWeightBackOnBothFeetMakesItAStop()
        {
            double last = 0, most = 0;
            bool up = false;
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(1.3, s =>
            {
                up |= s.R.Triggers.Turned > 15 * D;
                s.Y = up ? 0 : 1; s.R2 = s.T > 0.5 ? 0.73 : 0;
                most = Math.Max(most, Math.Abs(angle((s.Off - last) * D))); last = s.Off;
            });
            Assert.That((h.R.Triggers.Buttering, h.R.Triggers.Swung, h.Falls.Count), Is.EqualTo((false, true, 0)));
            Assert.That(h.Off, Is.EqualTo(84).Within(2));
            Assert.That(most, Is.LessThan(16), "degrees in one frame");
        }

        [Test]
        public void SwitchedToTodaysTriggersMidButterThrowsNobody([Values] SnowTriggers to, [Values(40, 80, 130)] double at)
        {
            var h = new SwingHands(8, SnowTriggers.Dig) { Each = s => { s.Y = 1; s.R2 = s.T > 0.5 ? 1 : 0; } };
            while (h.R.Triggers.Turned < at * D && h.T < 3) h.Step();
            Assert.That(h.R.Triggers.Buttering);
            h.R.SnowTriggers = to;
            // the board has no front: a half turn is the same board
            double Board() => h.Off * D * 2;
            double last = Board(), most = 0;
            h.Ride(1, s => { most = Math.Max(most, Math.Abs(angle(Board() - last)) / 2); last = Board(); if (s.T > 0) { s.Y = 0; s.R2 = 0; } });
            Assert.That(most, Is.LessThan(18), "degrees in one frame");
            Assert.That((h.Falls.Count, h.R.Triggers.Buttering), Is.EqualTo((0, false)));
        }

        [Test]
        public void OffALipItsTurnIsTheStartOfASpin()
        {
            var h = new SwingHands(8, SnowTriggers.Dig) { Each = s => { s.Y = 1; s.R2 = s.T > 0.5 ? 1 : 0; } };
            while (h.R.Triggers.Turned < 60 * D && h.T < 3) h.Step();
            double yaw = h.R.BoardYaw;
            h.R.Vz += 4; h.R.OnGround = false; h.R.FlipLoaded = true;
            h.Step();
            Assert.That(h.R.Triggers.Buttering, Is.False);
            Assert.That(h.R.Spin, Is.GreaterThan(55 * D));
            Assert.That(angle(h.R.BoardYaw - yaw), Is.EqualTo(0).Within(8), "the board where it was");
            h.Ride(0.3);
            Assert.That(h.R.Flip, Is.EqualTo(0), "the press he rode off with is not a flip");
        }

        [Test]
        public void TheShouldersPressAsTheyDid([Values(-1, 1)] int end)
        {
            var h = new SwingHands(8, SnowTriggers.Dig);
            h.Ride(1, s => { if (end > 0) s.Now.PressNose = 1; else s.Now.PressTail = 1; });
            Assert.That((h.R.Pressing, h.R.PressDir), Is.EqualTo((true, (double)end)));
        }
    }
}
