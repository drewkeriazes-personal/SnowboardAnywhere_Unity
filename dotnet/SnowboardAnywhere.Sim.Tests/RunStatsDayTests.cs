using System;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Which day RunStats' totals belong to: the local date of a clock the test sets, rolled over midnight.</summary>
    public class RunStatsDayTests
    {
        static readonly DateTime BeforeMidnight = new DateTime(2026, 1, 5, 23, 59, 59), Midnight = new DateTime(2026, 1, 6);
        const string Saved = "{\"date\":\"2026-1-5\",\"vertical\":500,\"runs\":2,\"lifts\":3}";

        DateTime _now;
        MemorySaveStore _store;
        Rider _rider;

        [SetUp]
        public void SetUp()
        {
            _now = BeforeMidnight;
            _store = new MemorySaveStore();
            _store.setItem("session-day", Saved);
            _rider = carveStart(25, 15);
        }

        RunStats Open() => new RunStats(new Features(), _store, () => _now);

        /// <summary>a run of `drop` m, left open</summary>
        void Ride(RunStats stats, int drop)
        {
            for (int i = 0; i <= drop; i++) { stats.update(DT, _rider, false); _rider.Z -= 1; }
            Assert.That(stats.active, Is.True);
        }

        static void AssertDay(DayTotals day, string date, double vertical, int runs, int lifts) =>
            Assert.That((day.date, day.vertical, day.runs, day.lifts), Is.EqualTo((date, vertical, runs, lifts)));

        [Test]
        public void TodaysTotalsAreKept() => AssertDay(Open().day, "2026-1-5", 500, 2, 3);

        [Test]
        public void YesterdaysTotalsStartAgain()
        {
            _now = Midnight;
            AssertDay(Open().day, "2026-1-6", 0, 0, 0);
        }

        [Test]
        public void TheSavedDateIsNotPadded()
        {
            Open().update(DT, _rider, true);
            Assert.That(_store.getItem("session-day"), Is.EqualTo("{\"date\":\"2026-1-5\",\"vertical\":500,\"runs\":2,\"lifts\":4}"));
        }

        [Test]
        public void ARunThatEndsAfterMidnightIsTheNewDays()
        {
            var stats = Open();
            Ride(stats, 100);
            _now = Midnight;
            stats.end();
            AssertDay(stats.day, "2026-1-6", 100, 1, 0);
        }

        [Test]
        public void ALiftAfterMidnightIsTheNewDays()
        {
            var stats = Open();
            _now = Midnight;
            stats.update(DT, _rider, true);
            AssertDay(stats.day, "2026-1-6", 0, 0, 1);
            AssertDay(Open().day, "2026-1-6", 0, 0, 1);
        }

        [Test]
        public void ALiftThatEndsARunAfterMidnightCountsWithIt()
        {
            var stats = Open();
            RunSummary run = null;
            stats.onRunEnd = s => run = s;
            Ride(stats, 100);
            _now = Midnight;
            stats.update(DT, _rider, true);
            AssertDay(run.day, "2026-1-6", 100, 1, 1);
        }

        [Test]
        public void LiftsStillCountWithNoStore()
        {
            _store = null;
            var stats = Open();
            for (int i = 0; i < 2; i++) { stats.update(DT, _rider, true); stats.update(DT, _rider, false); }
            Assert.That(stats.day.lifts, Is.EqualTo(2));
        }
    }
}
