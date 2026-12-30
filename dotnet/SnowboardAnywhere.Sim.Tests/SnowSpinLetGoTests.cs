using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>O let go: the board set down as it is, and what his edge does with it.</summary>
    public partial class SnowSpinTests
    {
        /// <summary>seconds from O let go to a stop, the board `at` round and tipped `how` up the hill</summary>
        static double Stops(double v, double at, double how, double side)
        {
            var h = Across(v, at, Tip.Right, how, side);
            double from = h.T, y = h.Y;
            while (h.R.Speed > 0.5 && h.T < from + 12) h.Ride(DT, s => { s.Now.Skate = 0; s.Y = y; });
            Assert.That(h.Falls, Is.Empty);
            Assert.That(h.R.Speed, Is.LessThanOrEqualTo(0.5));
            return h.T - from;
        }

        /// <summary>heel side toes up, toe side heels up: turned right and left, after no half turn and after one</summary>
        [Test]
        public void LetGoAcrossOnTheRightEdgeHeStopsSoonerTheMoreItIsTipped([Values(12, 18)] double v, [Values(90, 270)] double at,
            [Values(-1, 1)] int side)
        {
            double light = Stops(v, at, 0.45, side), half = Stops(v, at, 0.65, side), full = Stops(v, at, 1, side);
            TestContext.WriteLine($"{v} m/s at {at}: {light:F1} s, {half:F1} s, {full:F1} s");
            Assert.That(half, Is.LessThan(0.8 * light));
            Assert.That(full, Is.LessThan(0.8 * half));
        }

        [Test]
        public void LetGoAcrossFlatOrOnTheWrongEdgeHeFalls([Values(12, 18)] double v, [Values(Tip.Flat, Tip.Wrong)] Tip tip,
            [Values(-1, 1)] int side)
        {
            // on his edge till then, so only what it is as he lets go counts
            var h = Across(v, 90, Tip.Right, 0.6, side);
            h.Ride(1, s =>
            {
                s.Y = Stick(tip, 0.6); s.Now.Skate = Math.Abs(s.R.Edge) < 3 * D || s.R.Triggers.Planted || !s.R.Triggers.Flat ? 0 : 1;
            });
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }));
        }

        [Test]
        public void LetGoSlowHeOnlyComesRound([Values(Tip.Flat, Tip.Wrong)] Tip tip)
        {
            var h = Across(3.2, 85, tip, slope: 3);
            double v = h.R.Speed;
            h.Ride(1, NoSnap(s => { s.Now.Skate = 0; s.Y = 0; }));
            Assert.That((h.Falls.Count, h.R.Triggers.Flat, h.R.BrakeAmt), Is.EqualTo((0, false, 0.0)));
            Assert.That(h.R.Speed, Is.GreaterThan(v - 1));
        }

        /// <summary>
        /// the share of his speed letting O go with the board `at` round costs, over the same hands holding on for the one step it takes
        /// </summary>
        static double Costs(double at, Tip tip, out SwingHands h)
        {
            h = Across(12, at, tip);
            h.Ride(0.1);
            double before = h.R.Speed;
            var hands = h;
            h.Ride(0.02, s => { s.Now.Skate = 0; s.Y = hands.Y; });
            return 1 - h.R.Speed / before;
        }

        [Test]
        public void ALittleCrookedWithNoEdgeIsSketchy()
        {
            double near = Costs(168, Tip.Flat, out var clean), crooked = Costs(147, Tip.Flat, out var sketchy);
            double held = Costs(147, Tip.Right, out var edged), wrong = Costs(147, Tip.Wrong, out _);
            TestContext.WriteLine($"in line {near:P1}, crooked {crooked:P1}, on his edge {held:P1}, on the wrong one {wrong:P1}");
            Assert.That(clean.Tricks, Is.EqualTo(new[] { "Surface 180 to switch" }));
            Assert.That(near, Is.EqualTo(0).Within(0.01));
            Assert.That(clean.R.LandingShock, Is.Zero);
            Assert.That(sketchy.Tricks, Is.EqualTo(new[] { "Surface 180 to switch, sketchy" }));
            Assert.That(crooked, Is.GreaterThan(near + 0.015));
            Assert.That(sketchy.R.LandingShock, Is.GreaterThan(0.4));
            Assert.That(edged.Tricks, Is.EqualTo(new[] { "Surface 180 to switch" }), "an edge up the hill makes it a carve");
            Assert.That(wrong, Is.GreaterThan(crooked + 0.03));
            Assert.That(sketchy.Ride(1, s => s.Y = 0).Falls, Is.Empty, "and he rides on");
        }

        /// <summary>no edge as he lets go, but on its way: he has a moment to stand on it</summary>
        [Test]
        public void AThumbThatTipsItAsHeLetsGoIsInTime()
        {
            var h = Across(9, 85, Tip.Flat);
            h.Ride(0.6, s => { s.Now.Skate = 0; s.Y = -1; });
            Assert.That((h.Falls.Count, h.R.Triggers.Planted), Is.EqualTo((0, true)));
        }

        [Test]
        public void HeldAcrossItCostsSpeedByHowFarItIsTipped()
        {
            double After(double how) => Across(16, 90, Tip.Right, how, slope: 14).Ride(1).R.Speed;
            double light = After(0.2), some = After(0.4), full = After(1);
            TestContext.WriteLine($"16 m/s on 14 degrees, a second on: {light:F1}, {some:F1}, {full:F1}");
            Assert.That(light, Is.LessThan(15.5));
            Assert.That(some, Is.LessThan(light - 1));
            Assert.That(full, Is.LessThan(some - 3));
        }

        /// <summary>the stick back to the middle, the board is flat across: fast it catches, slow it comes round</summary>
        [Test]
        public void EasedFlatInTheStopHeCatches()
        {
            var h = Across(14, 90, Tip.Right);
            h.Ride(0.3, s => s.Now.Skate = 0);
            Assert.That(h.R.Triggers.Planted);
            double warned = -1;
            h.Ride(1, s => { s.Y = 0; if (warned < 0 && Tipping.Held(s.R).Near > 0) warned = s.T; });
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }));
            Assert.That(warned, Is.GreaterThan(0));
        }

        /// <summary>the brake takes a stop over, not a fall</summary>
        [Test]
        public void AFreshPullSavesNobodyWithNoEdge()
        {
            var h = Across(14, 90, Tip.Flat);
            h.Raw = true;
            h.Ride(0.6, s => { s.R2 = s.R.Triggers.Planted ? 1 : 0; s.Now.Skate = 0; });
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }));
        }

        [Test]
        public void AFreshPullTakesTheStopOverAndRidesHimOut()
        {
            var h = Across(14, 90, Tip.Right);
            h.Ride(0.2, NoSnap(s => s.Now.Skate = 0));
            h.Ride(0.8, NoSnap(s => { s.R2 = 1; s.Y = 0; }));
            Assert.That((h.R.Triggers.Flat, h.R.Triggers.Swung, h.R.BrakeAmt), Is.EqualTo((false, true, 1.0)));
            h.Ride(1, NoSnap(s => s.R2 = 0));
            Assert.That((h.Falls.Count, h.R.BrakeAmt), Is.EqualTo((0, 0.0)));
        }

        [Test]
        public void OAgainAndHeSpinsOnFromTheStop()
        {
            var h = Across(14, 90, Tip.Right);
            h.Ride(0.2, s => s.Now.Skate = 0);
            Assert.That(h.R.Triggers.Planted);
            h.Ride(0.35, NoSnap(s => { s.Now.Skate = 1; s.R2 = 1; }));
            Assert.That((h.R.Triggers.Planted, h.R.Triggers.Flat), Is.EqualTo((false, true)));
            Assert.That(h.R.Triggers.Turned / D, Is.GreaterThan(130));
        }

        /// <summary>stopped on the hill he stands for as long as he holds the edge, the same after a half turn</summary>
        [Test]
        public void StoppedHeStandsOnHisEdge([Values(90, 270)] double at, [Values(0.35, 1)] double how)
        {
            var h = Across(5, at, Tip.Right, how);
            h.Ride(5, s => s.Now.Skate = 0);
            double x = h.R.X, y = h.R.Y;
            h.Ride(1);
            Assert.That(Geom2D.Length(h.R.X - x, h.R.Y - y), Is.LessThan(0.01));
            h.Ride(0.5, s => s.Y = 0);
            Assert.That(h.R.Triggers.Flat, Is.False);
            Assert.That(h.Tricks, Is.EqualTo(at < 100 ? new string[0] : new[] { "Surface 270" }));
        }
    }
}
