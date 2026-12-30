using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The edge as it bites in the spin: how soon, and the side it pulls him to.</summary>
    public partial class SnowSpinTests
    {
        /// <summary>
        /// O held and the board brought `at` degrees round, the trigger up in time for it to stop there, the stick back `how` all the
        /// while; he is as he was when the trigger went up
        /// </summary>
        static SwingHands Held(double v, double at, double how, double side = 1, SpinBite bite = SpinBite.Quick,
            double slope = SwingHands.Slope, On on = On.Groomer, string knobs = null)
        {
            var h = new SwingHands(v, SnowTriggers.Dig, on, slope: slope);
            h.R.SpinBite = bite;
            h.R.SpinTune = SpinTune.Parse(knobs, JumpMode.Real);
            bool up = false;
            h.Each = s =>
            {
                up |= Math.Abs(s.R.Triggers.Turned) / D > at - 28;
                s.Now.Skate = 1; Pull(s, side, up ? 0 : 1); s.Y = -how;
            };
            while (!up) h.Step();
            return h;
        }

        [Test]
        public void AtAnAngleTheBitePullsHimToTheEndThatLeads([Values(8, 12)] double v, [Values] SpinBite bite)
        {
            foreach (double side in new[] { 1.0, -1 })
            {
                var h = Held(v, 45, 1, side, bite);
                double fast = 0, was = h.Turned;
                string row = "";
                for (int i = 1; i <= 8; i++)
                {
                    h.Ride(0.25);
                    fast = Math.Max(fast, Math.Abs(h.Turned - was) / 0.25);
                    was = h.Turned;
                    if (i % 4 == 0) row += $", after {i / 4} s {h.Turned:F0} deg at {h.R.Speed:F1} m/s";
                    if (i == 4) Assert.That(h.Turned * side, Is.GreaterThan(18), "off to that side");
                }
                TestContext.WriteLine($"held at 45, {v} m/s {bite}: up to {fast:F0} deg/s{row}");
                Assert.That(h.Falls, Is.Empty);
                Assert.That(h.R.X * side, Is.GreaterThan(3));
                Assert.That(h.Turned, Is.EqualTo(-Held(v, 45, 1, -side, bite).Ride(2).Turned).Within(1), "the other way the mirror of it");
            }
        }

        /// <summary>past square his tail leads, so the pull is to the other side</summary>
        [Test]
        public void PastSquareItPullsTheOtherWay([Values(-1, 1)] int side)
        {
            var h = Held(12, 135, 1, side);
            double from = h.Turned;
            Assert.That((h.Ride(0.8).Turned - from) * side, Is.LessThan(-10));
        }

        [Test]
        public void HeIsPulledQuickerTheHarderItBites([Values(45, 65)] double at)
        {
            double After(double how, string knobs = null) => Held(10, at, how, knobs: knobs).Ride(0.8).Turned;
            double light = After(0.3), some = After(0.6), full = After(1);
            TestContext.WriteLine($"10 m/s at {at}, 0.8 s: {light:F0}, {some:F0}, {full:F0} deg, with no pull {After(1, "pull=0"):F0}");
            Assert.That(light, Is.LessThan(6), "a smear hardly turns him");
            Assert.That(some, Is.GreaterThan(light + 3));
            Assert.That(full, Is.GreaterThan(some + 3));
        }

        /// <summary>biting, the edge no longer carves him round as well</summary>
        [Test]
        public void TheEdgeBendsHisLineOnce()
        {
            var h = Held(10, 45, 1, knobs: "pull=0").Ride(0.2);
            double from = h.Turned;
            TestContext.WriteLine($"m/s held at 45, no pull: {h.Ride(0.6).Turned - from:F2} deg in 0.6 s");
            Assert.That(h.Turned - from, Is.LessThan(2.5));
        }

        /// <summary>what is left of him square across is the turn he had as the board came through 45 degrees</summary>
        [Test]
        public void SquareAcrossItOnlyStopsHim([Values(84, 90, 96)] double at, [Values] SpinBite bite, [Values(-1, 1)] int side)
        {
            var h = Held(12, at, 1, side, bite).Ride(0.25);
            double from = h.Turned;
            h.Ride(0.5);
            Assert.That(h.Turned, Is.EqualTo(from).Within(4));
            Assert.That(h.R.Speed, Is.LessThan(5));
        }

        [Test]
        public void QuickGrabsSoonerThanSoftAndComesToTheSame([Values(8, 12)] double v)
        {
            SwingHands After(SpinBite bite, double how, double seconds) => Held(v, 90, how, bite: bite).Ride(seconds);
            double Lost(double seconds) => After(SpinBite.Soft, 1, seconds).R.Speed - After(SpinBite.Quick, 1, seconds).R.Speed;
            var (quick, soft) = (After(SpinBite.Quick, 1, 0.05).R, After(SpinBite.Soft, 1, 0.05).R);
            TestContext.WriteLine($"{v} m/s, board nearly across: {quick.BrakeAcc:F1} against {soft.BrakeAcc:F1} m/s^2; {Lost(0.25):F1} m/s slower "
                + $"0.25 s on");
            Assert.That(quick.BrakeAcc, Is.GreaterThan(1.2 * soft.BrakeAcc));
            Assert.That(Lost(0.25), Is.GreaterThan(0.3));
            (quick, soft) = (After(SpinBite.Quick, 0.4, 1).R, After(SpinBite.Soft, 0.4, 1).R);
            Assert.That(quick.BrakeAcc, Is.EqualTo(soft.BrakeAcc).Within(0.02 * soft.BrakeAcc), "across a while it is one bite");
        }

        /// <summary>with O let go it is the brake's own time either way, and the knob is Quick's</summary>
        [Test]
        public void TheLoadIsQuicksAndOnlyWithOHeld()
        {
            double Loads(SpinBite bite, bool held, string knobs = null)
            {
                var h = Held(12, 90, 0.35, bite: bite, knobs: knobs).Ride(0.5);
                double was = h.R.Triggers.Load, most = 0;
                h.Ride(0.15, s => { s.Now.Skate = held ? 1 : 0; s.Y = -1; most = Math.Max(most, s.R.Triggers.Load - was); was = s.R.Triggers.Load; });
                return DT / most;
            }
            Assert.That(Loads(SpinBite.Quick, true), Is.EqualTo(0.165).Within(0.01));
            Assert.That(Loads(SpinBite.Quick, true, "load=0.25"), Is.EqualTo(0.25).Within(0.01));
            foreach (var (bite, held) in new[] { (SpinBite.Soft, true), (SpinBite.Soft, false), (SpinBite.Quick, false) })
                Assert.That(Loads(bite, held, "load=0.1"), Is.EqualTo(0.33).Within(0.01));
        }

        /// <summary>on the flat nothing else drives him, so any speed gained would be the push's</summary>
        [Test]
        public void ThePushNeverDrivesHim([Values(30, 45, 70, 135, 300)] double at, [Values(1, 12)] double v, [Values(2, 10)] double pull,
            [Values] bool letGo)
        {
            var h = Held(v, at, 1, slope: 0, knobs: "pull=" + pull);
            double was = h.R.Speed;
            h.R.OnStep += () => { Assert.That(h.R.Speed, Is.LessThanOrEqualTo(was + 1e-9)); was = h.R.Speed; };
            h.Ride(2, s => { if (letGo) s.Now.Skate = 0; });
        }

        [Test]
        public void OnAnySnowAndSlopeStanceAndFoot([Values(0, 1, 2, 3)] int snow, [Values(4, 15, 32)] double slope, [Values(-1, 1)] int side)
        {
            var on = (On)snow;
            foreach (bool fakie in new[] { false, true })
            {
                var h = Held(10, 50, 1, side, slope: slope, on: on);
                h.R.Goofy = h.R.Switch = fakie;
                h.Ride(0.8);
                Assert.That(h.Falls, Is.Empty);
                Assert.That(h.Turned * side, Is.GreaterThan(on == On.Moguls ? 5 : 8));
            }
        }

        /// <summary>let go at an angle on his edge: it goes on pulling, and he rides off across the hill that way</summary>
        [Test]
        public void LetGoAtAnAngleHeRidesOffThatWay([Values(-1, 1)] int side)
        {
            var h = Held(10, 65, 1, side).Ride(0.3);
            Assert.That(Math.Abs(h.R.Triggers.Turned) / D, Is.GreaterThan(45));
            h.Ride(0.7, NoSnap(s => s.Now.Skate = 0));
            Assert.That((h.Falls.Count, h.R.Triggers.Flat), Is.EqualTo((0, false)));
            Assert.That(h.Turned * side, Is.GreaterThan(15));
            Assert.That(h.R.Speed, Is.GreaterThan(4));
        }

        /// <summary>the setting changed mid spin: the other bite from the next step, and nothing jumps</summary>
        [Test]
        public void SwitchedMidSpinNothingJumps([Values] SpinBite from)
        {
            var h = Held(10, 180, 1, bite: from);
            double was = h.R.Speed;
            h.Ride(0.4, NoSnap(s =>
            {
                s.R.SpinBite = from == SpinBite.Quick ? SpinBite.Soft : SpinBite.Quick;
                Assert.That(was - s.R.Speed, Is.LessThan(0.15)); was = s.R.Speed;
            }));
            Assert.That(h.Falls, Is.Empty);
        }
    }
}
