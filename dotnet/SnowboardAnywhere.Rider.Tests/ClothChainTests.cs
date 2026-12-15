using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The clothes' spring chain on its own: still at rest, swinging out under a sideways load and settling back when it
    /// goes, holding its lengths, and safe under a reset, a long frame, dt 0 and a NaN.
    /// </summary>
    public sealed class ClothChainTests
    {
        const double Frame = 1.0 / 60;

        /// <summary>a hem quadrant's chain: a pivot, then two joints hanging 9 cm apart, flaring a little out (+x)</summary>
        static ClothChain Hem() => new ClothChain(0.185, 0, 0, 0.19, -0.09, 0, 0.205, -0.19, 0);

        static void Run(ClothChain c, double seconds, double ax, double ay, double az)
        {
            for (double t = 0; t < seconds; t += Frame) c.Advance(Frame, ax, ay, az);
        }

        static double Off(ClothChain c, int i) =>
            Math.Sqrt(Sq(c.X(i) - c.RestX(i)) + Sq(c.Y(i) - c.RestY(i)) + Sq(c.Z(i) - c.RestZ(i)));

        static double Sq(double x) => x * x;

        [Test]
        public void AtRestStaysAtRest()
        {
            var c = Hem();
            Run(c, 2, 0, 0, 0);
            Assert.AreEqual(0, Off(c, 2), 1e-12, "no load, no motion");
        }

        [Test]
        public void SwingsOutUnderLoadAndSettlesBack()
        {
            var c = Hem();
            Run(c, 1, 0, 0, 6); // a sideways load along +z, as the turn gives
            Assert.Greater(c.Z(2), 0.01, "the tip swung with the load");
            Run(c, 2, 0, 0, 0);
            Assert.Less(Off(c, 2), 0.002, "the tip back at rest 2 s after the load went");
        }

        [Test]
        public void BouncesPastRestAfterAJolt()
        {
            var c = Hem();
            c.Kick(0, 0, 1);
            double most = 0, least = 0;
            for (double t = 0; t < 1; t += Frame)
            {
                c.Advance(Frame, 0, 0, 0);
                most = Math.Max(most, c.Z(2)); least = Math.Min(least, c.Z(2));
            }
            Assert.Greater(most, 0.005, "the jolt swung the tip");
            Assert.Less(least, -0.0005, "and it swung back past rest: the cloth bounces");
            Assert.Less(Math.Abs(c.Z(2)), most / 3, "settling");
        }

        [Test]
        public void HoldsItsLengths()
        {
            var c = Hem();
            Run(c, 0.5, 40, -30, 25);
            for (int j = 1; j <= c.Joints; j++)
            {
                double now = Math.Sqrt(Sq(c.X(j) - c.X(j - 1)) + Sq(c.Y(j) - c.Y(j - 1)) + Sq(c.Z(j) - c.Z(j - 1)));
                double rest = Math.Sqrt(Sq(c.RestX(j) - c.RestX(j - 1)) + Sq(c.RestY(j) - c.RestY(j - 1)) + Sq(c.RestZ(j) - c.RestZ(j - 1)));
                Assert.AreEqual(rest, now, 1e-9, $"segment {j}");
            }
            Assert.AreEqual(0, Off(c, 0), 1e-12, "the pivot never moves");
        }

        [Test]
        public void ResetPutsItBackStill()
        {
            var c = Hem();
            Run(c, 0.3, 0, 0, 8);
            c.Reset();
            Assert.AreEqual(0, Off(c, 2), 1e-12, "at rest");
            Run(c, 0.5, 0, 0, 0);
            Assert.AreEqual(0, Off(c, 2), 1e-12, "and still");
        }

        [Test]
        public void CalmKeepsThePlaceAndDropsTheSpeed()
        {
            var c = Hem();
            Run(c, 0.2, 0, 0, 8);
            double z = c.Z(2);
            c.Calm();
            c.Advance(ClothChain.Step, 0, 0, 0);
            Assert.Less(Math.Abs(c.Z(2) - z), 0.002, "one step after a calm it has barely moved");
            Assert.LessOrEqual(c.Z(2), z, "and that toward rest");
        }

        [Test]
        public void LongFrameIsCappedAndDtZeroIsNoStep()
        {
            var once = Hem();
            once.Advance(0.2, 0, 0, 6);
            var capped = Hem();
            for (int s = 0; s < ClothChain.MaxSteps; s++) capped.Advance(ClothChain.Step, 0, 0, 6);
            Assert.AreEqual(capped.Z(2), once.Z(2), 1e-9, "a 0.2 s frame runs only the step cap's steps");
            var still = Hem();
            still.Advance(0, 0, 0, 6);
            still.Advance(-1, 0, 0, 6);
            still.Advance(double.NaN, 0, 0, 6);
            Assert.AreEqual(0, Off(still, 2), 1e-12, "dt 0, a negative dt and a NaN dt take no step");
        }

        [Test]
        public void NaNNeverMovesIt()
        {
            var c = Hem();
            Run(c, 0.5, double.NaN, 0, 0);
            c.Kick(double.NaN, 1, 0);
            Run(c, 0.5, 0, double.PositiveInfinity, 0);
            Assert.AreEqual(0, Off(c, 2), 1e-12, "a NaN or infinite load or kick is none");
            Assert.IsFalse(double.IsNaN(c.X(2)));
        }

        [Test]
        public void ShiftMovesAJointWithNoKick()
        {
            var c = Hem();
            c.Shift(1, 0, 0.01, 0);
            Assert.AreEqual(-0.08, c.Y(1), 1e-12, "moved");
            c.Shift(0, 1, 1, 1);
            c.Shift(3, 1, 1, 1);
            c.Shift(2, double.NaN, 0, 0);
            Assert.AreEqual(0.185, c.X(0), 1e-12, "the pivot, a joint past the end and a NaN push are none");
            Assert.AreEqual(0.205, c.X(2), 1e-12);
            var moved = Hem();
            moved.Shift(2, 0, 0, 0.02);
            moved.Advance(Frame, 0, 0, 0);
            Assert.Less(moved.Z(2), 0.02, "the push carries no velocity: the spring pulls it back from where it was put");
        }

        [Test]
        public void RejectsAChainWithNoJoint()
        {
            Assert.Throws<ArgumentException>(() => new ClothChain(0, 0, 0));
            Assert.Throws<ArgumentException>(() => new ClothChain(0, 0, 0, 1, 1));
        }
    }
}
