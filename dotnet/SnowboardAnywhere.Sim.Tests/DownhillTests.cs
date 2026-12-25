using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The left stick held forward points him down the hill, from anywhere, and gets him going.</summary>
    public class DownhillTests
    {
        static double Way(SwingHands s) => s.R.Speed > 0.5 ? s.Turned : angle(s.R.Heading - s.Heading0);

        [Test]
        public void ForwardComesRoundToTheFallLineAndStaysThere(
            [Values(0, 1, 2, 3)] int on, [Values(0.0, 3, 12, 20)] double v, [Values(-150, -90, -40, 40, 90, 150)] double off,
            [Values] bool skates)
        {
            var h = new SwingHands(v, SnowTriggers.Dig, (On)on).Across(off, v);
            if (skates) h.R.SkateTune = SkateTune.Real;
            double past = 0, late = 0;
            h.Ride(6, s =>
            {
                s.Y = 1;
                if (s.R.Speed > 1) past = Math.Max(past, -Way(s) * Math.Sign(off));
                if (s.T > 4.5) late = Math.Max(late, Math.Abs(Way(s)));
            });
            Assert.That(h.Falls, Is.Empty);
            Assert.That(late, Is.LessThan(on == 3 ? 15 : 6), "degrees off it, once there");
            Assert.That(past, Is.LessThan(on == 3 ? 12 : 5), "degrees past it on the way");
            Assert.That(h.R.Speed, Is.GreaterThan(6), "and riding");
        }

        [Test]
        public void SwitchAndGoofyComeRoundTheSame([Values] bool sw, [Values] bool goofy)
        {
            var h = new SwingHands(8, SnowTriggers.Dig);
            h.R.Goofy = goofy; h.R.Switch = sw;
            h.Across(80, 8).Ride(3, s => s.Y = 1);
            Assert.That(Math.Abs(h.Turned), Is.LessThan(3));
            Assert.That((h.R.Switch, h.Falls.Count), Is.EqualTo((sw, 0)), "whichever end led still leads");
        }

        [Test]
        public void FromAStopAcrossTheHillHeGetsGoingAtLeastAsFastAsBefore([Values(-90, 90)] double off)
        {
            double After(SnowTriggers how) => new SwingHands(0, how).Across(off, 0).Ride(3, s => s.Y = 1).R.Speed;
            Assert.That(After(SnowTriggers.Dig), Is.GreaterThan(Math.Max(5, After(SnowTriggers.Classic))));
        }

        [Test]
        public void OutOfASlideHeComesRound([Values(-1, 1)] int side)
        {
            var h = new SwingHands(12, SnowTriggers.Dig).Across(60 * side, 12);
            h.Ride(1.2, s => { s.L2 = side < 0 ? 0.8 : 0; s.R2 = side > 0 ? 0.8 : 0; });
            h.Ride(2.5, s => { s.L2 = s.R2 = 0; s.Y = 1; });
            Assert.That(h.Falls, Is.Empty);
            Assert.That(Math.Abs(h.Off) + Math.Abs(h.Turned), Is.LessThan(5));
        }

        /// <summary>the stick reads as the way to go: this far off forward, that far off the fall line</summary>
                [TestCase(-30)]
        [TestCase(40)]
        public void ForwardAndSideGoesBetweenTheTwo(double stick)
        {
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(4, s => { s.X = Math.Sin(stick * D); s.Y = Math.Cos(stick * D); });
            Assert.That(h.Turned, Is.EqualTo(stick).Within(10));
            Assert.That(h.Falls, Is.Empty);
        }

        [Test]
        public void ACarveWithTheThumbAStretchOffLevelIsACarve([Values(-15, 15)] double off)
        {
            double Turned(double a) =>
                new SwingHands(15, SnowTriggers.Dig).Ride(1, s => { s.X = Math.Cos(a * D); s.Y = Math.Sin(a * D); }).Turned;
            Assert.That(Turned(off), Is.EqualTo(Turned(0)).Within(4));
        }

        [Test]
        public void OnTheFlatForwardPushesHimAlong([Values] bool skates)
        {
            var h = new SwingHands(1, SnowTriggers.Dig, slope: 0).Across(50, 1);
            if (skates) h.R.SkateTune = SkateTune.Real;
            h.Ride(2, s => s.Y = 1);
            Assert.That(h.R.Speed, Is.GreaterThan(2));
            Assert.That(h.Turned, Is.EqualTo(50).Within(3), "there is no way down to turn to");
        }

        /// <summary>a kicker's face is the hill the wrong way: he rides up it on his line and off it, and is not flipped</summary>
        [Test]
        public void HeldForwardOverAJumpHeKeepsHisLine([Values(8, 14)] double v)
        {
            var h = new SwingHands(v, SnowTriggers.Dig, ground: new Kicker()).Across(5, v);
            double most = 0, flip = 0;
            bool flew = false;
            h.Ride(6, s =>
            {
                s.Y = 1;
                most = Math.Max(most, Math.Abs(s.Turned)); flip = Math.Max(flip, Math.Abs(s.R.Flip)); flew |= s.R.AirTime > 0.3;
            });
            Assert.That((flew, h.Falls.Count), Is.EqualTo((true, 0)));
            Assert.That(most, Is.LessThan(10));
            Assert.That(flip, Is.EqualTo(0));
        }

        [Test]
        public void WithJumpHeldItStillLoadsANollie()
        {
            var h = new SwingHands(8, SnowTriggers.Dig).Ride(0.6, s => { s.Now.Jump = 1; s.Y = 1; });
            Assert.That((h.R.Loading, h.R.PressDir), Is.EqualTo((true, 1.0)));
        }

        [Test]
        public void ClassicIsLeftAlone()
        {
            var h = new SwingHands(8, SnowTriggers.Classic).Across(90, 8).Ride(1, s => s.Y = 1);
            Assert.That((h.R.Triggers.Going, h.R.Triggers.FallY), Is.EqualTo((0.0, 0.0)));
            Assert.That(h.Map.Map(h.Now, h.R).Tuck);
        }
    }

    /// <summary>a 15 degree hill with a jump in it: `run` m up to a lip `high` m over the snow, 30 m down, and down again</summary>
    sealed class Kicker : IGround
    {
        readonly PlaneGround _hill = new PlaneGround(SwingHands.Slope);
        readonly double _high, _run;
        public Kicker(double high = 1.6, double run = 8) { _high = high; _run = run; }
        public double Lip => 30 + _run;
        public double groundHeight(double x, double y, double z = double.NaN) => _hill.groundHeight(x, y)
            + _high * Math.Max(0, y < Lip ? (y - 30) / _run : 1 - (y - Lip) / 2);
        public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
        {
            o ??= new double[3];
            double dy = (groundHeight(x, y + 0.1) - groundHeight(x, y - 0.1)) / 0.2, l = Math.Sqrt(1 + dy * dy);
            o[0] = 0; o[1] = -dy / l; o[2] = 1 / l;
            return o;
        }
        public double mogulAmp(double x, double y, bool render, double[] line) => 0;
        public double wornAt(double x, double y) => 0;
        public double[] maskSample(double x, double y, double[] o) => null;
        public double[] exposureAt(double x, double y, double[] o) => o;
        public int coarseFallbacks => 0;
        public bool physicsSampling { get; set; }
    }
}
