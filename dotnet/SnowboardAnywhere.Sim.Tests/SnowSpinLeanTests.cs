using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What the stick does in the spin: he leans where it points, seen from his travel, and the meter shows it.</summary>
    public partial class SnowSpinTests
    {
        [Test]
        public void AcrossLeftAndRightDoNothingToTheEdge([Values(-1, 1)] int stick, [Values(90, 270)] double at)
        {
            var h = Across(12, at, Tip.Flat, slope: 3);
            h.Ride(0.15, s => s.X = stick);
            Assert.That(h.R.Edge / D, Is.EqualTo(0).Within(12));
            h = Across(12, at, Tip.Right);
            double edge = h.R.Edge;
            h.Ride(0.4, s => s.X = 0.5 * stick);
            Assert.That(h.Falls, Is.Empty);
            Assert.That(Math.Abs(h.R.Edge / edge), Is.GreaterThan(0.6), "on a diagonal it still holds");
        }

        /// <summary>in line it tips as it does when he rides, left and right</summary>
        [Test]
        public void InLineLeftAndRightTipIt([Values(-1, 1)] int stick)
        {
            double Edge(bool spins)
            {
                var h = Hands(8);
                if (spins) h.Ride(2 * DT, s => { s.Now.Skate = 1; s.R2 = 1; });
                return h.Ride(0.25, s => { s.R2 = 0; s.X = 0.6 * stick; }).R.Edge / D;
            }
            Assert.That(Edge(true), Is.EqualTo(Edge(false)).Within(4));
            Assert.That(Edge(true) * stick, Is.GreaterThan(10));
        }

        /// <summary>a full turn or two, the stick back all the while: warned of nothing, and the edge is flat as the board is in line</summary>
        [Test]
        public void HeldBackHeIsNeverWarned([Values(-1, 1)] int side, [Values(6, 12, 18)] double v, [Values(0.4, 1)] double how,
            [Values(0.6, 1)] double depth)
        {
            double most = 0, was = 0;
            int flat = 0;
            var h = Hands(v);
            h.R.OnStep += () =>
            {
                var s = h.R.Triggers;
                most = Math.Max(most, Tipping.Held(h.R).Near);
                if (was * h.R.Edge < 0) { flat++; Assert.That(Math.Abs(Math.Sin(s.Turned)), Is.LessThan(0.42), "flat in line"); }
                was = h.R.Edge;
            };
            h.Ride(2.2 / Pace, s => { s.Now.Skate = 1; Pull(s, side, depth); s.Y = -how; });
            Assert.That(h.Falls, Is.Empty);
            Assert.That(most, Is.Zero);
            Assert.That(flat, Is.EqualTo(depth < 1 ? 1 : 4));
        }

        /// <summary>
        /// the meter is his lean, further from the fall the further he pulls: toward it flat and pushed forward, the middle as his edge
        /// just holds him, far the other way dug in, and no alarm there
        /// </summary>
        [Test]
        public void TheMeterFollowsHisLean([Values(3.5, 9)] double v, [Values(90, 270)] double at, [Values(-1, 1)] int side)
        {
            Tipping Pulled(double y)
            {
                var h = Across(v, at, Tip.Right, 0.35, side, 3);
                h.Ride(0.25, s => { s.Now.Skate = 1; s.Y = -y; });
                Assert.That(h.Falls, Is.Empty);
                return Tipping.Held(h.R);
            }
            double last = 2;
            foreach (double y in new[] { -1, -0.6, -0.3, 0, 0.25, 0.4, 0.6, 0.8, 1 })
            {
                var now = Pulled(y);
                TestContext.WriteLine($"{v} m/s at {at}, pulled {y:F2}: {now.At:F2} of {now.Safe:F2}, near {now.Near:F2}");
                // pushed hard he is as near the catch as an edge can bring him
                Assert.That(now.At, Is.LessThan(y < 0 ? last + 0.01 : last), $"pulled {y}");
                if (y <= 0) Assert.That(now.At, Is.GreaterThan(0));
                if (y > 0) Assert.That(now.Near, Is.Zero);
                last = now.At;
            }
            Assert.That(Math.Abs(Pulled(0.25).At), Is.LessThan(0.15), "held");
            Assert.That(last, Is.LessThan(-0.6), "dug in");
        }

        /// <summary>the stick's fore-aft is his lean and no more</summary>
        [Test]
        public void ItNeverPressesNorSitsBackNorSendsHimDownhill([Values(-1, 1)] int stick, [Values] bool planted, [Values] bool jump)
        {
            var h = Across(3.5, 90, Tip.Right);
            h.Ride(0.4, s =>
            {
                s.Now.Skate = planted ? 0 : 1; s.Now.Jump = jump ? 1 : 0; s.Y = stick;
                if (s.R.Triggers.Flat) Assert.That((s.R.LeanTarget, s.R.Lean, s.R.Triggers.Going, s.R.Pressing), Is.EqualTo((0.0, 0.0, 0.0, false)));
            });
        }

        /// <summary>S leans him back as the stick does, and is no brake then nor as he rides out of it still holding it; W forward</summary>
        [Test]
        public void TheKeysLeanHimToo([Values(-1, 1)] int side, [Values] bool forward)
        {
            var h = Hands(forward ? 14 : 9);
            var i = h.Map.Input;
            bool done = false, brakes = false;
            double up = 0;
            // the keys' travels are their own: 1 and 3 are not on S and W as L2 and R2 are
            void Keys(double seconds, Func<bool> spins)
            {
                for (int n = (int)(seconds / DT); n > 0 && h.Falls.Count == 0; n--)
                {
                    bool on = spins();
                    var k = new RideSnapshot { AcrossKey = on, Skate = on ? 1 : 0, Brake = forward ? 0 : 1, Tuck = forward ? 1 : 0 };
                    if (side > 0) k.AcrossRight = on ? 1 : 0; else k.AcrossLeft = on ? 1 : 0;
                    h.R.Update(DT, h.Map.Map(k, h.R));
                    brakes |= i.Brake || i.Tuck;
                    done |= h.Tricks.Count > 0;
                    if (on) up = Math.Max(up, h.R.Edge * Math.Sin(h.R.Triggers.Turned) / D);
                }
            }
            Keys(1.6 / Pace, () => !done && Math.Abs(h.R.Triggers.Turned) < 345 * D);
            Assert.That(h.Falls.Count, Is.EqualTo(forward ? 1 : 0));
            if (forward) return;
            Assert.That(up, Is.GreaterThan(30), "up the hill with 1 or 3 still down");
            Assert.That(h.Tricks, Is.EqualTo(new[] { "Surface 360" }));
            Assert.That((brakes, h.R.BrakeAmt), Is.EqualTo((false, 0.0)), "not till it is pressed anew");
            var none = new RideSnapshot(); var down = new RideSnapshot { Brake = 1 };
            h.R.Update(DT, h.Map.Map(none, h.R));
            Assert.That(h.Map.Map(down, h.R).Brake);
        }
    }
}
