using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>The moves between modes: pick, place, end, restart, Free ride, the pause menu's Mode, T, boost, the map.</summary>
    public class RideModesTests
    {
        FakeHost _host;
        RideModes _modes;

        [SetUp]
        public void SetUp()
        {
            _host = new FakeHost();
            _modes = new RideModes(_host);
        }

        /// <summary>the picked mode placed at its start, with the log cleared</summary>
        void Ride(Mode m)
        {
            _modes.Pick(m);
            _modes.Place();
            _host.Log.Clear();
        }

        /// <summary>a trial run going on <paramref name="c"/>, so a cancel reports its reason</summary>
        void Running(string courseId = "c1")
        {
            var t = _modes.Trial;
            t.state = TrialState.running;
            t.course = _host.Courses.Find(c => c.id == courseId);
        }

        [Test]
        public void NeedsAHost() => Assert.Throws<ArgumentNullException>(() => new RideModes(null));

        [Test]
        public void PickRidesEachMode()
        {
            _modes.Pick(Mode.free);
            Assert.AreEqual(Mode.free, _modes.Current);
            Assert.False(_modes.TrialsOn, "no gates in Free ride with the setting off");
            _modes.Pick(Mode.trial);
            Assert.AreEqual(Mode.trial, _modes.Current);
            Assert.True(_modes.EnsureTrial().Attached, "the trial mode's gates are out");
            _modes.Pick(Mode.outrun);
            Assert.AreEqual(Mode.outrun, _modes.Current);
            Assert.False(_modes.EnsureTrial().Attached, "Outrun detaches the gates");
            Assert.False(_modes.OutrunRunning, "the chase starts on Place");
        }

        /// <summary>the ghost that rides decides the clean snow: in Challenge that is Speed's until the style has its own</summary>
        [Test]
        public void AGhostLentToChallengeStartsOnCleanSnow()
        {
            _host.TrialSaves.setItem("ghost:test:c1:real", "{\"time\":20,\"samples\":[{\"t\":0,\"y\":200},{\"t\":20,\"y\":0}]}");
            _modes.EnsureTrial().Trial.setMode(JumpMode.Real, null, GhostStyle.Fire);
            Ride(Mode.trial);
            Assert.AreEqual(1, _host.TrialView.Clears, "Speed's ghost");
            _host.TrialSaves.items.Clear();
            _modes.Restart();
            Assert.AreEqual(1, _host.TrialView.Clears, "no ghost at all: the tracks stay");
        }

        [Test]
        public void EndBeforeAnyRide()
        {
            _modes.End();
            CollectionAssert.AreEqual(new[] { "HidePause", "YetiMoved", "EndRun" }, _host.Log);
            Assert.False(_modes.TrialsOn);
        }

        [Test]
        public void EndLeavesNoModeAndDetachesTheTrial()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _modes.End();
            Assert.False(_modes.TrialsOn, "no mode, no gates");
            Assert.False(_modes.EnsureTrial().Attached);
            CollectionAssert.AreEqual(new[] { "Quit" }, _host.Cancels);
            Assert.False(_host.TrialView.Shown);
        }

        [Test]
        public void EndingTheTrialModeStopsItsRunForTheMenu()
        {
            Ride(Mode.trial);
            Running();
            _modes.End();
            CollectionAssert.AreEqual(new[] { "menu" }, _host.Cancels);
        }

        [Test]
        public void PlaceRidesFromTheStart()
        {
            Ride(Mode.free);
            _modes.Place();
            CollectionAssert.AreEqual(new[] { "EndRun", "HideOutrunCard", "YetiMoved", "Place", "Placed" }, _host.Log);
            Assert.AreEqual(500, _host.FakeRide.Rider.X);
            Assert.AreEqual(500, _host.FakeRide.Rider.Y);
        }

        [Test]
        public void OutrunPlacesThenToastsAndStartsTheChase()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _modes.RideOutrun();
            Assert.True(_modes.OutrunRunning);
            CollectionAssert.AreEqual(new[] { "Outrun" }, _host.Cancels, "Outrun stops the trial run (TS OutrunMode.onStart)");
            CollectionAssert.AreEqual(new[] { "Outrun: survive" }, _host.Toasts);
            int toast = _host.Log.IndexOf("OutrunToast");
            Assert.That(toast, Is.GreaterThan(_host.Log.IndexOf("Place")).And.LessThan(_host.Log.IndexOf("Placed")));
        }

        [Test]
        public void TrialPlacesAboveItsCourse()
        {
            Ride(Mode.trial);
            var r = _host.FakeRide.Rider;
            Assert.AreEqual(0, r.X, 1e-9);
            Assert.AreEqual(210, r.Y, 1e-9, "10 m back up the course from its start gate");
            Assert.AreEqual(Math.Atan2(0, -1), r.Heading, 1e-9, "facing down it");
        }

        [Test]
        public void TheTrialRidesTheCourseNearestTheResortStart()
        {
            _host.ResortStart = new StartPoint { X = 900, Y = 1300 };
            Ride(Mode.trial);
            var r = _host.FakeRide.Rider;
            Assert.AreEqual((1000.0, 1210.0), (r.X, r.Y), "10 m above Other's gate, the one nearest the start");
        }

        [Test]
        public void ATrialWithNoCoursesRidesFromTheStart()
        {
            _host.Courses.Clear();
            Ride(Mode.trial);
            Assert.AreEqual(500, _host.FakeRide.Rider.X);
            Assert.AreEqual(500, _host.FakeRide.Rider.Y);
        }

        [Test]
        public void FreeRideKeepsATrialRunWhileTheSettingIsOn()
        {
            _host.TimeTrials = true;
            Ride(Mode.trial);
            Running();
            _modes.ToFreeRide();
            Assert.AreEqual(Mode.free, _modes.Current);
            Assert.True(_modes.EnsureTrial().Attached, "the gates stay out");
            CollectionAssert.IsEmpty(_host.Cancels, "the run goes on");
        }

        [Test]
        public void FreeRideEndsTheTrialWithTheSettingOff()
        {
            Ride(Mode.trial);
            Running();
            _modes.ToFreeRide();
            Assert.False(_modes.EnsureTrial().Attached);
            CollectionAssert.AreEqual(new[] { "menu" }, _host.Cancels);
        }

        [Test]
        public void TimeTrialsOffEndsATrialMode()
        {
            _host.TimeTrials = true;
            Ride(Mode.trial);
            _modes.SettingsChanged("fov");
            Assert.AreEqual(Mode.trial, _modes.Current, "another setting leaves the mode");
            Running();
            _host.TimeTrials = false;
            _modes.SettingsChanged("timeTrials");
            Assert.AreEqual(Mode.free, _modes.Current);
            Assert.False(_modes.EnsureTrial().Attached);
            CollectionAssert.AreEqual(new[] { "Time trials off" }, _host.Cancels);
        }

        [Test]
        public void TheSettingAttachesTheTrialBesideFreeRide()
        {
            Ride(Mode.free);
            Assert.False(_modes.TrialsOn);
            _host.TimeTrials = true;
            _modes.SettingsChanged("timeTrials");
            Assert.True(_modes.TrialsOn);
            Assert.True(_modes.EnsureTrial().Attached);
            Assert.True(_host.TrialView.Shown);
        }

        [Test]
        public void TheSettingOffInFreeRideTakesTheGatesAndTheRun()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _host.TimeTrials = false;
            _modes.SettingsChanged("timeTrials");
            Assert.AreEqual(Mode.free, _modes.Current);
            Assert.False(_modes.TrialsOn || _modes.EnsureTrial().Attached || _host.TrialView.Shown, "the gates go");
            Assert.AreEqual(TrialState.idle, _modes.Trial.state, "and the run with them");
            CollectionAssert.AreEqual(new[] { "Time trials off" }, _host.Cancels);
        }

        [Test]
        public void PauseModeScreenSwitchesMode()
        {
            Ride(Mode.free);
            _modes.RideCourse("c2");
            Assert.AreEqual(Mode.trial, _modes.Current);
            Assert.AreEqual("c2", _modes.CourseId);
            Assert.AreEqual(1210, _host.FakeRide.Rider.Y, 1e-9, "above c2's start");
            _modes.RideOutrun();
            Assert.AreEqual(Mode.outrun, _modes.Current);
            Assert.True(_modes.OutrunRunning);
            _modes.ToFreeRide();
            Assert.False(_modes.Outrun.active, "Stop the chase ends it");
        }

        [Test]
        public void RestartInFreeRideStopsTheTrialRunAndPlacesAgain()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _modes.Restart();
            CollectionAssert.AreEqual(new[] { "Restarted" }, _host.Cancels);
            CollectionAssert.Contains(_host.Log, "Placed");
        }

        [Test]
        public void TrialKeyWithNoCourseStaysPut()
        {
            _host.TimeTrials = true;
            _host.Courses.Clear();
            Ride(Mode.free);
            _modes.TrialKey();
            CollectionAssert.IsEmpty(_host.Log);
        }

        [Test]
        public void TrialKeyGoesToTheNearestStart()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            _modes.TrialKey();
            CollectionAssert.AreEqual(new[] { "Place", "Placed" }, _host.Log);
            Assert.AreEqual(210, _host.FakeRide.Rider.Y, 1e-9, "c1 is nearer (500, 500) than c2");
            Assert.AreEqual(Math.Atan2(0, -1), _host.FakeRide.Rider.Heading, 1e-9, "facing down it");
        }

        [Test]
        public void TrialKeyIsOffWithoutGatesAndDuringOutrun()
        {
            Ride(Mode.free);
            _modes.TrialKey();
            _host.TimeTrials = true;
            Ride(Mode.outrun);
            _modes.TrialKey();
            CollectionAssert.IsEmpty(_host.Log);
        }

        [Test]
        public void BoostOnlyWhileTheChaseRuns()
        {
            Ride(Mode.free);
            _modes.BoostKey();
            Ride(Mode.outrun);
            _modes.Outrun.adrenaline = 1;
            _modes.BoostKey();
            Assert.True(_modes.Outrun.boosting);
        }

        [Test]
        public void ACourseDropRidesThatCourse()
        {
            Ride(Mode.free);
            _modes.DropIn(1, 2, 0.5, _host.Courses[1]);
            Assert.AreEqual(Mode.trial, _modes.Current);
            Assert.AreEqual("c2", _modes.CourseId);
            Assert.AreEqual(1210, _host.FakeRide.Rider.Y, 1e-9);
            CollectionAssert.AreEqual(new[] { "SaveSpawn", "YetiMoved", "Place", "Placed" }, _host.Log);
        }

        [Test]
        public void ADropElsewhereMovesTheRiderAndStopsTheRun()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _modes.DropIn(1, 2, 0.5, null);
            Assert.AreEqual(Mode.free, _modes.Current);
            Assert.AreEqual(1, _host.FakeRide.Rider.X);
            Assert.AreEqual(2, _host.FakeRide.Rider.Y);
            CollectionAssert.AreEqual(new[] { "Moved" }, _host.Cancels);
        }

        /// <summary>the What's new page's Take me there, out of every mode: the next ride's start is never saved over</summary>
        [TestCase(Mode.free), TestCase(Mode.trial), TestCase(Mode.outrun)]
        public void GoingSomewhereEndsTheModeAndSavesNoStart(Mode from)
        {
            Ride(from);
            if (from == Mode.trial) Running();
            if (from == Mode.outrun) Assert.True(_modes.Outrun.active);
            _modes.GoTo(1, 2, 0.5);
            Assert.AreEqual(Mode.free, _modes.Current);
            Assert.False(_modes.OutrunRunning);
            if (from == Mode.outrun) Assert.False(_modes.Outrun.active, "the chase itself has stopped");
            Assert.AreEqual((1.0, 2.0), (_host.FakeRide.Rider.X, _host.FakeRide.Rider.Y));
            CollectionAssert.AreEqual(new[] { "EndRun", "HideOutrunCard", "YetiMoved", "Place", "Placed" }, _host.Log);
            CollectionAssert.AreEqual(from == Mode.trial ? new[] { "Moved" } : new string[0], _host.Cancels);
        }

        (double, double) At => (_host.FakeRide.Rider.X, _host.FakeRide.Rider.Y);

        [Test]
        public void RestartLapsTheSpotThePagePutHimAt()
        {
            Ride(Mode.outrun);
            _modes.GoTo(1, 2, 0.5);
            for (int lap = 0; lap < 2; lap++)
            {
                _host.FakeRide.Rider.X = 99;
                _modes.Restart();
                Assert.AreEqual((1.0, 2.0, 0.5), (_host.FakeRide.Rider.X, _host.FakeRide.Rider.Y, _host.FakeRide.Rider.Heading));
            }
            CollectionAssert.DoesNotContain(_host.Log, "SaveSpawn");
            _modes.GoTo(3, 4, 0);
            _modes.Restart();
            Assert.AreEqual((3.0, 4.0), At, "the last one");
        }

        [TestCase("a map drop"), TestCase("free ride"), TestCase("outrun"), TestCase("the menu")]
        public void TheSpotGoesWithAnotherStartOrMode(string what)
        {
            Ride(Mode.free);
            _modes.GoTo(1, 2, 0.5);
            switch (what)
            {
                case "a map drop": _modes.DropIn(7, 8, 0, null); break;
                case "free ride": _modes.ToFreeRide(); break;
                case "outrun": _modes.RideOutrun(); break;
                case "the menu": _modes.End(); _modes.Pick(Mode.free); break;
            }
            _modes.Restart();
            Assert.AreEqual((500.0, 500.0), At, "the ride's own start (the fake host keeps no drop-in)");
        }

        [Test]
        public void GoingSomewhereKeepsTheGatesTheSettingPutOut()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _modes.GoTo(1, 2, 0.5);
            CollectionAssert.AreEqual(new[] { "Moved" }, _host.Cancels);
            Assert.True(_modes.TrialsOn);
            Assert.True(_modes.EnsureTrial().Attached);
        }

        [Test]
        public void OutrunFromTheMapStartsWhenItCloses()
        {
            Assert.AreEqual(Mode.free, _modes.MapFromMenu(Mode.outrun), "the ride starts free until the map closes");
            Ride(Mode.free);
            _modes.MapClosed();
            Assert.AreEqual(Mode.outrun, _modes.Current);
            Assert.True(_modes.OutrunRunning);
            CollectionAssert.AreEqual(new[] { "MutePad", "YetiEnd", "OutrunToast" }, _host.Log);
            _host.Log.Clear();
            _modes.MapClosed();
            CollectionAssert.AreEqual(new[] { "MutePad" }, _host.Log, "it starts once");
        }

        /// <summary>TS MapState.exit: the button that closed the map, or the Cross that dropped in, is no jump until let go</summary>
        [Test]
        public void TheMapsCloseMutesThePad()
        {
            Ride(Mode.free);
            _host.Log.Clear();
            _modes.MapDrop(1, 2, 0, null);
            CollectionAssert.DoesNotContain(_host.Log, "MutePad", "the drop alone does not: the map's close follows it");
            _host.Log.Clear();
            _modes.MapClosed();
            CollectionAssert.AreEqual(new[] { "MutePad" }, _host.Log);
        }

        [Test]
        public void TheMapFromMenuKeepsOtherModes()
        {
            Assert.AreEqual(Mode.trial, _modes.MapFromMenu(Mode.trial));
            Ride(Mode.trial);
            _modes.MapClosed();
            Assert.AreEqual(Mode.trial, _modes.Current);
        }

        [Test]
        public void AFlagDropCancelsTheWaitingOutrun()
        {
            _modes.MapFromMenu(Mode.outrun);
            Ride(Mode.free);
            _modes.MapDrop(1, 2, 0, _host.Courses[0]);
            _modes.MapClosed();
            Assert.AreEqual(Mode.trial, _modes.Current);
        }

        [Test]
        public void APlainDropKeepsTheWaitingOutrun()
        {
            _modes.MapFromMenu(Mode.outrun);
            Ride(Mode.free);
            _modes.MapDrop(1, 2, 0, null);
            _modes.MapClosed();
            Assert.AreEqual(Mode.outrun, _modes.Current);
        }

        [Test]
        public void LeavingTheRideDropsTheWaitingOutrun()
        {
            _modes.MapFromMenu(Mode.outrun);
            Ride(Mode.free);
            _modes.MapLeft();
            _modes.MapClosed();
            Assert.AreEqual(Mode.free, _modes.Current);
        }

        [Test]
        public void ReplayAndRewindLeaveTheYetiBehind()
        {
            _host.TimeTrials = true;
            Ride(Mode.free);
            Running();
            _modes.OpenReplay();
            CollectionAssert.AreEqual(new[] { "YetiMoved", "OpenViewer" }, _host.Log);
            Running();
            _host.Log.Clear();
            _modes.LandRewind();
            CollectionAssert.AreEqual(new[] { "LandRewind", "YetiMoved" }, _host.Log);
            CollectionAssert.AreEqual(new[] { "Replay", "Rewound" }, _host.Cancels);
        }

        [TestCase("slow=0.4", 1, 0.06), TestCase("", 1, 0.1)]
        [TestCase("", 0.7, 0.07, TestName = "the grind camera's own slowing")]
        [TestCase("slow=0.2", 0.7, 0.07, TestName = "Light with the camera's: the camera's, no slower")]
        [TestCase("slow=0.5", 0.7, 0.05, TestName = "Strong with the camera's: half, no slower")]
        public void AGrindSlowsTheRideAndTheTrialsClockTogetherByTheSlowerOfTheTwo(string knobs, double camera, double ran)
        {
            Ride(Mode.trial);
            Running();
            _host.CameraTimeScale = camera;
            var r = _host.FakeRide.Rider;
            r.GrindKnobs = GrindTune.Parse(knobs, JumpMode.Real);
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
            r.Rail.Slowed = 1;
            double before = _modes.Trial.time;
            int steps = 0;
            _host.FakeRide.Stepped += () => steps++;
            _modes.Step(0.1, new Input(), false);
            Assert.That(_host.Ridden, Is.EqualTo(ran).Within(1e-9));
            Assert.That(steps, Is.EqualTo(ran / Tuning.Step).Within(1.001), "what is short of a step waits for the next frame");
            Assert.That(_modes.Trial.time - before, Is.EqualTo(steps * Tuning.Step).Within(1e-9));
        }

        [Test]
        public void ALiftBoardedStraightOffARailRunsAtFullSpeed()
        {
            Ride(Mode.free);
            var r = _host.FakeRide.Rider;
            r.GrindKnobs = GrindTune.Parse("slow=0.5", JumpMode.Real);
            r.Rail.Slowed = 1;
            _host.FakeRide.OnLift = true;
            _modes.Step(0.1, new Input(), false);
            Assert.That((Grind.TimeScale(r), _host.Ridden), Is.EqualTo((0.5, 0.1)));
        }

        [Test]
        public void ARewindThatDidNotLandInterruptsNothing()
        {
            Ride(Mode.free);
            _host.Lands = false;
            _modes.LandRewind();
            CollectionAssert.AreEqual(new[] { "LandRewind" }, _host.Log);
        }
    }
}
