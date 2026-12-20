using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The arms' carriage chooser on its own: each carriage in its situation, what raises the arms for balance, the draws
    /// that keep two raises and the two arms from matching, the same draws at the same place, and safe under a NaN.
    /// </summary>
    public sealed class ArmCarriageTests
    {
        const double Frame = 1.0 / 60;

        /// <summary>ride `seconds` straight down the y axis at `speed` from y0, the arms at `raised`; returns where it ended</summary>
        static double Ride(ArmCarriage c, double seconds, double speed, double demand = 0, double raised = 0,
            bool onGround = true, double y0 = 0, double x = 0)
        {
            double y = y0;
            for (double t = 0; t < seconds; t += Frame, y += speed * Frame) c.Step(x, y, speed, demand, raised, onGround, Frame);
            return y;
        }

        static ArmLoad Calm() => new ArmLoad { OnGround = true };

        [Test]
        public void LowWhileCruising()
        {
            var c = new ArmCarriage();
            Ride(c, 5, 10);
            Assert.AreEqual(Carriage.Low, c.Rest);
        }

        [Test]
        public void WideFlatOutStraightKeptDownTo16AndLeftBelow()
        {
            var c = new ArmCarriage();
            Ride(c, 0.5, 19, demand: 0.5);
            Assert.AreEqual(Carriage.Low, c.Rest, "not the T while the ride calls for balance");
            Ride(c, 0.5, 19);
            Assert.AreEqual(Carriage.Wide, c.Rest, "the T flat out and straight");
            Ride(c, 2, 16.5, demand: 0.5);
            Assert.AreEqual(Carriage.Wide, c.Rest, "kept through a turn over 16 m/s");
            Ride(c, 2, 15);
            Assert.AreEqual(Carriage.Low, c.Rest, "left under 16 m/s");
        }

        [Test]
        public void BackOnACalmGlideOnlyAfterItHasBeenCalm()
        {
            var c = new ArmCarriage();
            Ride(c, 1.2, 4);
            Assert.AreEqual(Carriage.Low, c.Rest, "not before 1.5 s of calm");
            Ride(c, 0.5, 4);
            Assert.AreEqual(Carriage.Back, c.Rest, "hands behind the back on a calm glide");
            Ride(c, 2, 7);
            Assert.AreEqual(Carriage.Back, c.Rest, "kept to 7.5 m/s");
            Ride(c, 2, 7, demand: 0.5);
            Assert.AreEqual(Carriage.Low, c.Rest, "stirred back to the sides");
        }

        [Test]
        public void StandingStillIsLowNotBehindTheBack()
        {
            var c = new ArmCarriage();
            Ride(c, 3, 0.5);
            Assert.AreEqual(Carriage.Low, c.Rest);
        }

        [Test]
        public void AirHoldsTheCarriage()
        {
            var c = new ArmCarriage();
            Ride(c, 1, 19);
            Assert.AreEqual(Carriage.Wide, c.Rest);
            Ride(c, 2, 10, demand: 1, onGround: false);
            Assert.AreEqual(Carriage.Wide, c.Rest, "the carriage waits for the snow");
        }

        [Test]
        public void HeldAtLeastASecondBetweenMoves()
        {
            var c = new ArmCarriage();
            Ride(c, 0.1, 19);
            Assert.AreEqual(Carriage.Wide, c.Rest);
            Ride(c, 0.5, 5);
            Assert.AreEqual(Carriage.Wide, c.Rest, "no flicker off a band's edge");
            Ride(c, 0.6, 5);
            Assert.AreEqual(Carriage.Low, c.Rest);
        }

        [Test]
        public void ArmsSetOffOneAfterTheOther()
        {
            var c = new ArmCarriage();
            c.Step(0, 0, 19, 0, 0, true, Frame);
            Assert.AreEqual(Carriage.Wide, c.Rest);
            Assert.AreNotEqual(c.For(ArmCarriage.Left), c.For(ArmCarriage.Right), "one arm leads, the other waits");
            Assert.AreNotEqual(c.Draw(ArmCarriage.Left).MoveLag, c.Draw(ArmCarriage.Right).MoveLag);
            Ride(c, 0.35, 19);
            Assert.AreEqual(Carriage.Wide, c.For(ArmCarriage.Left));
            Assert.AreEqual(Carriage.Wide, c.For(ArmCarriage.Right));
        }

        [Test]
        public void OneHandedGlidesLeaveTheOtherArmLow()
        {
            int oneHanded = 0, both = 0;
            for (int run = 0; run < 40; run++)
            {
                var c = new ArmCarriage();
                Ride(c, 2, 4, x: run * 7.3);
                Assert.AreEqual(Carriage.Back, c.Rest);
                if (c.BackArm < 0) { both++; continue; }
                oneHanded++;
                Assert.AreEqual(Carriage.Back, c.For(c.BackArm));
                Assert.AreEqual(Carriage.Low, c.For(1 - c.BackArm), "the free hand at the side");
            }
            TestContext.WriteLine($"{oneHanded} one-handed glides, {both} with both hands");
            Assert.Greater(oneHanded, 0);
            Assert.Greater(both, oneHanded, "both hands more often than one");
        }

        [Test]
        public void TwoRaisesDrawDifferently()
        {
            var c = new ArmCarriage();
            double y = Ride(c, 1, 10);
            Ride(c, 0.05, 10, demand: 1, raised: 0, y0: y);
            ArmDraw l1 = c.Draw(ArmCarriage.Left), r1 = c.Draw(ArmCarriage.Right);
            y = Ride(c, 0.5, 10, demand: 1, raised: 1, y0: y + 0.5);
            y = Ride(c, 1, 10, demand: 0, raised: 0, y0: y);
            Ride(c, 0.05, 10, demand: 1, raised: 0, y0: y);
            ArmDraw l2 = c.Draw(ArmCarriage.Left);
            Assert.AreNotEqual(l1.RiseScale, l2.RiseScale, "the second raise is timed differently");
            Assert.AreNotEqual(l1.SpreadDeg, l2.SpreadDeg, "and shaped differently");
            Assert.AreNotEqual(l1.RiseScale, r1.RiseScale, "the two arms are not mirrored");
            Assert.AreNotEqual(l1.ElbowDeg, r1.ElbowDeg);
        }

        [Test]
        public void TheSamePlaceDrawsTheSameArms()
        {
            ArmCarriage a = new ArmCarriage(), b = new ArmCarriage();
            double y = Ride(a, 1, 19); // a has moved twice before; b is fresh
            y = Ride(a, 1.2, 10, y0: y);
            Assert.AreEqual(Carriage.Low, a.Rest);
            Ride(a, 0.05, 10, demand: 1, y0: 100.2);
            Ride(b, 0.05, 10, demand: 1, y0: 100.4);
            Assert.AreEqual(a.Draw(ArmCarriage.Left).RiseScale, b.Draw(ArmCarriage.Left).RiseScale,
                "a replay or a ghost passing the same metre draws the same raise");
            Assert.AreEqual(a.Draw(ArmCarriage.Right).ElbowDeg, b.Draw(ArmCarriage.Right).ElbowDeg);
        }

        [Test]
        public void SettleAndResetGoToLow()
        {
            var c = new ArmCarriage();
            Ride(c, 1, 19);
            c.Settle();
            Assert.AreEqual(Carriage.Low, c.Rest);
            Assert.AreEqual(Carriage.Low, c.For(ArmCarriage.Left));
            Ride(c, 1, 19);
            c.Reset();
            Assert.AreEqual(Carriage.Low, c.Rest);
            Assert.AreEqual(0.5, c.Draw(ArmCarriage.Right).MoveLag, "the plain draw again");
        }

        [Test]
        public void NaNStaysLow()
        {
            var c = new ArmCarriage();
            for (int i = 0; i < 200; i++) c.Step(double.NaN, double.NaN, double.NaN, double.NaN, 0, true, Frame);
            Assert.AreEqual(Carriage.Low, c.Rest);
            Assert.AreEqual(1, c.Draw(ArmCarriage.Left).RiseScale, "nothing drawn");
            var l = Calm();
            l.LeanAhead = double.NaN;
            Assert.AreEqual(0, ArmCarriage.Demand(l), "a NaN incline ahead asks nothing");
        }

        [Test]
        public void BalanceIsCalledIntoACarveOverBumpsBeforeATakeoffAndInTheAir()
        {
            Assert.AreEqual(0, ArmCarriage.Demand(Calm()), "riding straight and calm");
            var l = Calm();
            l.LeanAhead = 0.6;
            Assert.AreEqual(1, ArmCarriage.Demand(l), 1e-9, "the carve ahead, before the body leans");
            l = Calm();
            l.Bump = 0.8;
            Assert.AreEqual(1, ArmCarriage.Demand(l), 1e-9, "over bumps");
            l = Calm();
            l.Held = 1;
            Assert.AreEqual(1, ArmCarriage.Demand(l), "the charge before a takeoff");
            Assert.AreEqual(1, ArmCarriage.Demand(new ArmLoad()), "in the air");
            l = Calm();
            l.Lean = -0.6;
            Assert.AreEqual(1, ArmCarriage.Demand(l), 1e-9, "a lean either way");
        }
    }
}
