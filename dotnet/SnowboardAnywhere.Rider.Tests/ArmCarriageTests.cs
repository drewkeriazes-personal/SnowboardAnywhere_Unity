using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The arms' carriage chooser on its own: each carriage in its situation, what raises the arms for balance and how far
    /// an ordinary turn does, a tuck's own arms and the hands behind the back now and then in a straight one, the draws
    /// that keep two raises, two tucks and the two arms from matching, the same draws at the same place, and safe under a NaN.
    /// </summary>
    public sealed class ArmCarriageTests
    {
        const double Frame = 1.0 / 60;

        /// <summary>ride `seconds` straight down the y axis at `speed` from y0, the arms at `raised`; returns where it ended</summary>
        static double Ride(ArmCarriage c, double seconds, double speed, double demand = 0, double raised = 0,
            bool onGround = true, double y0 = 0, double x = 0, bool tuck = false)
        {
            double y = y0;
            for (double t = 0; t < seconds; t += Frame, y += speed * Frame) c.Step(x, y, speed, demand, raised, onGround, tuck, Frame);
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
            c.Step(0, 0, 19, 0, 0, true, false, Frame);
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
            Assert.AreNotEqual(l1.Reach, l2.Reach, "and goes a different way up");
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
            for (int i = 0; i < 200; i++) c.Step(double.NaN, double.NaN, double.NaN, double.NaN, 0, true, false, Frame);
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
            Assert.AreEqual(0.5, ArmCarriage.Demand(l), 1e-9, "the carve ahead, before the body leans");
            l = Calm();
            l.Bump = 0.8;
            Assert.AreEqual(1, ArmCarriage.Demand(l), 1e-9, "over bumps");
            l = Calm();
            l.Held = 1;
            Assert.AreEqual(1, ArmCarriage.Demand(l), "the charge before a takeoff");
            Assert.AreEqual(1, ArmCarriage.Demand(new ArmLoad()), "in the air");
            l = Calm();
            l.Lean = -0.6;
            Assert.AreEqual(0.5, ArmCarriage.Demand(l), 1e-9, "a lean either way");
        }

        [Test]
        public void AnOrdinaryTurnLiftsTheArmsHalfWayAndAHardCarveAllTheWay()
        {
            var l = Calm();
            l.Lean = 0.6;
            l.LateralG = 0.9;
            Assert.AreEqual(0.5, ArmCarriage.Demand(l), 1e-9, "a quiet upper body through an ordinary turn");
            l.Lean = 1.05;
            Assert.AreEqual(1, ArmCarriage.Demand(l), 1e-9, "all the way out at the deep pose's full lean");
            l = Calm();
            l.LateralG = -2.5;
            Assert.AreEqual(1, ArmCarriage.Demand(l), 1e-9, "or a hard carve's load");
            l.LateralG = 1.8;
            Assert.That(ArmCarriage.Demand(l), Is.GreaterThan(0.5).And.LessThan(1), "a deep carve between");
        }

        [Test]
        public void EachRaiseReachesItsOwnWayUp()
        {
            var c = new ArmCarriage();
            double y = Ride(c, 1, 10);
            Ride(c, 0.05, 10, demand: 1, y0: y);
            double reach = c.Draw(ArmCarriage.Left).Reach;
            Assert.That(reach, Is.InRange(0.6, 1));
            Assert.AreEqual(0.5 * reach, c.Need(ArmCarriage.Left, 0.5, false), 1e-12, "the demand times the reach");
            Assert.AreEqual(1, new ArmCarriage().Need(ArmCarriage.Left, 1, false), "the plain draw reaches all the way");
        }

        /// <summary>a fresh tuck at `speed` straight along y from x for `seconds`</summary>
        static ArmCarriage Tuck(double x, double speed = 18, double seconds = 3)
        {
            var c = new ArmCarriage();
            Ride(c, seconds, speed, x: x, tuck: true);
            return c;
        }

        [Test]
        public void ATuckHoldsItsOwnArmsAndNowAndThenTheHandsGoBehind()
        {
            int behind = 0, runs = 60;
            for (int run = 0; run < runs; run++)
            {
                var c = Tuck(run * 7.3);
                if (c.Rest != Carriage.Back)
                {
                    Assert.AreEqual(Carriage.Low, c.Rest);
                    Assert.AreEqual(1, c.Need(ArmCarriage.Left, 0, true), "the tuck's own arms");
                    continue;
                }
                behind++;
                for (int a = 0; a < 2; a++)
                    Assert.AreEqual(c.For(a) == Carriage.Back ? 0 : 1, c.Need(a, 0, true), "a hand behind the back is not raised");
            }
            TestContext.WriteLine($"{behind} of {runs} straight tucks with the hands behind the back");
            Assert.That(behind, Is.InRange(runs / 6, runs * 2 / 3), "now and then, not always");
        }

        [Test]
        public void TheHandsComeOutOfATuckForATurnAndStayForwardWhenSlow()
        {
            ArmCarriage c = null;
            double x = 0;
            for (int run = 0; c == null || c.Rest != Carriage.Back; run++) c = Tuck(x = run * 7.3);
            Ride(c, 1.2, 18, demand: 0.5, y0: 100, x: x, tuck: true);
            Assert.AreEqual(Carriage.Low, c.Rest, "out for the turn");
            for (int run = 0; run < 30; run++)
                Assert.AreEqual(Carriage.Low, Tuck(run * 7.3, speed: 11).Rest, "not behind the back under 12 m/s");
        }

        [Test]
        public void ToesideTheLeadArmLeadsAndHeelsideTheRearOne()
        {
            var toe = new ArmLoad { OnGround = true, Lean = 0.6 };
            var heel = new ArmLoad { OnGround = true, Lean = -0.6 };
            Assert.AreEqual(1, ArmCarriage.EdgeOf(toe), 1e-9, "toeside is +");
            Assert.AreEqual(-1, ArmCarriage.EdgeOf(heel), 1e-9, "heelside is -");
            Assert.AreEqual(0, ArmCarriage.EdgeOf(new ArmLoad { OnGround = true, Lean = 0.1 }), 1e-9, "running flat, neither");
            Assert.AreEqual(1, ArmCarriage.EdgeOf(new ArmLoad { OnGround = true, LeanAhead = 0.6 }), 1e-9, "the turn ahead counts");
            var c = new ArmCarriage();
            double d = ArmCarriage.Demand(toe);
            Assert.That(c.Need(ArmCarriage.Left, d, false, 1), Is.GreaterThan(c.Need(ArmCarriage.Right, d, false, 1) + 0.1),
                "toeside the lead hand is higher");
            Assert.That(c.Need(ArmCarriage.Right, d, false, -1), Is.GreaterThan(c.Need(ArmCarriage.Left, d, false, -1) + 0.05),
                "heelside the rear hand is higher");
            Assert.AreEqual(c.Need(ArmCarriage.Left, d, false), c.Need(ArmCarriage.Right, d, false), 1e-9, "straight, the same");
            Assert.AreEqual(1, ArmCarriage.EdgeShare(ArmCarriage.Right, double.NaN), "a NaN edge leaves the arms be");
        }

        [Test]
        public void TheArmsDriftSlowlyByPlaceEachArmItsOwnWay()
        {
            double most = 0, step = 0, apart = 0;
            var last = ArmCarriage.Drift(ArmCarriage.Left, 3, 0);
            for (double y = 0; y < 200; y += 10.0 / 60)
            {
                var l = ArmCarriage.Drift(ArmCarriage.Left, 3, y);
                var r = ArmCarriage.Drift(ArmCarriage.Right, 3, y);
                most = Math.Max(most, Math.Max(Math.Abs(l.swing), Math.Abs(l.spread)));
                step = Math.Max(step, Math.Abs(l.swing - last.swing));
                apart = Math.Max(apart, Math.Abs(l.swing - r.swing));
                last = l;
            }
            Assert.That(most, Is.InRange(1.0, 2.0), "a degree or two, never more");
            Assert.That(step, Is.LessThan(0.1), "slow: under a tenth of a degree a frame at 10 m/s");
            Assert.That(apart, Is.GreaterThan(1), "the two arms drift apart");
            Assert.AreEqual(ArmCarriage.Drift(ArmCarriage.Left, 3, 50), ArmCarriage.Drift(ArmCarriage.Left, 3, 50),
                "the same place, the same drift");
            var nan = ArmCarriage.Drift(ArmCarriage.Left, double.NaN, 0);
            Assert.That(double.IsFinite(nan.swing) && double.IsFinite(nan.spread), "a NaN place drifts nowhere strange");
        }

        [Test]
        public void ALandingKicksTheArmsUpByItsWeight()
        {
            var c = new ArmCarriage();
            Assert.AreEqual(0, c.LandingKick(ArmCarriage.Left, 0), "no landing, no kick");
            Assert.AreEqual(0, c.LandingKick(ArmCarriage.Left, double.NaN));
            Assert.That(c.LandingKick(ArmCarriage.Left, 1), Is.GreaterThan(c.LandingKick(ArmCarriage.Left, 0.3)),
                "a harder landing kicks more");
            Assert.AreEqual(c.LandingKick(ArmCarriage.Left, 1), c.LandingKick(ArmCarriage.Left, 3), "capped at full weight");
            Ride(c, 0.5, 10, demand: 0.9);
            Assert.AreNotEqual(c.LandingKick(ArmCarriage.Left, 1), c.LandingKick(ArmCarriage.Right, 1), "each arm by its own raise's lag");
        }

                [Test]
        public void EachTuckHoldsItsArmsAnotherWayThanTheLast()
        {
            var c = new ArmCarriage();
            Assert.AreEqual(0, c.TuckStyle, "the table's fists before any tuck");
            var seen = new bool[ArmCarriage.TuckStyles];
            int last = -1;
            double y = 0;
            for (int tuck = 0; tuck < 30; tuck++)
            {
                y = Ride(c, 0.5, 15, y0: y, tuck: true);
                Assert.AreNotEqual(last, c.TuckStyle, "never the same way twice running");
                seen[last = c.TuckStyle] = true;
                y = Ride(c, 0.5, 15, y0: y);
            }
            Assert.That(seen, Has.All.True, "every way turns up");
        }

                [Test]
        public void TwoTucksHoldTheirFistsDifferently()
        {
            ArmCarriage a = Tuck(0, seconds: 0.1), b = Tuck(53.1, seconds: 0.1);
            Assert.AreNotEqual(a.Draw(ArmCarriage.Left).SwingDeg, b.Draw(ArmCarriage.Left).SwingDeg);
            double most = 0;
            for (int run = 0; run < 30; run++)
                most = Math.Max(most, Math.Abs(Tuck(run * 7.3, seconds: 0.1).Draw(ArmCarriage.Right).ElbowDeg));
            Assert.Greater(most, 10, "a tuck's draw is wider than a move's 10 degrees");
        }
    }
}
