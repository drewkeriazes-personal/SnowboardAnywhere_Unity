using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What went wrong with a landing, kept for the end of the run and for the replay.</summary>
    public class LandingFaultTests
    {
        [Test]
        public void TheRunCountsItsRoughLandings()
        {
            var r = carveStart(25, 15);
            var stats = new RunStats(new Features(), new MemorySaveStore());
            RunSummary run = null;
            stats.onRunEnd = s => run = s;
            void Ride(double seconds) { for (double t = 0; t < seconds; t += DT) { r.Update(DT, input()); stats.update(DT, r, false); } }
            void Land(double turn)
            {
                Assert.That(r.Crashed, Is.LessThanOrEqualTo(0), "up for the next one");
                r.LeaveSnow(Tuning.LateNever);
                r.Z = r.Pack.groundHeight(r.X, r.Y) + 1; r.Heading += turn * D; r.Spin = turn * D;
                Ride(3);
            }
            Ride(8);
            foreach (double turn in new[] { 0.0, 35, -35, 145 }) Land(turn);
            stats.end();
            Assert.That((run.roughLandings, run.habit), Is.EqualTo((3, LandingFault.OverRotated)));
            Ride(12);
            stats.end();
            Assert.That((run.roughLandings, run.habit), Is.EqualTo((0, LandingFault.None)), "the next run starts clean");
        }

        [Test]
        public void TheRecordingKeepsWhatWentWrong()
        {
            var rp = new Replay();
            for (int i = 0; i <= 200; i++) rp.samples.Add(new ReplaySample { t = i * 0.05 });
            void Mark(double t, LandingFault fault) { rp.t = t; rp.Mark(new Landing(1, 0, 0, false, LandingQuality.Sketchy, 5, 0, fault)); }
            LandingFault? At(double t) => rp.FaultAt(t, 2)?.Fault;
            Mark(3, LandingFault.Hard); Mark(4, LandingFault.None); Mark(6, LandingFault.Flip);
            Assert.That(At(2.9), Is.Null);
            Assert.That(At(4.5), Is.EqualTo(LandingFault.Hard), "a clean one leaves no mark");
            Assert.That(At(5.5), Is.Null, "2 s and it is gone");
            Assert.That(At(6), Is.EqualTo(LandingFault.Flip));
            rp.truncate(5);
            Assert.That(At(7), Is.Null, "rewound to before it");
            Assert.That(At(4), Is.EqualTo(LandingFault.Hard));
        }
    }
}
