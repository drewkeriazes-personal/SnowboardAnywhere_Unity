using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>
    /// A frame behind the map (TS MapState's `hold` drive): the rider does not step, but the run stats count and the modes
    /// run on, so a lift boarded counts in the day and an Outrun's chase, eat and end card do not wait for the map.
    /// </summary>
    public class MapFrameTests
    {
        const double Dt = 0.25;

        FakeHost _host;
        RideModes _modes;

        [SetUp]
        public void SetUp()
        {
            _host = new FakeHost();
            _modes = new RideModes(_host);
            _modes.Pick(Mode.free);
            _modes.Place();
            _host.Log.Clear();
        }

        void MapFrame()
        {
            _host.Log.Clear();
            _modes.MapFrame(Dt);
        }

        [Test]
        public void BehindTheMapTheLiftCarriesOnThenTheModesRun()
        {
            MapFrame();
            CollectionAssert.AreEqual(new[] { "Held", "CountRun", "YetiFrame", "HoldPowder", "CrowdFrame", "EndFrame", "MaintainPeople" }, _host.Log);
            Assert.False(_host.PowderHeld);
            Assert.AreEqual(false, _host.CrowdLive, "behind the map: no bumps");
            Assert.True(_host.YetiLive, "the yeti chases on behind the map (TS Modes.update runs the egg)");
            Assert.False(_host.YetiFrozen);
        }

        [Test]
        public void BehindTheMapTheChaseRunsOn()
        {
            _modes.RideOutrun();
            double t = _modes.Outrun.t;
            MapFrame();
            Assert.AreEqual(t + Dt, _modes.Outrun.t, 1e-9, "the Outrun clock runs under the map, as TS's");
            CollectionAssert.Contains(_host.Log, "Held", "not caught: the lift carries on");
            CollectionAssert.DoesNotContain(_host.Log, "Ride", "the rider does not step");
            CollectionAssert.DoesNotContain(_host.Log, "CountRun");
        }

        [Test]
        public void BehindTheMapAnIdleOutrunCounts()
        {
            _modes.Pick(Mode.outrun);
            Assert.False(_modes.Outrun.active);
            MapFrame();
            CollectionAssert.AreEqual(new[] { "Held", "CountRun" }, _host.Log.GetRange(0, 2),
                "an Outrun not yet on counts the run stats (TS countsRunStats is !outrun.on, its phase off)");
        }

        [Test]
        public void BehindTheMapACaughtRiderIsHeld()
        {
            _modes.RideOutrun();
            _modes.Outrun.phase = OutrunPhase.caught;
            MapFrame();
            Assert.AreEqual(0, _host.Log.IndexOf("Hold"), "the eat holds the rider: no lift carries it (TS RUNS.eaten)");
            CollectionAssert.DoesNotContain(_host.Log, "Held");
            CollectionAssert.DoesNotContain(_host.Log, "CountRun", "TS RUNS.eaten counts nothing");
            Assert.True(_host.PowderHeld);
        }

        [Test]
        public void BehindTheMapTheEatCarriesOn()
        {
            _modes.RideOutrun();
            _modes.Outrun.phase = OutrunPhase.caught;
            _host.OutrunView.Eating = true;
            MapFrame();
            MapFrame();
            Assert.AreEqual(2, _host.OutrunView.Draws, "the eat sequence draws on each frame under the map");
            Assert.True(_host.PowderHeld);
        }

        [Test]
        public void BehindTheMapTheEatenCardComes()
        {
            _modes.RideOutrun();
            _modes.Outrun.phase = OutrunPhase.caught;
            MapFrame();
            Assert.Null(_modes.OutrunCard, "not before the eat is done");
            _host.OutrunView.Eaten = true;
            MapFrame();
            StringAssert.StartsWith("Outrun: EATEN.", _modes.OutrunCard, "the card is due under the map, not when it closes");
        }

        [Test]
        public void BehindTheMapTheTrialRunsBesideTheMode()
        {
            _host.TimeTrials = true;
            _modes.SettingsChanged("timeTrials");
            int frames = _host.TrialView.Frames;
            MapFrame();
            Assert.AreEqual(frames + 1, _host.TrialView.Frames, "TS RUNS.hold has trial: true");
        }

        [Test]
        public void BehindTheMapAnOutrunPickedWithItWaits()
        {
            Assert.AreEqual(Mode.free, _modes.MapFromMenu(Mode.outrun));
            _modes.Pick(Mode.free);
            MapFrame();
            MapFrame();
            Assert.False(_modes.Outrun.active, "the Outrun starts once the map closes (TS outrun.afterMap)");
            Assert.AreEqual(0, _modes.Outrun.t);
            _modes.MapClosed();
            Assert.True(_modes.Outrun.active);
        }

        [Test]
        public void BehindTheMapWithNoModeOnlyHolds()
        {
            _modes.End();
            MapFrame();
            CollectionAssert.AreEqual(new[] { "Held" }, _host.Log);
        }
    }
}
