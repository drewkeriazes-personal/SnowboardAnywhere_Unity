using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Challenge's bests kept apart from Speed's, through the trial and its save store: a scripted rider rides a 400 m
    /// straight course at a set speed, sampled on the sim's step as the ride does.
    /// </summary>
    public class ChallengeBestsTests
    {
        const string SpeedKey = "ghost:plane:straight:real", FireKey = SpeedKey + ":challenge:fire", IceKey = SpeedKey + ":challenge:ice";
        const double Dt = 1 / 60.0;

        static Course Straight()
        {
            var g = new PlaneGround(15);
            double[] a = { 0, 0, g.groundHeight(0, 0) }, b = { 0, 400, g.groundHeight(0, 400) };
            return new Course
            {
                id = "straight", name = "Straight", points = new[] { a, b }, cum = new double[] { 0, 400 }, length = 400,
                drop = a[2] - b[2], checkpoints = new double[] { 150, 300 }, start = a, finish = b, dir = new double[] { 0, 1 },
            };
        }

        MemorySaveStore _store;
        Course _course;
        TimeTrial _trial;
        List<TrialEvent> _events;

        [SetUp]
        public void SetUp()
        {
            _store = new MemorySaveStore();
            Open(_store);
        }

        void Open(ISaveStore store)
        {
            _course = Straight();
            _events = new List<TrialEvent>();
            _trial = new TimeTrial("plane", new List<Course> { _course }, store) { onEvent = _events.Add };
        }

        TrialEvent Last(TrialEventKind kind) => _events.Last(e => e.kind == kind);

        /// <summary>into the start gate and across its line</summary>
        Rider Start()
        {
            var r = new Rider(new PlaneGround(15), null);
            r.OnGround = true;
            r.X = 0;
            r.Y = -5;
            _trial.update(r, Dt, false);
            Assert.That(_trial.state, Is.EqualTo(TrialState.armed));
            r.Y = 16;
            _trial.update(r, Dt, false);
            Assert.That(_trial.state, Is.EqualTo(TrialState.running));
            return r;
        }

        /// <summary>a run at `speed` m/s; its finish</summary>
        TrialEvent Ride(double speed)
        {
            var r = Start();
            for (int i = 0; i < 100 * 60 && _trial.state == TrialState.running; i++)
            {
                r.Y += speed * Dt;
                _trial.step(r, false);
                _trial.step(r, false);
                _trial.update(r, Dt, false);
            }
            return Last(TrialEventKind.finish);
        }

        void Challenge(GhostStyle style) => _trial.setMode(JumpMode.Real, null, style);
        void Speed() => _trial.setMode(JumpMode.Real);

        [Test]
        public void AChallengeRunLeavesTheSpeedBestAsItWas()
        {
            double speedTime = Ride(10).time;
            string saved = _store.getItem(SpeedKey);
            Assert.That(saved, Does.Not.Contain("challenge"), "a Speed best is saved as it always was");

            Challenge(GhostStyle.Fire);
            var faster = Ride(20);
            Assert.That(faster.time, Is.LessThan(speedTime));
            Assert.That(_store.getItem(FireKey), Does.Contain("\"challenge\":\"fire\""));
            Challenge(GhostStyle.Ice);
            var slower = Ride(8);
            Assert.True(slower.isBest, "slower than Speed's, still Ice's first best");
            Assert.That(slower.best.challenge, Is.EqualTo(GhostStyle.Ice));

            Assert.That(_store.getItem(SpeedKey), Is.EqualTo(saved), "byte for byte");
            Speed();
            Assert.That(_trial.loadBest(_course).time, Is.EqualTo(speedTime));
        }

        [Test]
        public void EachStyleKeepsItsOwn()
        {
            Challenge(GhostStyle.Fire);
            double fire = Ride(20).time;
            Challenge(GhostStyle.Ice);
            Assert.That(_trial.loadBest(_course), Is.Null, "Ice has none yet");
            double ice = Ride(10).time;
            Speed();
            Assert.That(_trial.loadBest(_course), Is.Null, "nor has Speed");
            Assert.That(_trial.loadGhost(_course), Is.Null, "which never borrows a Challenge ghost");
            Challenge(GhostStyle.Fire);
            Assert.That(_trial.loadBest(_course).time, Is.EqualTo(fire));
            Assert.That(_trial.loadBest(_course).challenge, Is.EqualTo(GhostStyle.Fire), "read back from the save");
            Challenge(GhostStyle.Ice);
            Assert.That(_trial.loadBest(_course).time, Is.EqualTo(ice));
            Assert.That(_store.items.Keys, Is.EquivalentTo(new[] { FireKey, IceKey }));
        }

        /// <summary>the ability is the ghost's path, so a style's first run needs a ghost: Speed's, but never its time to beat</summary>
        [Test]
        public void SpeedsGhostRidesUntilTheStyleHasItsOwn()
        {
            double speedTime = Ride(10).time;
            Challenge(GhostStyle.Fire);
            _events.Clear();
            Start();
            var race = new GhostRace();
            race.Update(_trial, Dt);
            Assert.That(_trial.ghostAt(0), Is.Not.Null, "the ghost rides");
            Assert.True(race.Live, "and is raced");
            Assert.That(_trial.best, Is.Null, "but there is no best");
            Assert.That(Last(TrialEventKind.start).best, Is.Null);
            Assert.That(Last(TrialEventKind.start).lent.time, Is.EqualTo(speedTime));
            _trial.cancel("Moved");

            double own = Ride(8).time;
            Assert.That(_events.Where(e => e.kind == TrialEventKind.split).Select(e => e.delta), Is.All.Null, "no split against Speed");
            _events.Clear();
            Assert.False(Ride(7).isBest);
            Assert.That(Last(TrialEventKind.start).lent, Is.Null, "its own ghost rides now, though Speed's is faster");
            Assert.That(_trial.ghost.time, Is.EqualTo(own));
            Assert.That(_events.Where(e => e.kind == TrialEventKind.split).Select(e => e.delta), Is.All.Not.Null);
        }

        /// <summary>a best saved before bests were per jump mode, first opened in Challenge, is still a Speed best</summary>
        [Test]
        public void AnOldSaveLoadsAsASpeedBest()
        {
            const string Old = "{\"time\":99,\"splits\":[40,80],\"samples\":[{\"t\":0,\"x\":0,\"y\":15,\"z\":0,\"h\":0,\"lg\":0,\"e\":0,\"f\":1},"
                + "{\"t\":99,\"x\":0,\"y\":400,\"z\":0,\"h\":0,\"lg\":0,\"e\":0,\"f\":1}],\"date\":\"2026-12-01T10:00:00.000Z\"}";
            _store.setItem("ghost:plane:straight", Old);
            Challenge(GhostStyle.Fire);
            Assert.That(_trial.loadBest(_course), Is.Null);
            Assert.That(_trial.loadGhost(_course).time, Is.EqualTo(99), "it rides as the first ghost");
            Assert.That(_store.items.Keys, Is.EquivalentTo(new[] { SpeedKey }));
            Speed();
            var best = _trial.loadBest(_course);
            Assert.That((best.time, best.splits.Length, best.samples.Length), Is.EqualTo((99.0, 2, 2)));
            Assert.That(best.challenge, Is.Null);
        }

        [Test]
        public void AnAssistedChallengeKeepsBothApart()
        {
            _trial.setMode(JumpMode.Real, "on", GhostStyle.Heavenly);
            Ride(10);
            Assert.That(_store.items.Keys, Is.EquivalentTo(new[] { SpeedKey + ":assist:challenge:heavenly" }));
            Challenge(GhostStyle.Heavenly);
            Assert.That(_trial.loadBest(_course), Is.Null, "unassisted does not see it");
        }

        [Test]
        public void ChangingTheModeOrItsStyleEndsARun()
        {
            Start();
            Challenge(GhostStyle.Fire);
            Assert.That(Last(TrialEventKind.cancel).reason, Is.EqualTo("Time trial mode changed"));
            Start();
            Challenge(GhostStyle.Fire);
            Assert.That(_trial.state, Is.EqualTo(TrialState.running), "nothing changed");
            Challenge(GhostStyle.Ice);
            Assert.That(Last(TrialEventKind.cancel).reason, Is.EqualTo("Ghost style changed"));
            Start();
            Speed();
            Assert.That(Last(TrialEventKind.cancel).reason, Is.EqualTo("Time trial mode changed"));
            Assert.That(_store.items, Is.Empty, "no part run is saved");
        }

        [Test]
        public void ArmedTheBestFollowsTheMode()
        {
            double speedTime = Ride(10).time;
            var r = new Rider(new PlaneGround(15), null);
            r.OnGround = true;
            r.X = 0;
            r.Y = -5;
            _trial.update(r, Dt, false);
            Challenge(GhostStyle.Fire);
            Assert.That(_trial.state, Is.EqualTo(TrialState.armed));
            Assert.That(_trial.best, Is.Null);
            Assert.That(_trial.ghost.time, Is.EqualTo(speedTime));
            Speed();
            Assert.That(_trial.best.time, Is.EqualTo(speedTime));
        }

        [Test]
        public void WithNoStoreChallengeStillRides()
        {
            Open(null);
            Challenge(GhostStyle.Fire);
            Assert.True(Ride(10).isBest);
            Assert.That(_trial.loadBest(_course), Is.Null);
            Assert.That(_trial.loadGhost(_course), Is.Null);
        }
    }
}
