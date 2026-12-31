using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The hands given out a sim step at a time: which step a press lands on, and what happens to a tap no frame saw.</summary>
    public sealed class StepHandsTests
    {
        const float Press = 0.3f;
        static readonly RideSnapshot Up = default, Jump = new RideSnapshot { Jump = 1 };

        /// <summary>frame 1 read at 0 s with nothing held, its step taken</summary>
        static StepHands AtRest()
        {
            var h = new StepHands();
            h.Frame(1, 0, Up);
            h.Step(1, Press);
            return h;
        }

        static float[] Jumps(StepHands h, int steps) =>
            Enumerable.Range(1, steps).Select(i => h.Step(i == steps ? 1 : (double)i / steps, Press).Jump).ToArray();

        [Test]
        public void APressLandsOnTheStepItFellIn()
        {
            var h = AtRest();
            h.Changed(0.018, Jump);
            h.Frame(2, 0.033, Jump);
            Assert.That(Jumps(h, 4), Is.EqualTo(new float[] { 0, 0, 1, 1 }), "18 ms into a frame of four 8.25 ms steps");
        }

        [Test]
        public void ATapShorterThanAStepIsOneStepHeldThenUp()
        {
            var h = AtRest();
            h.Changed(0.018, Jump);
            h.Changed(0.020, Up);
            h.Frame(2, 0.033, Up);
            Assert.That(Jumps(h, 4), Is.EqualTo(new float[] { 0, 0, 1, 0 }));
        }

        [Test]
        public void AFrameWithNoStepKeepsItsTapForTheNext()
        {
            var h = AtRest();
            h.Changed(0.001, Jump);
            h.Changed(0.002, Up);
            h.Frame(2, 0.004, Up);
            h.Frame(3, 0.008, Up);
            Assert.That(Jumps(h, 1), Is.EqualTo(new float[] { 1 }));
            h.Frame(4, 0.016, Up);
            Assert.That(Jumps(h, 1), Is.EqualTo(new float[] { 0 }), "and it is spent");
        }

        [Test]
        public void AHitchSpreadsWhatTheHandsDidOverItsSteps()
        {
            var h = AtRest();
            h.Changed(0.3, Jump);
            h.Changed(0.6, Up);
            h.Frame(2, 1.2, Up);
            Assert.That(Jumps(h, 12), Is.EqualTo(new float[] { 0, 0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 }), "0.1 s of steps for 1.2 s of hands");
        }

        [Test]
        public void ATapInAHitchAfterAFrameWithNoStepIsKept()
        {
            var h = AtRest();
            h.Frame(2, 0.004, Up); // too short for a step
            h.Changed(0.05, Jump);
            h.Changed(0.09, Up);
            h.Frame(3, 0.204, Up);
            Assert.That(Jumps(h, 12).Max(), Is.EqualTo(1));
        }

        [Test]
        public void WhatWasPressedInAMenuIsNotForTheRide()
        {
            var h = AtRest();
            Assert.That((h.Away(2), h.Away(3)), Is.EqualTo((false, true)), "a frame the ride did not read");
            h.Changed(0.01, Jump);
            h.Changed(0.02, Up);
            h.Frame(9, 0.1, Up);
            Assert.That(Jumps(h, 2), Is.EqualTo(new float[] { 0, 0 }));
        }

        [Test]
        public void WhatWasPressedInALongHoldIsNotForTheRide()
        {
            var h = AtRest();
            h.Frame(2, 0.01, Up);
            h.Changed(0.02, Jump);
            h.Changed(0.03, Up);
            for (int f = 3; f < 60; f++) h.Frame(f, f * 0.01, Up); // read every frame, never a step
            Assert.That(Jumps(h, 2), Is.EqualTo(new float[] { 0, 0 }));
        }

        [Test]
        public void TheLastStepHasTheHandsAsTheyAreNow()
        {
            var h = AtRest();
            // no event told of it: a stick the pad only reports when read
            h.Frame(2, 0.016, new RideSnapshot { StickX = 0.7f, Tuck = 1 });
            Assert.That(h.Step(0.5, Press).StickX, Is.EqualTo(0));
            var last = h.Step(1, Press);
            Assert.That((last.StickX, last.Tuck), Is.EqualTo((0.7f, 1f)));
        }

        [Test]
        public void OnlyWhatCountsAsDownIsATap()
        {
            var h = AtRest();
            h.Changed(0.001, new RideSnapshot { Brake = 0.2f, StickX = 1 });
            h.Changed(0.002, Up);
            h.Frame(2, 0.008, Up);
            var s = h.Step(1, Press);
            Assert.That((s.Brake, s.StickX), Is.EqualTo((0f, 0f)), "a finger resting on a trigger, and a stick, are read as they are");
        }

        [Test]
        public void ATapOfAKeyIsStillAKeys()
        {
            var h = AtRest();
            h.Changed(0.001, new RideSnapshot { AcrossLeft = 1, AcrossKey = true });
            h.Changed(0.002, Up);
            h.Frame(2, 0.008, Up);
            var s = h.Step(1, Press);
            Assert.That((s.AcrossLeft, s.AcrossKey), Is.EqualTo((1f, true)));
        }

        /// <summary>every button's tap is kept: a slot added to the snapshot and forgotten here fails</summary>
        [Test]
        public void EveryButtonsTapIsKept()
        {
            foreach (var f in typeof(RideSnapshot).GetFields().Where(f => f.FieldType == typeof(float) && !f.Name.StartsWith("Stick")))
            {
                var h = AtRest();
                object down = default(RideSnapshot);
                f.SetValue(down, 1f);
                h.Changed(0.001, (RideSnapshot)down);
                h.Changed(0.002, Up);
                h.Frame(2, 0.008, Up);
                Assert.That(f.GetValue(h.Step(1, Press)), Is.EqualTo(1f), f.Name);
            }
        }
    }
}
