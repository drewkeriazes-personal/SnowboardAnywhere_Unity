using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The ride's input rules: dead zones, keys and stick merged, the trigger depth, the jump-lean swap, press balance.</summary>
    public sealed class RideMappingTests
    {
        static Rider OnSnow() => new Rider(null, null) { OnGround = true, IsOnFoot = false, PressMode = PressMode.On };

        [Test]
        public void TheStickHasOneDeadZoneRescaledToFullTilt([Values(-1, 1)] int way)
        {
            var m = new RideMapping();
            var r = OnSnow();
            double Steer(float x) => m.Map(new RideSnapshot { StickX = way * x }, r).Steer * way;
            Assert.AreEqual(0, Steer(0), "at rest");
            Assert.AreEqual(0, Steer(0.12f), "inside the dead zone");
            Assert.AreEqual(0.0124, Steer(0.13f), 1e-3, "and from nothing just past it");
            Assert.AreEqual(0.5, Steer(0.5225f), 1e-6, "half way");
            Assert.AreEqual(1, Steer(0.925f), 1e-6, "a stick that never reads 1 is still all the way over");
            Assert.AreEqual(1, Steer(1));
            Assert.AreEqual(0, m.Map(new RideSnapshot { StickX = float.NaN, StickY = float.NaN }, r).Steer, "a pad that reads nothing");
            m.Dead = 0.6f;
            Assert.AreEqual(0, m.Map(new RideSnapshot { StickX = 0.59f }, r).Steer, "a wider dead zone from the settings");
        }

        [TestCase(0, 0.13f, true)]
        [TestCase(1, 0.36f, false)]
        [TestCase(-1, 0.36f, false)]
        [TestCase(1, -0.36f, false)]
        [TestCase(1, 0.4f, true)]
        public void InAHardTurnAThumbALittleForwardMeansNothing(float x, float y, bool meant)
        {
            var r = OnSnow();
            r.SnowTriggers = SnowTriggers.Dig;
            var i = new RideMapping().Map(new RideSnapshot { StickX = x, StickY = y }, r);
            Assert.AreEqual(meant, i.Fore != 0);
            Assert.AreEqual(x, i.Steer, 1e-12, "the turn is all there");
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
            Assert.IsFalse(m.Map(new RideSnapshot { StickY = 0.52f }, r).Tuck, "under half after the dead zone");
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
            Assert.AreEqual(-1, back.Balance, "the stick's fore-aft balances a held jump's load");
            Assert.AreEqual(0, back.PressButton, "W / S are no press button");
        }

        [Test]
        public void TheTriggersAskTheBoardAcrossARailAsDeepAsTheyArePulled()
        {
            var m = new RideMapping();
            var r = OnSnow();
            var i = m.Map(new RideSnapshot { AcrossLeft = 0.65f, AcrossRight = 1 }, r);
            Assert.AreEqual(0.5, i.AcrossLeft, 1e-6, "half way from the dead zone");
            Assert.AreEqual(1, i.AcrossRight, "a key");
            i = m.Map(new RideSnapshot { AcrossLeft = 0.3f, StickX = 1, StickY = -1 }, r);
            Assert.AreEqual((0.0, 0.0), (i.AcrossLeft, i.AcrossRight), "at the dead zone; and never the stick");
            i = m.Map(new RideSnapshot { Brake = 1, AcrossLeft = 1, Jump = 1 }, r);
            Assert.AreEqual((1.0, -1.0), (i.AcrossLeft, i.Lean), "on the snow L2 still loads an ollie");
        }

        [TestCase(JumpMode.Real, 0)]
        [TestCase(JumpMode.Arcade, 1)]
        public void OnARailATriggerWithTheJumpLoadsNoEnd(JumpMode mode, double lean)
        {
            var m = new RideMapping();
            var r = OnSnow();
            r.JumpMode = mode;
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 10, 0);
            var i = m.Map(new RideSnapshot { Brake = 1, AcrossLeft = 1, Jump = 1 }, r);
            Assert.AreEqual((true, -lean, false), (i.JumpHeld, i.Lean, i.Brake));
            i = m.Map(new RideSnapshot { Tuck = 1, AcrossRight = 1, Jump = 1 }, r);
            Assert.AreEqual((lean, false), (i.Lean, i.Tuck));
            Assert.AreEqual(-1, m.Map(new RideSnapshot { Brake = 1, Jump = 1 }, r).Lean, "a key that is only the brake still does");
            Assert.AreEqual(-1, m.Map(new RideSnapshot { Brake = 1, AcrossLeft = 1, StickY = -1, Jump = 1 }, r).Lean, "and so does the stick");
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
        public void TheJumpKeepsThePressButtonApartFromItsLean()
        {
            var m = new RideMapping();
            var i = m.Map(new RideSnapshot { Jump = 1, Brake = 1, PressNose = 1 }, OnSnow());
            Assert.AreEqual(-1, i.Lean, "S picks the ollie over the press button's lean");
            Assert.AreEqual(1, i.PressButton, "the button the sim cancels the jump with");
            Assert.AreEqual(-1, i.Balance, "S balances a held jump's load");
            var off = m.Map(new RideSnapshot { Jump = 1, Brake = 1 }, new Rider(null, null) { PressMode = PressMode.Off });
            Assert.AreEqual(0, off.Balance, "no balance with Press balance Off");
            Assert.AreEqual(-1, off.Lean, "the ollie lean as before");
        }

        [Test]
        public void BalanceFromTheStickIsTheStickAloneNotItsForcedTuck()
        {
            var m = new RideMapping();
            // 0.7 is 0.72 of the way from the dead zone to full tilt: past half, so the stick forces a tuck
            var i = m.Map(new RideSnapshot { PressNose = 1, StickY = 0.7f }, OnSnow());
            double v = 0.7f;
            double padY = (v - 0.12f) / (0.925 - 0.12f);
            Assert.That(padY, Is.GreaterThan(0.5), "the stick forces a tuck");
            Assert.AreEqual(padY, i.Balance, 1e-12, "no key term from the forced tuck");
            Assert.IsFalse(i.Tuck);
        }

        [Test]
        public void APartTriggerGivesAPartDepth()
        {
            var i = new RideMapping().Map(new RideSnapshot { Tuck = 0.65f, Brake = 0.65f }, OnSnow());
            Assert.IsTrue(i.Tuck && i.Brake, "past the dead zone both count as held");
            double half = (0.65f - 0.3f) / (1 - (double)0.3f);
            Assert.AreEqual(0.5, half, 1e-6, "0.65 is half way from the 0.3 dead zone to a full pull");
            Assert.AreEqual(half, i.TuckDepth, 1e-12);
            Assert.AreEqual(half, i.BrakeDepth, 1e-12);
        }

        [Test]
        public void TheDepthStartsAtTheDeadZone()
        {
            var m = new RideMapping();
            var at = m.Map(new RideSnapshot { Brake = 0.3f }, OnSnow());
            Assert.IsFalse(at.Brake, "at the dead zone");
            Assert.AreEqual(1, at.BrakeDepth, "not held: the sim's default");
            var just = m.Map(new RideSnapshot { Brake = 0.31f }, OnSnow());
            Assert.IsTrue(just.Brake);
            Assert.That(just.BrakeDepth, Is.GreaterThan(0).And.LessThan(0.02), "a brush past the tick is a brush of brake");
        }

        [Test]
        public void TheDeadZoneSettingMovesTheDepth()
        {
            var m = new RideMapping { TrigDead = 0.5f };
            Assert.AreEqual(0.5, m.Map(new RideSnapshot { Tuck = 0.75f }, OnSnow()).TuckDepth, 1e-6);
            m.TrigDead = 0.7f;
            Assert.AreEqual(1, m.Map(new RideSnapshot { Tuck = 1 }, OnSnow()).TuckDepth, 1e-12, "the slider's maximum");
            Assert.AreEqual(1, m.Map(new RideSnapshot { Tuck = 1.2f }, OnSnow()).TuckDepth, "capped at a full pull");
        }

        [Test]
        public void KeysAndAFullPullAreFullDepth()
        {
            var i = new RideMapping().Map(new RideSnapshot { Tuck = 1, Brake = 1 }, OnSnow());
            Assert.AreEqual(1, i.TuckDepth);
            Assert.AreEqual(1, i.BrakeDepth);
        }

        [Test]
        public void TheStickPastHalfIsFullDepth()
        {
            var m = new RideMapping();
            Assert.AreEqual(1, m.Map(new RideSnapshot { StickY = 1 }, OnSnow()).TuckDepth);
            Assert.AreEqual(1, m.Map(new RideSnapshot { Tuck = 0.4f, StickY = 1 }, OnSnow()).TuckDepth, "over a part trigger");
            Assert.AreEqual(1, m.Map(new RideSnapshot { Brake = 0.4f, StickY = -1 }, OnSnow()).BrakeDepth);
        }

        [Test]
        public void ALetGoButtonLeavesDepthOne()
        {
            var m = new RideMapping();
            m.Map(new RideSnapshot { Tuck = 0.5f, Brake = 0.5f }, OnSnow());
            var i = m.Map(new RideSnapshot(), OnSnow());
            Assert.AreEqual(1, i.TuckDepth, "a script that sets only Tuck after Read gets a full tuck");
            Assert.AreEqual(1, i.BrakeDepth);
        }

        /// <summary>however the thumb or the keys say forward, it is one number, on Classic triggers and on the new ones</summary>
        [Test]
        public void ForwardIsTheStickTheKeyOrBothTriggers([Values] SnowTriggers how)
        {
            var r = OnSnow();
            r.JumpMode = JumpMode.Real; r.SnowTriggers = how;
            double Ahead(RideSnapshot s) => new RideMapping().Map(s, r).Ahead;
            Assert.AreEqual(1, Ahead(new RideSnapshot { StickY = 1 }), 1e-12);
            Assert.AreEqual(0.5, Ahead(new RideSnapshot { StickY = 0.5225f }), 1e-6, "how far the stick is");
            Assert.AreEqual(1, Ahead(new RideSnapshot { Tuck = 1 }), "the key");
            Assert.AreEqual(1, Ahead(new RideSnapshot { AcrossLeft = 1, AcrossRight = 1, Tuck = 1, Brake = how == SnowTriggers.Classic ? 0 : 1 }), "both triggers");
            Assert.AreEqual(0, Ahead(new RideSnapshot()));
            Assert.AreEqual(0, Ahead(new RideSnapshot { StickY = -1 }), "back");
            Assert.AreEqual(0, Ahead(new RideSnapshot { StickX = 1 }), "a turn");
            Assert.AreEqual(0, Ahead(new RideSnapshot { StickY = 1, Jump = 1 }), "a nollie");
            if (how != SnowTriggers.Classic) Assert.AreEqual(0, Ahead(new RideSnapshot { AcrossLeft = 1, Brake = 1 }), "one trigger");
        }

        /// <summary>the drawers fold him into the tuck they read here; one foot out he stands, and with skating on his own off nothing changes</summary>
        [Test]
        public void SkatingOnHisOwnHeIsNotDrawnTucked([Values] bool auto, [Values] bool footOut)
        {
            var r = OnSnow();
            r.SkateTune = auto ? SkateTune.Real : SkateTune.Off;
            r.Skate = footOut ? SkateState.On : SkateState.None;
            Assert.AreEqual(!(auto && footOut), new RideMapping().Map(new RideSnapshot { Tuck = 1 }, r).Tuck);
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

        /// <summary>
        /// The Cross that pressed Resume, still held, read as RideControls reads it (a muted button's travel left out): no
        /// charge while held, no release edge (so no pop) when let go, and a fresh press charges (TS padMute)
        /// </summary>
        [Test]
        public void AButtonHeldThroughAHandBackIsNoJumpUntilPressedAgain()
        {
            var m = new RideMapping();
            var r = OnSnow();
            var mute = new PadMute<string>();
            float cross = 1;
            RideSnapshot Frame()
            {
                mute.Release(_ => cross);
                return new RideSnapshot { Jump = mute.Muted("Cross") ? 0 : cross };
            }
            mute.Mute("Cross", cross);
            for (int i = 0; i < 3; i++) Assert.IsFalse(m.Map(Frame(), r).JumpHeld, "held through the hand-back: no charge");
            cross = 0;
            Assert.IsFalse(m.Map(Frame(), r).JumpReleased, "let go: no pop");
            cross = 1;
            Assert.IsTrue(m.Map(Frame(), r).JumpHeld, "pressed again: a jump");
        }
    }
}
