using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A press turned by a trigger, and the stick, which presses nothing.</summary>
    public class ButterTests
    {
        /// <summary>weight on an end, then the trigger until the board has turned `aim` degrees</summary>
        static SwingHands Butter(double v, double end, double side, double aim, double seconds = 3, On on = On.Groomer)
        {
            bool go = true;
            return new SwingHands(v, SnowTriggers.Dig, on).Ride(seconds, s =>
            {
                s.Press(s.T > 0.2 && s.Tricks.Count == 0 ? end : 0);
                if (Math.Abs(s.R.Triggers.Turned) > aim * D) go = false;
                double t = go && s.T > 0.5 ? 1 : 0;
                s.L2 = side < 0 ? t : 0; s.R2 = side > 0 ? t : 0;
            });
        }

        /// <summary>every way of pushing the stick, alone and through a carve, on every snow: no press, no tuck, no brake</summary>
        [Test]
        public void TheStickAloneNeverPressesTucksOrBrakes([Values(0, 1, 2, 3)] int on, [Values(-1, 1)] int way)
        {
            foreach (double off in new[] { 0.0, 20, 45, 70, 90 })
            {
                double most = 0;
                var h = new SwingHands(10, SnowTriggers.Dig, (On)on).Ride(4, s =>
                {
                    s.X = Math.Sin(off * D); s.Y = way * Math.Cos(off * D);
                    var i = s.Map.Map(s.Now, s.R);
                    Assert.That(s.R.Pressing || s.R.OnGround && (i.Tuck || i.Brake), Is.False, $"{off}");
                    if (s.R.OnGround) most = Math.Max(most, Math.Abs(s.R.Lean));
                });
                Assert.That(most, Is.LessThan(0.25), "far from a lifted end");
            }
        }

        [Test]
        public void HeldBackHeSitsBackAndNothingElse()
        {
            var coast = new SwingHands(10, SnowTriggers.Dig).Ride(3).R;
            var r = new SwingHands(10, SnowTriggers.Dig).Ride(3, s => s.Y = -1).R;
            Assert.That(r.Lean, Is.InRange(-0.25, -0.1));
            Assert.That(r.Speed, Is.EqualTo(coast.Speed).Within(0.5), "no brake");
            Assert.That(Math.Abs(angle(r.Heading - coast.Heading)), Is.LessThan(1));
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
        public void HisWeightGoesOnBeforeTheEndLiftsAndATapStaysSmall([Values(-1, 1)] int end)
        {
            var at = new double[2]; double was = 0, quickest = 0, when = 0;
            new SwingHands(8, SnowTriggers.Dig).Ride(1.2, s =>
            {
                s.Press(end);
                double lean = s.R.Lean * end;
                if ((lean - was) > quickest) { quickest = lean - was; when = s.T; }
                was = lean;
                if (at[0] == 0 && lean >= 0.5) at[0] = s.T;
                if (at[1] == 0 && lean >= 0.9) at[1] = s.T;
            });
            Assert.That(at[0], Is.InRange(0.25, 0.4), "half pressed (s)");
            Assert.That(at[1], Is.InRange(0.6, 0.85), "pressed (s)");
            Assert.That(when, Is.GreaterThan(0.1), "it starts gently");
            double most = 0;
            new SwingHands(8, SnowTriggers.Dig).Ride(1, s => { s.Press(s.T < 0.2 ? end : 0); most = Math.Max(most, s.R.Lean * end); });
            Assert.That(most, Is.InRange(0.15, 0.45), "a tap is a small press");
            var let = new SwingHands(8, SnowTriggers.Dig).Ride(1.2, s => s.Press(s.T < 1 ? end : 0));
            Assert.That(let.R.Lean * end, Is.LessThan(0.45), "let go it comes down as quickly as ever");
        }

        [Test]
        public void BothAtOnceTheTriggerWaitsForThePressRatherThanBrake([Values(-1, 1)] int end)
        {
            double brake = 0;
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(0.9, s => { s.Press(end); s.R2 = 1; brake = Math.Max(brake, s.R.BrakeAmt); });
            Assert.That((brake, h.R.Triggers.Buttering), Is.EqualTo((0.0, true)));
        }

        [Test]
        public void RoundWithThePressStillHeldItLiesFlatUntilItIsLetGo()
        {
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(2.5, s =>
            {
                s.Press(1); s.R2 = s.T > 0.5 && s.R.Triggers.Turned < 110 * D && s.T < 1.2 ? 1 : 0;
            });
            Assert.That((h.Tricks.Count, h.R.Pressing), Is.EqualTo((1, false)));
            h.Ride(0.2, s => s.Press(0));
            h.Ride(0.6, s => s.Press(1));
            Assert.That(h.R.Pressing);
        }

        [Test]
        public void AcrossTheHillItEndsAlongHisTravel()
        {
            var h = new SwingHands(6, SnowTriggers.Dig);
            h.R.Heading = h.R.BoardYaw = 70 * D; h.R.Vx = 6 * Math.Sin(70 * D); h.R.Vy = 6 * Math.Cos(70 * D);
            h.Each = s => { s.Press(1); s.R2 = s.T > 0.3 && s.R.Triggers.Turned < 110 * D ? 1 : 0; };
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
                s.Press(up ? 0 : 1); s.R2 = s.T > 0.5 ? 0.81 : 0;
                most = Math.Max(most, Math.Abs(angle((s.Off - last) * D))); last = s.Off;
            });
            Assert.That((h.R.Triggers.Buttering, h.R.Triggers.Swung, h.Falls.Count), Is.EqualTo((false, true, 0)));
            Assert.That(h.Off, Is.EqualTo(84).Within(2));
            Assert.That(most, Is.LessThan(16), "degrees in one frame");
        }

        [Test]
        public void SwitchedToTodaysTriggersMidButterThrowsNobody([Values] SnowTriggers to, [Values(40, 80, 130)] double at)
        {
            var h = new SwingHands(8, SnowTriggers.Dig) { Each = s => { s.Press(1); s.R2 = s.T > 0.5 ? 1 : 0; } };
            while (h.R.Triggers.Turned < at * D && h.T < 3) h.Step();
            Assert.That(h.R.Triggers.Buttering);
            h.R.SnowTriggers = to;
            // the board has no front: a half turn is the same board
            double Board() => h.Off * D * 2;
            double last = Board(), most = 0;
            h.Ride(1, s => { most = Math.Max(most, Math.Abs(angle(Board() - last)) / 2); last = Board(); if (s.T > 0) { s.Press(0); s.R2 = 0; } });
            Assert.That(most, Is.LessThan(18), "degrees in one frame");
            Assert.That((h.Falls.Count, h.R.Triggers.Buttering), Is.EqualTo((0, false)));
        }

        [Test]
        public void OffALipItsTurnIsTheStartOfASpin()
        {
            var h = new SwingHands(8, SnowTriggers.Dig) { Each = s => { s.Press(1); s.R2 = s.T > 0.5 ? 1 : 0; } };
            while (h.R.Triggers.Turned < 60 * D && h.T < 3) h.Step();
            double yaw = h.R.BoardYaw;
            h.R.Vz += 4; h.R.OnGround = false; h.R.FlipLoaded = true;
            h.Step();
            Assert.That(h.R.Triggers.Buttering, Is.False);
            Assert.That(h.R.Spin, Is.GreaterThan(55 * D));
            Assert.That(angle(h.R.BoardYaw - yaw), Is.EqualTo(0).Within(8), "the board where it was");
            h.Ride(0.3);
            Assert.That(h.R.Flip, Is.EqualTo(0), "the press he rode off with is no flip");
        }

        [Test]
        public void TheShouldersPressAsTheyDid([Values(-1, 1)] int end)
        {
            var h = new SwingHands(8, SnowTriggers.Dig);
            h.Ride(1, s => { if (end > 0) s.Now.PressNose = 1; else s.Now.PressTail = 1; });
            Assert.That((h.R.Pressing, h.R.PressDir), Is.EqualTo((true, (double)end)));
        }

        /// <summary>the board meets the rail as far round as it is, slides from half across, and leaves it with no turn it did not ride</summary>
        [Test]
        public void AButterOntoARailEndsThere([Values(-1, 1)] int side, [Values(0.8, 1.0, 1.2, 1.4)] double at, [Values] bool holds)
        {
            const double y = 18;
            var g = ParkPlane.Falling(15);
            var jib = JibShape.Build(JibType.Rail, JibProfile.Down, 10, 0, y, 0, 15, -Math.Tan(15 * D) * y);
            g.Edits = new TerrainEdits();
            g.Edits.Add(jib);
            var h = new SwingHands(9, SnowTriggers.Dig, ground: g);
            var r = h.R;
            r.Jibs = new[] { jib };
            double turned = 0, came = 0, met = 0, before = r.BoardYaw;
            bool was = false, slid = false; double since = 0;
            h.Ride(3.5, s =>
            {
                bool on = s.T > at && (holds || !was);
                s.Press(s.T > at - 0.4 ? 1 : 0);
                s.R2 = side > 0 && on ? 1 : 0; s.L2 = side < 0 && on ? 1 : 0;
                if (r.Grinding)
                {
                    Assert.That(r.Triggers.Buttering, Is.False);
                    since = was ? since + DT : 0;
                    if (since > 0.3 && since < 0.32)
                        Assert.That(Math.Abs(s.Off), slid ? Is.EqualTo(met).Within(0.01) : Is.LessThan(1), "it stays as it met it, or lies back in line");
                    if (!was) { came = turned; slid = r.Rail.Style == GrindStyle.Boardslide; met = Math.Abs(s.Off); }
                }
                if (was != r.Grinding)
                {
                    double snap = Math.Abs(angle(r.BoardYaw - before));
                    Assert.That(Math.Min(snap, 180 - snap), Is.LessThan(10), r.Grinding ? "no snap onto it" : "no snap off the end");
                }
                was = r.Grinding; turned = Math.Abs(r.Triggers.Turned) / D; before = r.BoardYaw;
            });
            Assert.That(came, Is.GreaterThan(10), "it was mid-butter");
            Assert.That(slid, Is.EqualTo(Math.Abs(Math.Sin(came * D)) > Math.Sin(Math.PI / 4)), $"{came} degrees round");
            Assert.That(h.Tricks.Any(t => t.Contains("180")), Is.False, "a spin he never made");
        }
    }
}
