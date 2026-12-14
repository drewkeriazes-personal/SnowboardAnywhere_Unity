using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The ride's input rules: dead zones, keys and stick merged, the jump-lean swap, press balance.</summary>
    public sealed class RideMappingTests
    {
        static Rider OnSnow() => new Rider(null, null) { OnGround = true, IsOnFoot = false, PressMode = PressMode.On };

        [Test]
        public void TheStickHasAPerAxisDeadZoneRescaledToFullTravel()
        {
            var m = new RideMapping();
            var r = OnSnow();
            Assert.AreEqual(0, m.Map(new RideSnapshot { StickX = 0.18f }, r).Steer, "inside the dead zone");
            Assert.AreEqual(1, m.Map(new RideSnapshot { StickX = 1 }, r).Steer, 1e-12, "full tilt");
            double v = 0.59f;
            Assert.AreEqual((v - 0.18f) / (1 - 0.18f), m.Map(new RideSnapshot { StickX = 0.59f }, r).Steer, 1e-12);
            m.Dead = 0.6f;
            Assert.AreEqual(0, m.Map(new RideSnapshot { StickX = 0.59f }, r).Steer, "a wider dead zone from the settings");
        }

        [Test]
        public void AButtonCountsPastTheTriggerDeadZone()
        {
            var m = new RideMapping();
            var r = OnSnow();
            Assert.IsFalse(m.Map(new RideSnapshot { Grab = 0.3f }, r).Grab, "at the dead zone");
            Assert.IsTrue(m.Map(new RideSnapshot { Grab = 0.31f }, r).Grab);
            m.TrigDead = 0.5f;
            Assert.IsFalse(m.Map(new RideSnapshot { Grab = 0.31f }, r).Grab, "the setting moves it");
        }

        [Test]
        public void KeysAndStickSteerTogetherClampedToOne()
        {
            var m = new RideMapping();
            var r = OnSnow();
            Assert.AreEqual(1, m.Map(new RideSnapshot { Right = 1, StickX = 1 }, r).Steer);
            Assert.AreEqual(-1, m.Map(new RideSnapshot { Left = 1 }, r).Steer);
            Assert.AreEqual(0, m.Map(new RideSnapshot { Left = 1, Right = 1 }, r).Steer);
        }

        [Test]
        public void TheStickPastHalfTucksOrBrakes()
        {
            var m = new RideMapping();
            var r = OnSnow();
            var up = m.Map(new RideSnapshot { StickY = 1 }, r);
            Assert.IsTrue(up.Tuck);
            Assert.IsFalse(up.Brake);
            var down = m.Map(new RideSnapshot { StickY = -1 }, r);
            Assert.IsTrue(down.Brake);
            Assert.IsFalse(down.Tuck);
            Assert.IsFalse(m.Map(new RideSnapshot { StickY = 0.5f }, r).Tuck, "under half after the dead zone");
        }

        [Test]
        public void JumpPlusTuckOrBrakeLeansInstead()
        {
            var m = new RideMapping();
            var r = OnSnow();
            var fwd = m.Map(new RideSnapshot { Jump = 1, Tuck = 1 }, r);
            Assert.AreEqual(1, fwd.Lean);
            Assert.IsFalse(fwd.Tuck);
            Assert.IsTrue(fwd.JumpHeld);
            var back = m.Map(new RideSnapshot { Jump = 1, StickY = -1 }, r);
            Assert.AreEqual(-1, back.Lean, "the stick's brake leans back too");
            Assert.IsFalse(back.Brake);
            Assert.AreEqual(0, back.Balance, "no balance while the jump is held");
        }

        [Test]
        public void TheJumpReleaseLatchesUntilTheSimTakesIt()
        {
            var m = new RideMapping();
            var r = OnSnow();
            m.Map(new RideSnapshot { Jump = 1 }, r);
            Assert.IsFalse(m.Input.JumpReleased);
            m.Map(new RideSnapshot(), r);
            Assert.IsTrue(m.Input.JumpReleased, "released");
            m.Map(new RideSnapshot(), r);
            Assert.IsTrue(m.Input.JumpReleased, "kept until a step consumes it");
            m.Input.JumpReleased = false;
            m.Map(new RideSnapshot(), r);
            Assert.IsFalse(m.Input.JumpReleased, "one release, one latch");
        }

        [Test]
        public void InvertSteerFlipsTheFinalSteer()
        {
            var m = new RideMapping { InvertSteer = true };
            Assert.AreEqual(-1, m.Map(new RideSnapshot { Right = 1 }, OnSnow()).Steer);
        }

        [Test]
        public void GrabAlsoSquats()
        {
            var m = new RideMapping();
            var r = OnSnow();
            var g = m.Map(new RideSnapshot { Grab = 1 }, r);
            Assert.IsTrue(g.Grab && g.Squat);
            var s = m.Map(new RideSnapshot { Squat = 1 }, r);
            Assert.IsTrue(s.Squat);
            Assert.IsFalse(s.Grab, "the squat-only slot never grabs");
        }

        [Test]
        public void AHeldPressTurnsForeAftIntoBalance()
        {
            var m = new RideMapping();
            var r = OnSnow();
            var keys = m.Map(new RideSnapshot { PressNose = 1, Tuck = 1 }, r);
            Assert.AreEqual(1, keys.Lean);
            Assert.AreEqual(1, keys.Balance);
            Assert.IsFalse(keys.Tuck, "the key balances instead of tucking");
            var both = m.Map(new RideSnapshot { PressTail = 1, Brake = 1, StickY = -1 }, r);
            Assert.AreEqual(-1, both.Balance, "clamped to -1");
        }

        [Test]
        public void BalanceFromTheStickIsTheStickAloneNotItsForcedTuck()
        {
            var m = new RideMapping();
            // 0.7 past the 0.18 dead zone is 0.63 of the travel: past half, so the stick forces a tuck (0.59 lands on 0.5)
            var i = m.Map(new RideSnapshot { PressNose = 1, StickY = 0.7f }, OnSnow());
            double v = 0.7f;
            double padY = (v - 0.18f) / (1 - 0.18f);
            Assert.That(padY, Is.GreaterThan(0.5), "the stick forces a tuck");
            Assert.AreEqual(padY, i.Balance, 1e-12, "no key term from the forced tuck");
            Assert.IsFalse(i.Tuck);
        }

        [TestCase(true, true, PressMode.On)]
        [TestCase(false, false, PressMode.On)]
        [TestCase(false, true, PressMode.Off)]
        public void NoBalanceOnFootInTheAirOrWithPressBalanceOff(bool onFoot, bool onGround, PressMode mode)
        {
            var m = new RideMapping();
            var r = new Rider(null, null) { IsOnFoot = onFoot, OnGround = onGround, PressMode = mode };
            var i = m.Map(new RideSnapshot { PressNose = 1, Tuck = 1 }, r);
            Assert.AreEqual(0, i.Balance);
            Assert.IsTrue(i.Tuck, "the key tucks as usual");
        }
    }
}
