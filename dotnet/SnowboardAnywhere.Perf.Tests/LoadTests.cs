using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Perf.Tests
{
    /// <summary>The load's steps (TS core/loadSteps.ts, loadperf.mjs) and the tile windows (tileperf.mjs's set lines).</summary>
    public sealed class LoadTests
    {
        static readonly long Second = Stopwatch.Frequency;

        [Test]
        public void TheLogCountsFromLaunch()
        {
            var log = new LoadLog(5000);
            Assert.That(log.NowMs, Is.InRange(5000.0, 5000.0 + 10_000), "the clock starts at the ms since launch it was made at");
            log.Add("engine start", 0);
            Assert.That(log.Steps.Single().Ms, Is.InRange(5000.0, 5000.0 + 10_000), "engine start spans launch to the log");
            Assert.That(log.TimestampAt(1000) - log.TimestampAt(0), Is.EqualTo(Second), "a second on the clock is a second of timestamps");
        }

        [Test]
        public void AThrowingStepIsTimedAndRethrown()
        {
            var log = new LoadLog(0);
            log.Timed("sky", () => { });
            Assert.Throws<InvalidOperationException>(() => log.Timed("terrain", () => throw new InvalidOperationException()));
            Assert.That(log.Steps.Select(s => s.Name), Is.EqualTo(new[] { "sky", "terrain" }));
            Assert.That(log.Steps[1].StartMs, Is.GreaterThanOrEqualTo(log.Steps[0].StartMs + log.Steps[0].Ms));
        }

        [Test]
        public void TheLogLineIsEachStepsStartAndLength()
        {
            var log = new LoadLog(0);
            log.Add("sky", 0);
            Assert.That(log.ToString(), Does.Match(@"^sky 0 \+\d+$"));
        }

        [Test]
        public void AWindowHoldsTheTilesFromItsStartUpToButNotAtItsEnd()
        {
            long t = 1000 * Second;
            var log = new[]
            {
                new TileCost("fine", t - 1, 100, 1, 2, 0.5),
                new TileCost("fine", t, 1 << 20, 1, 3, 0.25),
                new TileCost("mask", t + Second / 2, 1 << 19, 2, 4, 1),
                new TileCost("fine", t + Second, 100, 1, 9, 9),
            };
            var rows = TileRow.Of(log, t, t + Second);
            Assert.That(rows.Select(r => r.set), Is.EqualTo(new[] { "fine", "mask" }), "the tile at the end is the next window's");
            var fine = rows[0];
            Assert.That((fine.tiles, fine.resident, fine.mb), Is.EqualTo((1, 2, 1.0)), "one in the window, two in by its end");
            Assert.That((fine.readMs, fine.decodeMs, fine.decodeMaxMs, fine.applyMs, fine.lastAtMs),
                Is.EqualTo((1.0, 3.0, 3.0, 0.25, 0.0)));
            var mask = rows[1];
            Assert.That((mask.tiles, mask.mb, mask.lastAtMs), Is.EqualTo((1, 0.5, 500.0)));
        }

        [Test]
        public void AWindowWithNoTilesHasNoRows()
        {
            Assert.IsEmpty(TileRow.Of(new[] { new TileCost("fine", 5, 1, 0, 0, 0) }, 10, 20));
        }

        [Test]
        public void TheLoadReportCarriesTheStepsInOrder()
        {
            var log = new LoadLog(0);
            log.Add("open the resort", 0);
            log.Add("terrain", 1);
            var load = LoadReport.Of(log, 40, 90, new System.Collections.Generic.List<TileRow>());
            Assert.That(load.steps.Select(s => s.step), Is.EqualTo(new[] { "open the resort", "terrain" }));
            Assert.That((load.simReadyMs, load.menuLiveMs), Is.EqualTo((40.0, 90.0)));
        }
    }
}
