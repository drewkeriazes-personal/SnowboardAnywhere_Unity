using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>L2 and R2 on the snow, by hands on a pad through the game's own mapping: the swing, the stop, the dig and the tuck.</summary>
    public class SwingTests
    {
        const SnowTriggers Classic = SnowTriggers.Classic, Plain = SnowTriggers.Swing, Dig = SnowTriggers.Dig;
        static readonly SnowTriggers[] Both = { Plain, Dig };

        static void Pull(SwingHands h, double side, double travel) { h.L2 = side < 0 ? travel : 0; h.R2 = side > 0 ? travel : 0; }

        static double Metres(double v, SnowTriggers how, On on, double travel)
        {
            var h = new SwingHands(v, how, on);
            double d = 0;
            h.Ride(10, s => { s.L2 = travel; if (s.R.Speed > 0.5) d += s.R.Speed * DT; });
            Assert.That(h.R.Speed, Is.LessThan(0.6), "he stops");
            Assert.That(h.Falls, Is.Empty);
            return d;
        }

        static double Lost(SnowTriggers how, double travel) =>
            new SwingHands(15, how).Ride(1.5).R.Speed - new SwingHands(15, how).Ride(1.5, s => s.L2 = s.T < 0.5 ? travel : 0).R.Speed;

        [Test]
        public void ASqueezeSwingsTheBoardToItsSideAsFarAsItIsDeep([ValueSource(nameof(Both))] SnowTriggers how, [Values(-1, 1)] int side)
        {
            double At(double travel) => new SwingHands(15, how).Ride(0.5, s => Pull(s, side, travel)).Off * side;
            Assert.That(At(0.06), Is.InRange(0.3, 2), "the faintest touch");
            Assert.That(At(0.2), Is.EqualTo(8).Within(1.5));
            Assert.That(At(0.5), Is.EqualTo(37).Within(2));
            Assert.That(At(0.81), Is.EqualTo(84).Within(1), "all the way across before the end of the pull");
            Assert.That(At(1), Is.EqualTo(84).Within(1), "and the rest of the pull leaves it there");
        }

        [Test]
        public void ItComesRoundAtHisPaceAndBackWhenLetGo([ValueSource(nameof(Both))] SnowTriggers how)
        {
            var h = new SwingHands(15, how).Ride(0.06, s => s.R2 = 1);
            Assert.That(h.Off, Is.GreaterThan(1), "the finger is answered at once");
            h.Ride(0.1);
            Assert.That(h.Off, Is.InRange(5, 30), "but he brings the board round, it does not snap");
            h.Ride(0.1);
            Assert.That(h.Off, Is.InRange(40, 65));
            h.Ride(0.19);
            Assert.That(h.Off, Is.EqualTo(84).Within(3), "across within 0.45 s");
            h.Ride(0.4, s => s.R2 = 0);
            Assert.That(h.Off, Is.EqualTo(0).Within(0.5));
            Assert.That((h.R.BrakeSide, h.R.Triggers.Swung), Is.EqualTo((0.0, false)));
        }

        [Test]
        public void SideToSideGoesThroughTheMiddleWithNoJumpAndNoTuck(
            [ValueSource(nameof(Both))] SnowTriggers how, [Values(0, 0.1, 0.2)] double lap)
        {
            double last = 0, most = 0;
            bool tucked = false;
            var h = new SwingHands(12, how).Ride(2.4, s =>
            {
                double u = s.T % 0.4; bool left = (int)(s.T / 0.4) % 2 == 0;
                s.L2 = left || s.T > 0.4 && u < lap ? 0.9 : 0; s.R2 = !left || s.T > 0.4 && u < lap ? 0.9 : 0;
                most = Math.Max(most, Math.Abs(s.Off - last)); last = s.Off;
                tucked |= s.R.Triggers.Tucked;
            });
            Assert.That(most, Is.LessThan(16), "degrees in one frame");
            Assert.That((tucked, h.Falls.Count), Is.EqualTo((false, 0)));
        }

        [Test]
        public void AFullPullStopsHimNearlyAsTheBrakeDoesAndDugInShorter([Values(10, 20)] double v, [Values(0, 1, 2)] int on)
        {
            double brake = Metres(v, Classic, (On)on, 1);
            Assert.That(Metres(v, Plain, (On)on, 1), Is.InRange(brake, 1.2 * brake));
            Assert.That(Metres(v, Dig, (On)on, 1), Is.LessThan(0.9 * brake));
            foreach (var how in Both)
                Assert.That(Metres(v, how, (On)on, 0.8), Is.GreaterThan(1.35 * Metres(v, how, (On)on, 1)), "just across he slides; the rest of the pull is the brake");
        }

        [Test]
        public void ALightSqueezeSkimsOnlyWithTheDig()
        {
            Assert.That(Lost(Dig, 0.5), Is.LessThan(0.75 * Lost(Plain, 0.5)));
            Assert.That(Lost(Dig, 1), Is.GreaterThan(1.15 * Lost(Plain, 1)), "half a second; a stop shows all of it");
        }

        [Test]
        public void ASlammedTriggerBuildsUpAndAHeldOneReachesAllOfIt([ValueSource(nameof(Both))] SnowTriggers how)
        {
            double Hardest(double from, double to, bool slammed)
            {
                double was = 0, most = 0;
                new SwingHands(15, how) { Raw = true }.Ride(to, s =>
                {
                    if (s.T > from) most = Math.Max(most, (was - s.R.Speed) / DT);
                    was = s.R.Speed; s.R2 = slammed ? 1 : Math.Min(1, s.T / 0.4);
                });
                return most;
            }
            double all = Hardest(0.5, 0.9, false);
            TestContext.WriteLine($"{how} | {Hardest(0, 0.2, true) / all}");
            Assert.That(Hardest(0, 0.2, true), Is.LessThan((how == Dig ? 0.4 : 0.55) * all), "slammed, it does not bite at once");
            Assert.That(Hardest(0, 0.6, true), Is.GreaterThan(0.93 * all), "held, it gets there");
        }

        [Test]
        public void TheStickHoldsTheLineAndNeverSetsHowHardItBites([Values(-1, 1)] int side)
        {
            var straight = new SwingHands(15, Plain).Ride(0.8, s => Pull(s, side, 0.55));
            Assert.That(Math.Abs(straight.Turned), Is.LessThan(1));
            double most = 0;
            foreach (var (how, travel) in new[] { (Plain, 1.0), (Dig, 0.8) })
                new SwingHands(15, how).Ride(0.8, s => { Pull(s, side, travel); s.X = side; most = Math.Max(most, Math.Abs(s.R.BrakeMod)); });
            Assert.That(most, Is.LessThan(0.06), "only the end of the pull digs");
            var bent = new SwingHands(15, Plain).Ride(0.8, s => { Pull(s, side, 0.55); s.X = side; });
            Assert.That(bent.Turned * side, Is.GreaterThan(5), "it bends it");
        }

        [Test]
        public void DiggingOnATurnHoldsHarderThanTheCarveNoMoreThanTheSquats([Values(-1, 1)] int side, [Values] bool limit)
        {
            double Turn(float squat, double pull)
            {
                var h = new SwingHands(15, Dig);
                if (!limit) h.R.EdgeTune = EdgeTune.Off;
                h.Ride(1.5, s => { s.X = s.T > 0.2 ? side : 0; s.Now.Grab = s.T > 0.2 ? squat : 0; Pull(s, side, s.T > 0.7 ? pull : 0); });
                Assert.That(h.Falls, Is.Empty);
                return h.Turned * side;
            }
            // a squat's extra turn starts once he is over the edge, which takes longer with the limit; what it holds then is the same
            Assert.That(Turn(0, 1), Is.GreaterThan(1.1 * Turn(0, 0)).And.LessThan((limit ? 1.08 : 1.03) * Turn(1, 0)));
        }

        [Test]
        public void TooHardForTheSnowAtSpeedStillWashesOut()
        {
            var h = new SwingHands(25, Dig, On.Ice).Ride(2, s => { s.X = s.T > 0.2 ? 1 : 0; s.R2 = s.T > 0.7 ? 1 : 0; });
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Washout }));
        }

        [TestCase(1, 0.0, true, TestName = "against the edge he is squatting into")]
        [TestCase(1, -9.0, false, TestName = "against it, the stick let go as he squeezes")]
        [TestCase(-1, 0.0, false, TestName = "into the turn")]
        public void AcrossAgainstAHardCarveAtSpeedCatches(int stick, double letGo, bool catches)
        {
            foreach (var how in Both)
            {
                var h = new SwingHands(15, how).Ride(1.6, s => { s.Now.Grab = 1; s.X = letGo == 0 || s.T < 0.85 ? stick : 0; s.L2 = s.T > 0.8 ? 0.8 : 0; });
                Assert.That(h.Falls, Is.EqualTo(catches ? new[] { FallReason.Catch } : new FallReason[0]), how.ToString());
            }
            var slow = new SwingHands(6, Dig).Ride(1.2, s => { s.Now.Grab = 1; s.X = stick; s.L2 = s.T > 0.8 ? 0.8 : 0; });
            Assert.That(slow.Falls, Is.Empty, "slow, it never does");
        }

        [Test]
        public void AnOrdinaryCheckNeverCatches([ValueSource(nameof(Both))] SnowTriggers how, [Values(0, 1, 2)] int on)
        {
            foreach (double v in new[] { 5.0, 15, 25 })
                foreach (double travel in new[] { 0.45, 0.72, 1 })
                {
                    var h = new SwingHands(v, how, (On)on);
                    h.Ride(3, s => Pull(s, (int)s.T % 2 * 2 - 1, s.T % 1 < 0.45 ? travel : 0));
                    Assert.That(h.Falls, Is.Empty, $"{v} m/s, {travel}");
                }
        }

        [Test]
        public void BothTogetherAreATuckWithTheBoardStill([ValueSource(nameof(Both))] SnowTriggers how, [Values(0, 0.02, 0.05)] double late)
        {
            double most = 0;
            bool reads = false;
            var h = new SwingHands(15, how).Ride(2.5, s =>
            {
                s.L2 = s.T > 0.3 && s.T < 1.6 ? 0.8 : 0; s.R2 = s.T > 0.3 + late && s.T < 1.6 + late ? 0.8 : 0;
                most = Math.Max(most, Math.Abs(s.Off));
                if (s.T < 1 || s.T > 1.1) return;
                Assert.That(s.R.Triggers.Tucked && s.R.BrakeMod == 0, "a tuck, and no dig");
                reads |= s.Map.Map(s.Now, s.R).Tuck;
            });
            Assert.That(most, Is.LessThan(3), "degrees, going in and coming out");
            Assert.That(reads, "the body, the camera and the sound see it");
            Assert.That(h.R.Triggers.Tucked, Is.False);
        }

        [Test]
        public void ATuckHeldDownTheMountainStaysOneOnTiredFingers()
        {
            var h = new SwingHands(15, Dig).Ride(0.5, s => s.L2 = s.R2 = 0.8);
            h.Raw = true;
            h.Ride(20, s =>
            {
                s.L2 = 0.34 + 0.12 * Math.Sin(s.T * 31); s.R2 = 0.34 + 0.12 * Math.Sin(s.T * 23);
                Assert.That(s.R.Triggers.Tucked, $"{s.T}");
                Assert.That(Math.Abs(s.Off), Is.LessThan(1));
            });
        }

        /// <summary>a resting finger's tremble on both triggers: the board hardly moves, no tuck, and the other trigger works</summary>
        [Test]
        public void FingersRestingOnTheTriggersDoNothing([ValueSource(nameof(Both))] SnowTriggers how)
        {
            double most = 0;
            bool tucked = false;
            void Rest(SwingHands s) { s.L2 = 0.05 + 0.03 * Math.Sin(s.T * 37); s.R2 = 0.05 + 0.03 * Math.Sin(s.T * 29); }
            var h = new SwingHands(12, how) { Raw = true }.Ride(4, s =>
            {
                Rest(s);
                most = Math.Max(most, Math.Abs(s.Off)); tucked |= s.R.Triggers.Tucked;
            });
            Assert.That((most < 2, tucked), Is.EqualTo((true, false)), $"{most} degrees");
            h.Ride(0.5, s => { Rest(s); s.R2 = 0.81; });
            Assert.That(h.Off, Is.EqualTo(84).Within(3));
            h.Ride(0.6, s => { Rest(s); s.L2 = s.R2 = 0.8; });
            Assert.That(h.R.Triggers.Tucked, "and both pulled are still a tuck");
        }

        [Test]
        public void NoiseBelowATouchMovesNothing()
        {
            var h = new SwingHands(12, Dig) { Raw = true }.Ride(1, s => s.L2 = 0.02);
            Assert.That((h.R.BrakeAmt, h.R.Triggers.Side), Is.EqualTo((0.0, 0.0)));
        }

        /// <summary>a slow squeeze goes across smoothly: no step where a trigger used to start to count</summary>
        [Test]
        public void ASlowSqueezeHasNoStepInIt()
        {
            double last = 0, most = 0;
            new SwingHands(12, Dig) { Raw = true }.Ride(2, s =>
            {
                s.R2 = s.T / 2;
                most = Math.Max(most, Math.Abs(s.Off - last)); last = s.Off;
            });
            Assert.That(most, Is.LessThan(2.5), "degrees in one frame");
            Assert.That(last, Is.EqualTo(84).Within(1));
        }

        [Test]
        public void ATuckIsAsFastAsTodays() =>
            Assert.That(new SwingHands(15, Dig).Ride(4, s => s.L2 = s.R2 = 0.8).R.Speed,
                Is.EqualTo(new SwingHands(15, Classic).Ride(4, s => s.R2 = 1).R.Speed).Within(1).Percent);

        [Test]
        public void TheRiderMakesTheTuckOfTheTwoDepthsHimself()
        {
            double Speed(Input i)
            {
                var r = new SwingHands(15, Dig).R;
                for (int k = 0; k < 240; k++) r.Update(DT, i);
                return r.Speed;
            }
            Assert.That(Speed(new Input { AcrossLeft = 1, AcrossRight = 1 }), Is.EqualTo(Speed(new Input { Tuck = true })).Within(0.01));
        }

        [TestCase(0, true, TestName = "a tuck and a brake with a button of their own are as they were")]
        [TestCase(1, false, TestName = "and give way to a swing")]
        public void TheirOwnButtons(float swing, bool heard)
        {
            var h = new SwingHands(12, Dig).Ride(0.1);
            Assert.That(h.Map.Map(new RideSnapshot { Tuck = 1, AcrossLeft = swing }, h.R).Tuck, Is.EqualTo(heard));
            Assert.That(h.Map.Map(new RideSnapshot { Brake = 1, AcrossLeft = swing }, h.R).Brake, Is.EqualTo(heard));
        }

        [Test]
        public void AKeyHeldGoesDeeper()
        {
            double At(double seconds) => new SwingHands(15, Dig) { Raw = true }.Ride(seconds, s => { s.L2 = 1; s.Now.AcrossKey = true; }).Off;
            Assert.That(-At(0.15), Is.InRange(3, 40), "a tap");
            Assert.That(-At(0.35), Is.InRange(45, 84));
            Assert.That(-At(0.9), Is.EqualTo(84).Within(1));
        }

        /// <summary>the setting changed in the pause menu with the trigger down and the board across</summary>
        [Test]
        public void SwitchingMidSwingThrowsNobody(
            [Values] SnowTriggers from, [Values] SnowTriggers to, [Values(0.55, 1)] double travel, [Values] bool tuck)
        {
            void Hold(SwingHands s) { s.L2 = travel; s.R2 = tuck ? travel : 0; }
            var h = new SwingHands(15, from).Ride(0.6, Hold);
            h.R.SnowTriggers = to;
            double last = h.Off, most = 0;
            h.Ride(1.5, s => { most = Math.Max(most, Math.Abs(s.Off - last)); last = s.Off; });
            Assert.That(most, Is.LessThan(16), "degrees in one frame");
            Assert.That(h.Falls, Is.Empty);
            var set = new SwingHands(15, to).Ride(2.1, Hold);
            Assert.That(h.Off, Is.EqualTo(set.Off).Within(3), "and it is the new one at once");
        }

        [Test]
        public void NothingIsLeftOfItAfterACrashAResetOrOnFoot([Values(0, 1, 2)] int how)
        {
            var h = new SwingHands(12, Dig).Ride(0.5, s => s.L2 = 1);
            if (how == 0) h.R.Crash(1, why: FallReason.Washout);
            else if (how == 1) h.R.Reset(0, 0, 0, 1);
            else h.R.IsOnFoot = true;
            if (how != 1) h.Ride(DT);
            var s = h.R.Triggers;
            Assert.That((s.Swung, s.Side, s.Left.Time, s.Tucked), Is.EqualTo((false, 0.0, 0.0, false)));
        }

        [Test]
        public void ABadReadingMovesNothing()
        {
            var h = new SwingHands(12, Dig);
            var i = new Input { AcrossLeft = double.NaN, AcrossRight = double.NaN };
            for (int k = 0; k < 60; k++) h.R.Update(DT, i);
            Assert.That((h.R.Triggers.Tucked, h.R.BrakeAmt), Is.EqualTo((false, 0.0)));
            Assert.That(double.IsNaN(h.R.X + h.R.Speed + h.R.BoardYaw), Is.False);
        }

        [Test]
        public void ArcadeRidesAsItDid()
        {
            var runs = new[] { Classic, Dig }.Select(how =>
            {
                var h = new SwingHands(12, how);
                h.R.JumpMode = JumpMode.Arcade;
                h.Ride(3, s => { s.L2 = s.T < 1 ? 0.7 : 0; s.R2 = s.T > 0.8 && s.T < 2 ? 1 : 0; s.X = s.T > 1.5 ? 0.6 : 0; });
                return (h.R.X, h.R.Y, h.R.Vx, h.R.Vy, h.R.BoardYaw);
            }).ToArray();
            Assert.That(runs[1], Is.EqualTo(runs[0]));
        }

        [Test]
        public void HeldAtTheLipTheBoardComesStraightAndSwingsAgainAsHeLands()
        {
            var h = new SwingHands(12, Dig).Ride(0.5, s => s.L2 = 0.81);
            h.R.Vz += 4; h.R.OnGround = false;
            h.Ride(0.35);
            Assert.That((h.R.OnGround, h.R.Flip), Is.EqualTo((false, 0.0)), "a trigger does not flip him");
            Assert.That(Math.Abs(h.Off), Is.LessThan(1));
            for (int k = 0; k < 400 && !h.R.OnGround; k++) h.Step();
            h.Ride(0.6);
            Assert.That(h.Off, Is.EqualTo(-84).Within(3));
            Assert.That(h.Falls, Is.Empty);
        }

        [Test]
        public void InTheAirTheStickFlipsHim([Values(-1, 1)] int way)
        {
            var h = new SwingHands(12, Dig).Ride(0.2);
            h.R.Vz += 6; h.R.OnGround = false; h.R.FlipLoaded = true;
            h.Ride(0.5, s => s.Y = way);
            Assert.That(h.R.Flip * way, Is.GreaterThan(0.1));
        }
    }
}
