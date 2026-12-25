using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Perf.Tests
{
    /// <summary>The `-perfMarks` log: every moment of a frame counts once, for the innermost part, and a slow frame is named.</summary>
    public class FrameLogTests
    {
        long _wall, _ran;

        /// <summary>1 tick to the ms on both clocks</summary>
        FrameLog Log(double runPerMs = 1) => new FrameLog(() => _wall, 1, () => _ran, runPerMs);

        /// <summary>ms go by, of which the thread ran <paramref name="ran"/> (all of them unless said)</summary>
        void Spend(int ms, int? ran = null) { _wall += ms; _ran += ran ?? ms; }

        static (double wall, double run) At(FrameLog log, int frame, string part) => log.At(frame, log.Names.ToList().IndexOf(part));

        [Test]
        public void EachMomentCountsForTheInnermostPart()
        {
            var log = Log();
            log.Frame("input"); Spend(1);
            log.Phase("update"); Spend(2);
            log.Enter("lifts"); Spend(3);
            log.Enter("ropes"); Spend(4);
            log.Leave(); Spend(5);
            log.Leave(); Spend(6);
            log.Phase("render"); Spend(7);
            log.Frame("input");
            Assert.That(log.Frames, Is.EqualTo(1), "the frame under way is not whole yet");
            Assert.That(new[] { "input", "update", "lifts", "ropes", "render" }.Select(p => At(log, 0, p).wall),
                Is.EqualTo(new double[] { 1, 8, 8, 4, 7 }));
        }

        [Test]
        public void ASystemThatThrewDoesNotTakeTheNextPhase()
        {
            var log = Log();
            log.Frame("update"); log.Enter("lifts"); Spend(2); // no Leave
            log.Phase("render"); Spend(3);
            log.Leave(); Spend(1); // one Leave too many
            log.Frame("update");
            Assert.That((At(log, 0, "lifts").wall, At(log, 0, "render").wall), Is.EqualTo((2.0, 4.0)));
        }

        [Test]
        public void ClearForgetsTheFramesAndTheOneUnderWay()
        {
            var log = Log();
            log.Frame("a"); Spend(50); log.Frame("a"); Spend(9);
            log.Clear();
            Spend(5);
            log.Phase("b"); Spend(5); // the rest of the frame Clear fell in
            log.Frame("a"); Spend(2); log.Frame("a");
            Assert.That((log.Frames, At(log, 0, "a").wall, At(log, 0, "b").wall), Is.EqualTo((1, 2.0, 0.0)));
        }

        [Test]
        public void ASlowFrameIsNamedByWhatRanInItAgainstItsUsualCost()
        {
            var log = Log();
            for (int f = 0; f < 21; f++)
            {
                log.Frame("update"); Spend(4);
                log.Enter("shrubs"); Spend(f == 10 ? 40 : 1); log.Leave();
                log.Phase("present");
                if (f == 15) Spend(60, ran: 1); else Spend(2);
            }
            log.Frame("update");
            var row = FrameMarksRow.Of(log);
            Assert.That((row.frames, row.over33, row.worstMs, row.ranMeasured), Is.EqualTo((21, 2, 65.0, true)));
            var waited = row.slow[0];
            Assert.That((waited.ms, waited.ranMs, waited.parts[0].part, waited.parts[0].ms, waited.parts[0].ranMs, waited.parts[0].usualMs),
                Is.EqualTo((65.0, 6.0, "present", 60.0, 1.0, 2.0)), "a frame that waited: long, and the thread hardly ran");
            var worked = row.slow[1];
            Assert.That((worked.ms, worked.ranMs, worked.parts[0].part, worked.parts[0].ms, worked.parts[0].usualMs),
                Is.EqualTo((46.0, 46.0, "shrubs", 40.0, 1.0)), "a frame that worked");
            Assert.That(worked.atS, Is.EqualTo(0.07).Within(1e-9));
            Assert.That(row.parts.Select(p => p.part), Is.EqualTo(new[] { "present", "shrubs", "update" }));
        }

        [Test]
        public void WithoutAThreadClockTheRunningTimeIsNotClaimed()
        {
            var log = Log(runPerMs: 0);
            log.Frame("a"); Spend(40); log.Frame("a");
            var row = FrameMarksRow.Of(log);
            Assert.That((row.ranMeasured, row.slow[0].ranMs, row.slow[0].parts[0].ranMs), Is.EqualTo((false, -1.0, -1.0)));
        }
    }
}
