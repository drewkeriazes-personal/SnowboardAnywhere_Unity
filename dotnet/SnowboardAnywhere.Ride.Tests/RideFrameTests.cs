using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>Which key takes a riding frame, and the order a ride frame calls the game in.</summary>
    public class RideFrameTests
    {
        const float Dt = 0.25f;

        FakeHost _host;
        RideModes _modes;
        int _frame;

        [SetUp]
        public void SetUp()
        {
            _host = new FakeHost();
            _modes = new RideModes(_host);
            _modes.Pick(Mode.free);
            _modes.Place();
            _host.Log.Clear();
        }

        /// <summary>one riding frame with these keys (the next frame number), the log cleared first</summary>
        void Frame(RideKeys keys = default)
        {
            _host.Log.Clear();
            keys.FrameCount = ++_frame;
            _modes.Frame(Dt, keys);
        }

        static readonly string[] StepCalls =
        {
            "FovBoost", "Ride", "CountRun", "FeedPad", "YetiFrame", "HoldPowder", "CrowdFrame", "EndFrame", "MaintainPeople",
        };

        [Test]
        public void AQuietFrameStepsTheRide()
        {
            Frame();
            var expected = new[] { "FrameStart", "RestartRing", "Strap", "Interact", "FeedPadLook", "ReadInput" };
            CollectionAssert.AreEqual(Join(expected, StepCalls, new[] { "HudFrame", "FrameEnd" }), _host.Log);
        }

        [Test]
        public void StepOrder()
        {
            _modes.Step(Dt, new Input(), false);
            CollectionAssert.AreEqual(StepCalls, _host.Log);
            Assert.True(_host.PadRiding, "on the board on the snow");
            Assert.True(_host.YetiLive);
            Assert.False(_host.YetiFrozen);
            Assert.False(_host.PowderHeld);
            Assert.AreEqual(true, _host.CrowdLive, "riding: a touch bumps");
        }

        [Test]
        public void OutrunCountsNoRunStats()
        {
            _modes.RideOutrun();
            _host.Log.Clear();
            _modes.Step(Dt, new Input(), false);
            CollectionAssert.DoesNotContain(_host.Log, "CountRun");
            CollectionAssert.Contains(_host.Log, "Ride");
        }

        [Test]
        public void AnIdleOutrunCountsRunStats()
        {
            _modes.Pick(Mode.outrun);
            _host.Log.Clear();
            _modes.Step(Dt, new Input(), false);
            CollectionAssert.Contains(_host.Log, "CountRun", "TS countsRunStats is !outrun.on: an Outrun not started counts");
        }

        [Test]
        public void TheBoostReachesTheRiderAndTheCamera()
        {
            _modes.RideOutrun();
            var r = _host.FakeRide.Rider;
            _modes.BoostKey();
            Assert.False(_modes.Outrun.boosting, "no adrenaline, no boost");
            _modes.Outrun.adrenaline = Outrun.BOOST_COST;
            _modes.BoostKey();
            _modes.Step(Dt, new Input(), false);
            Assert.True(r.Boost, "the rider feels it (less drag)");
            Assert.AreEqual(12, _host.Fov, "and the camera widens");

            _modes.End();
            _modes.Pick(Mode.outrun);
            _modes.Place();
            _modes.Step(Dt, new Input(), false);
            Assert.False(r.Boost, "a new run starts without it");
            Assert.AreEqual(0, _host.Fov);

            _modes.Pick(Mode.free);
            _modes.Place();
            _modes.BoostKey();
            _modes.Step(Dt, new Input(), false);
            Assert.False(r.Boost, "no boost outside Outrun");
            Assert.AreEqual(0, _host.Fov);
        }

        [Test]
        public void ACaughtRiderIsHeldAndNotCounted()
        {
            _modes.RideOutrun();
            _modes.Outrun.phase = OutrunPhase.caught;
            _host.Log.Clear();
            _modes.Step(Dt, new Input(), false);
            CollectionAssert.DoesNotContain(_host.Log, "Ride");
            CollectionAssert.DoesNotContain(_host.Log, "CountRun");
            Assert.AreEqual(1, _host.Log.IndexOf("Hold"), "the hold takes the ride's place, after the fov");
            Assert.False(_host.PadRiding);
            Assert.True(_host.PowderHeld);
            Assert.AreEqual(1, _host.OutrunView.Draws, "the held rider drawn by the mode");
        }

        [Test]
        public void TheEatSequenceHoldsThePowder()
        {
            _modes.RideOutrun();
            _host.OutrunView.Eating = true;
            _modes.Step(Dt, new Input(), false);
            Assert.True(_host.PowderHeld);
        }

        [Test]
        public void TheEatSequenceOwnsTheCameraAfterTheRig()
        {
            Assert.False(_modes.AfterCamera(), "free ride leaves the camera to the rig");
            _modes.RideOutrun();
            Assert.False(_modes.AfterCamera(), "the chase leaves the camera to the rig");
            _host.OutrunView.Eating = true;
            Assert.True(_modes.AfterCamera(), "caught, the eat sequence places the camera (TS OutrunMode.afterCamera)");
            _host.OutrunView.Eating = false;
            Assert.False(_modes.AfterCamera(), "the eat over, the rig has it again");
        }

        [Test]
        public void DetachedFeedsThePadNotRidingAndTheYetiNotLive()
        {
            _host.IsDetached = true;
            _modes.Step(Dt, new Input(), false);
            Assert.False(_host.PadRiding);
            Assert.False(_host.YetiLive);
            _host.IsDetached = false;
            _host.IsRopeVisible = false;
            _modes.Step(Dt, new Input(), false);
            Assert.True(_host.PadRiding);
            Assert.False(_host.YetiLive, "the yeti only tracks the rider while the rope is hidden");
        }

        [Test]
        public void OnALiftOrUnstrappedThePadIsNotRiding()
        {
            _host.FakeRide.OnLift = true;
            _modes.Step(Dt, new Input(), false);
            Assert.False(_host.PadRiding);
            Assert.AreEqual(false, _host.CrowdLive, "on a lift the crowd never bumps the rider");
            _host.FakeRide.OnLift = false;
            _host.FakeRide.Rider.StrapState = StrapState.Off;
            _modes.Step(Dt, new Input(), false);
            Assert.False(_host.PadRiding);
        }

        [Test]
        public void TheTrialFramesOnceInEitherMode()
        {
            _host.TimeTrials = true;
            _modes.SettingsChanged("timeTrials");
            _modes.Step(Dt, new Input(), false);
            Assert.AreEqual(1, _host.TrialView.Frames, "beside Free ride");
            _modes.RideCourse("c1");
            _modes.Step(Dt, new Input(), false);
            Assert.AreEqual(2, _host.TrialView.Frames, "as the mode, not again beside it");
        }

        [Test]
        public void FrozenFrameRunsNoClock()
        {
            _modes.RideCourse("c1");
            var t = _modes.Trial;
            t.state = TrialState.running;
            t.course = _host.Courses[0];
            t.time = 1;
            _host.Log.Clear();
            _modes.FrozenFrame(0.5f);
            Assert.AreEqual(1, t.time, "the run's clock waits");
            CollectionAssert.AreEqual(new[] { "FovBoost", "FeedPad", "YetiFrame", "CrowdFrame", "EndFrame", "MaintainPeople", "HudFrame" }, _host.Log);
            Assert.AreEqual(false, _host.CrowdLive, "under the recording: no bumps");
            Assert.False(_host.PadRiding);
            Assert.True(_host.YetiFrozen);
            Assert.AreEqual(1, _host.TrialView.Frames, "the gates still drawn");
        }

        [Test]
        public void ThePauseMenuTakesTheFrame()
        {
            _host.IsPaused = true;
            Frame(new RideKeys { Escape = true, Map = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "PadIdle", "CountFps" }, _host.Log, "the frame rate counts behind the menu");
            Frame(new RideKeys { Start = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "PadIdle", "CountFps", "HidePause", "MutePad" }, _host.Log,
                "Options resumes, from Settings over the pause too (the pause's hide closes it), and the buttons held then " +
                "are no riding press until let go (TS PausedState.exit padMute)");
        }

        [Test]
        public void EscOnTheFrameThePauseClosedDoesNotReopenIt()
        {
            _host.IsPaused = true;
            Frame(new RideKeys { Start = true });
            _host.IsPaused = false;
            _host.Log.Clear();
            _modes.Frame(Dt, new RideKeys { FrameCount = _frame, Escape = true });
            CollectionAssert.DoesNotContain(_host.Log, "OpenPause");
            Frame(new RideKeys { Escape = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "OpenPause" }, _host.Log);
        }

        [Test]
        public void ThePauseMenusOwnCloseIsNotAPress()
        {
            _modes.Unpaused(_frame + 1);
            CollectionAssert.AreEqual(new[] { "MutePad" }, _host.Log, "the Cross on Resume (any pause action) is no jump until let go");
            Frame(new RideKeys { Escape = true });
            CollectionAssert.DoesNotContain(_host.Log, "OpenPause");
        }

        [Test]
        public void TheLiftPickerTakesTheFrame()
        {
            _host.Picking = true;
            Frame(new RideKeys { Escape = true, Lift = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "PickerKey", "HudFrame" }, _host.Log);
        }

        [Test]
        public void TheReplayViewerTakesTheFrame()
        {
            _host.IsViewerOpen = true;
            Frame();
            CollectionAssert.AreEqual(new[] { "FrameStart", "ViewerFrame" }, _host.Log);
            foreach (var keys in new[] { new RideKeys { Escape = true }, new RideKeys { Start = true }, new RideKeys { Back = true },
                new RideKeys { Replay = true } })
            {
                Frame(keys);
                CollectionAssert.AreEqual(new[] { "FrameStart", "CloseViewer", "HudFrame" }, _host.Log);
            }
            _host.Blocked = "not during Outrun";
            Frame(new RideKeys { Replay = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "ViewerFrame" }, _host.Log, "K closes it only while it may open");
        }

        [Test]
        public void TheRewindTakesTheFrame()
        {
            _host.IsRewinding = true;
            _host.WantsRewind = true;
            Frame(new RideKeys { RewindHeld = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "RewindFrame" }, _host.Log);
            _host.WantsRewind = false;
            Frame();
            CollectionAssert.AreEqual(new[] { "FrameStart", "LandRewind", "YetiMoved" }, _host.Log, "let go: lands and rides on");
            _host.WantsRewind = true;
            Frame(new RideKeys { Escape = true, RewindHeld = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "LandRewind", "YetiMoved", "OpenPause" }, _host.Log);
        }

        [Test]
        public void EscWinsOverTheMap()
        {
            Frame(new RideKeys { Escape = true, Map = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "OpenPause" }, _host.Log);
        }

        [Test]
        public void ThePickersEscIsNotAPause()
        {
            _host.IsPickerFrame = true;
            Frame(new RideKeys { Escape = true, Map = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "OpenMap" }, _host.Log);
        }

        [Test]
        public void TheMapWinsOverTheRidingKeys()
        {
            Frame(new RideKeys { Map = true, RestartHeld = true, Replay = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "OpenMap" }, _host.Log);
        }

        [Test]
        public void ReplayStopsTheFrameUnlessBlocked()
        {
            Frame(new RideKeys { Replay = true, Piste = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "RestartRing", "YetiMoved", "OpenViewer" }, _host.Log);
            _host.Blocked = "ride a little first";
            Frame(new RideKeys { Replay = true });
            CollectionAssert.Contains(_host.Log, "Ride");
        }

        [Test]
        public void TheRewindKeyStartsTheRewind()
        {
            _host.WantsRewind = true;
            Frame(new RideKeys { RewindHeld = true, Piste = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "RestartRing", "StartRewind" }, _host.Log);
        }

        [Test]
        public void PisteLinesBeforeTheStrap()
        {
            Frame(new RideKeys { Piste = true });
            Assert.AreEqual(_host.Log.IndexOf("TogglePiste") + 1, _host.Log.IndexOf("Strap"));
        }

        [Test]
        public void OnTheClockWhileARunOrAChaseIsOn()
        {
            Assert.False(_modes.OnTheClock, "free riding");
            _host.TimeTrials = true;
            _modes.SettingsChanged("timeTrials");
            Assert.False(_modes.OnTheClock, "the gates are out and he has not started");
            _modes.Trial.state = TrialState.running;
            Assert.True(_modes.OnTheClock);
        }

        [Test]
        public void UnstrapStopsTheRunButNotTheYeti()
        {
            _host.TimeTrials = true;
            _modes.SettingsChanged("timeTrials");
            _modes.Trial.state = TrialState.running;
            _modes.Trial.course = _host.Courses[0];
            _host.StrapStarts = true;
            Frame(new RideKeys { Board = true });
            CollectionAssert.AreEqual(new[] { "Unstrapped" }, _host.Cancels);
            CollectionAssert.DoesNotContain(_host.Log, "YetiMoved");
        }

        [Test]
        public void InteractOpeningThePickerStopsTheFrame()
        {
            _host.InteractOpensPicker = true;
            Frame(new RideKeys { Lift = true });
            CollectionAssert.AreEqual(new[] { "FrameStart", "RestartRing", "Strap", "Interact", "HudFrame" }, _host.Log);
        }

        [Test]
        public void RestartFiresOnceAfterTheHold()
        {
            var held = new RideKeys { RestartHeld = true };
            Frame(held);
            Frame(held);
            CollectionAssert.Contains(_host.Log, "Ride");
            Frame(held); // 0.75 s: past the 0.6 s hold
            CollectionAssert.Contains(_host.Log, "Placed");
            CollectionAssert.DoesNotContain(_host.Log, "Ride", "the frame the hold fires places the rider and does not step");
            Frame(held);
            CollectionAssert.DoesNotContain(_host.Log, "Placed", "once per hold");
            CollectionAssert.Contains(_host.Log, "Ride");
        }

        [Test]
        public void APauseFrameRestartsTheHold()
        {
            var held = new RideKeys { RestartHeld = true };
            Frame(held);
            Frame(held);
            _host.IsPaused = true;
            Frame(held);
            _host.IsPaused = false;
            Frame(held);
            CollectionAssert.DoesNotContain(_host.Log, "Placed", "the hold counts again from the frame after the menu");
            Assert.That(_host.Ring, Is.Null.Or.LessThan(0.6));
        }

        [Test]
        public void TrialAndBoostKeysActBeforeTheStep()
        {
            _host.TimeTrials = true;
            _modes.SettingsChanged("timeTrials");
            Frame(new RideKeys { Trial = true });
            Assert.That(_host.Log.IndexOf("Placed"), Is.GreaterThan(0).And.LessThan(_host.Log.IndexOf("Ride")));
        }

        static string[] Join(params string[][] parts)
        {
            var all = new System.Collections.Generic.List<string>();
            foreach (var p in parts) all.AddRange(p);
            return all.ToArray();
        }
    }
}
