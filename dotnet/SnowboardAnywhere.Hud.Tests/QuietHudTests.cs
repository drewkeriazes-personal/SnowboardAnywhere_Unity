using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// when the quiet HUD speaks: the line on a new run, new snow or a stop, the key hints for the first minute and when he
    /// needs them
    /// </summary>
    public class QuietHudTests
    {
        const double Dt = 1 / 60.0;
        QuietHud _hud;
        RideMoment _now;

        [SetUp]
        public void Riding()
        {
            _hud = new QuietHud();
            _now = new RideMoment { Speed = 12, OnGround = true, Run = "Riva Ridge", Snow = SnowKind.groomed };
        }

        void Ride(double seconds)
        {
            for (double t = 0; t < seconds - Dt / 2; t += Dt) _hud.Update(Dt, _now);
        }

        /// <summary>past the first minute, with everything faded</summary>
        void Settle()
        {
            Ride(QuietHud.HintsFor + 1);
            Assert.AreEqual((0.0, 0.0), (_hud.Line, _hud.Hints), "only the speed, the gauge and the minimap are left");
        }

        /// <summary>the line is up now, and gone 4 s of quiet riding later</summary>
        void SpokeOnce(string why)
        {
            Assert.AreEqual(1, _hud.Line, why);
            Ride(QuietHud.LineFor - QuietHud.FadeFor - 0.1);
            Assert.AreEqual(1, _hud.Line, $"{why}: still up inside its 4 s");
            Ride(1);
            Assert.AreEqual(0, _hud.Line, $"{why}: then gone");
        }

        [Test]
        public void AllUpAtTheStartThenTheLineThenTheHints()
        {
            Assert.AreEqual((1.0, 1.0), (_hud.Line, _hud.Hints));
            Ride(6);
            Assert.AreEqual((0.0, 1.0), (_hud.Line, _hud.Hints), "the line goes first");
            Ride(QuietHud.HintsFor - 7);
            Assert.AreEqual(1, _hud.Hints, "the hints for the whole first minute");
            Ride(2);
            Assert.AreEqual(0, _hud.Hints);
        }

        [Test]
        public void ANewRunSpeaksAndRidingOffOneDoesNot()
        {
            Settle();
            _now.Run = "";
            Ride(1);
            Assert.AreEqual(0, _hud.Line, "off the run");
            _now.Run = "Riva Ridge";
            Ride(1);
            Assert.AreEqual(0, _hud.Line, "back on it from its edge");
            _now.Run = "Tourist Trap";
            Ride(QuietHud.FadeFor + 0.05);
            SpokeOnce("another run");
        }

        [Test]
        public void TheSameRunIsNewsAgainAfterALift()
        {
            Settle();
            _now.OnLift = true; _now.Run = "";
            Ride(10);
            Assert.AreEqual((0.0, 1.0), (_hud.Line, _hud.Hints), "on the lift: its keys, no news");
            _now.OnLift = false; _now.Run = "Riva Ridge";
            Ride(QuietHud.FadeFor + 0.05);
            SpokeOnce("the next lap");
        }

        [Test]
        public void NewSnowSpeaksOnceItHolds()
        {
            Settle();
            for (int i = 0; i < 10; i++)
            {
                _now.Snow = i % 2 == 0 ? SnowKind.ice : SnowKind.groomed;
                Ride(Conditions.HOLD - 0.1);
            }
            Assert.AreEqual(0, _hud.Line, "a patch under half a second is not news");
            _now.Snow = SnowKind.powder;
            Ride(Conditions.HOLD + QuietHud.FadeFor + 0.05);
            SpokeOnce("powder");
            _now.Moguls = true;
            Ride(Conditions.HOLD + QuietHud.FadeFor + 0.05);
            SpokeOnce("moguls");
        }

        [Test]
        public void SnowUnderAJumpIsNotRead()
        {
            Settle();
            _now.OnGround = false; _now.Snow = SnowKind.powder;
            Ride(2);
            Assert.AreEqual((0.0, 0.0), (_hud.Line, _hud.Hints), "nor is hanging in the air a stop");
            _now.Speed = 0;
            Ride(2);
            Assert.AreEqual((0.0, 0.0), (_hud.Line, _hud.Hints));
        }

        [Test]
        public void StandingStillBringsBothBackUntilHeRides()
        {
            Settle();
            _now.Speed = 0.2;
            Ride(QuietHud.StillFor - 0.1);
            Assert.AreEqual((0.0, 0.0), (_hud.Line, _hud.Hints), "a slow turn is no stop");
            Ride(30);
            Assert.AreEqual((1.0, 1.0), (_hud.Line, _hud.Hints), "for as long as he stands");
            _now.Speed = 10;
            Ride(QuietHud.FadeFor + 0.05);
            Assert.AreEqual(0, _hud.Hints);
            SpokeOnce("setting off");
        }

        [Test]
        public void TheHintsAreBackOnFootAndByALift()
        {
            Settle();
            _now.LiftNearby = true;
            Ride(1);
            Assert.AreEqual((0.0, 1.0), (_hud.Line, _hud.Hints), "by a lift");
            _now.LiftNearby = false;
            Ride(1);
            Assert.AreEqual(0, _hud.Hints);
            _now.OnFoot = true; _now.Speed = 1.5;
            Ride(1);
            Assert.AreEqual((0.0, 1.0), (_hud.Line, _hud.Hints), "walking");
        }

        [Test]
        public void OnlyRidingCountsToTheMinute()
        {
            _now.Speed = 0;
            Ride(100);
            _now.Speed = 2; _now.OnFoot = true;
            Ride(100);
            _now.OnFoot = false; _now.OnLift = true;
            Ride(100);
            _now.OnLift = false; _now.Speed = double.NaN;
            Ride(100);
            _now.Speed = 12;
            Ride(QuietHud.HintsFor - 1);
            Assert.AreEqual(1, _hud.Hints, "standing, walking, a lift and a NaN are not riding");
            Ride(2);
            Assert.AreEqual(0, _hud.Hints);
        }

        [Test]
        public void ANewSessionStartsAllUp()
        {
            Settle();
            _hud.Start();
            Assert.AreEqual((1.0, 1.0), (_hud.Line, _hud.Hints));
            Ride(30);
            Assert.AreEqual((0.0, 1.0), (_hud.Line, _hud.Hints), "with a minute of its own");
        }

        [Test]
        public void ReadsTheRiderAndTheRun()
        {
            var r = new Rider(new PlaneGround(10), null);
            r.Reset(0, 0, 0);
            r.Speed = 7; r.Surface.Moguls = Conditions.MOGUL_SHOW;
            var stats = new RunStats(new Features(), new MemorySaveStore()) { current = "Riva Ridge" };
            var m = RideMoment.Of(r, stats, new HintState { OnGround = true, LiftNearby = true });
            Assert.AreEqual((7.0, true, true, r.Snow.kind), (m.Speed, m.Moguls, m.LiftNearby, m.Snow));
            Assert.AreEqual("", m.Run, "the last run's name stays in RunStats after it ends");
            stats.active = true;
            Assert.AreEqual("Riva Ridge", RideMoment.Of(r, stats, default).Run);
        }
    }
}
