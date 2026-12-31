using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Saves that are broken in places, or from a build with words this one does not know, read as far as they go</summary>
    public sealed class SavedShapesTests
    {
        const string Key = "ghost:vail:simba:real";
        static readonly Course Simba = new Course { id = "simba" };

        static Best Load(string saved)
        {
            var store = new MemorySaveStore();
            store.setItem(Key, saved);
            return new TimeTrial("vail", new List<Course>(), store).loadBest(Simba);
        }

        [TestCase("{\"splits\":[1],\"samples\":[]}")]
        [TestCase("{\"time\":\"60\",\"samples\":[]}")]
        [TestCase("{\"time\":null}")]
        [TestCase("[60]")]
        [TestCase("{\"time\":60")]
        public void ABestWithNoTimeIsNone(string saved) => Assert.That(Load(saved), Is.Null);

        [Test]
        public void ABrokenSampleOrSplitIsLeftOutOfABest()
        {
            var b = Load("{\"time\":60,\"splits\":[10,\"x\",30],"
                + "\"samples\":[{\"t\":0,\"y\":1},7,null,{\"t\":1,\"y\":\"x\",\"f\":17}],\"date\":5}");
            Assert.That(b.splits, Is.EqualTo(new[] { 10.0, 30 }));
            Assert.That(b.samples.Select(s => (s.t, s.y, s.f)), Is.EqualTo(new[] { (0.0, 1.0, 0), (1.0, 0.0, 17) }));
            Assert.That(b.date, Is.Null);
            Assert.That(Load("{\"time\":60,\"splits\":null,\"samples\":\"x\"}").hasGhost, Is.False);
        }

        [TestCase("\"jumpMode\":\"moon\",\"challenge\":\"lava\"", null, GhostStyle.Ice)]
        [TestCase("\"jumpMode\":\"arcade\",\"challenge\":\"smoke\"", JumpMode.Arcade, GhostStyle.Shadow)]
        [TestCase("\"jumpMode\":3,\"challenge\":3", null, null)]
        public void ABestsWordsReadAsTheirRules(string words, JumpMode? mode, GhostStyle? style)
        {
            var b = Load("{\"time\":60," + words + "}");
            Assert.That((b.jumpMode, b.challenge), Is.EqualTo((mode, style)));
        }

        /// <summary>through the move of a best from before the modes, which reads it and writes it back</summary>
        [Test]
        public void ABestWritesBackInTsFieldOrder()
        {
            var store = new MemorySaveStore();
            const string samples = "\"samples\":[{\"t\":0.1,\"x\":1,\"y\":2,\"z\":3,\"h\":4,\"lg\":5,\"e\":6,\"f\":1}]";
            store.setItem("ghost:vail:simba", "{\"splits\":[1.5],\"time\":60,\"lineAssist\":\"on\"," + samples + "}");
            new TimeTrial("vail", new List<Course>(), store).loadBest(Simba, JumpMode.Arcade);
            Assert.That(store.getItem("ghost:vail:simba:arcade"), Is.EqualTo(
                "{\"time\":60,\"splits\":[1.5]," + samples + ",\"date\":null,\"jumpMode\":\"arcade\",\"lineAssist\":\"on\"}"));
        }

        [Test]
        public void ATakeReadsPastBrokenSamplesAndStartsAtZero()
        {
            var take = AttractTake.parse("{\"version\":1,\"stance\":4,\"delay\":\"x\",\"every\":9,"
                + "\"samples\":[3,{\"t\":5,\"x\":1},{\"t\":5.05,\"x\":2}]}");
            Assert.That(take.replay.samples.Select(s => (s.t, s.x)).First(), Is.EqualTo((0.0, 1.0)));
            Assert.That(take.replay.samples.Count, Is.EqualTo(2));
            Assert.That(take.replay.samples.Select(s => (s.y, s.ph)), Is.All.EqualTo((0.0, 0.0)), "a missing key is 0");
            Assert.That((take.discipline, take.stance, take.delay, take.every),
                Is.EqualTo(("board", "regular", (double?)null, (double?)9)));
        }

        [TestCase("{\"version\":2,\"samples\":[{\"t\":0},{\"t\":1}]}")]
        [TestCase("{\"version\":1,\"samples\":[{\"t\":0},3]}")]
        [TestCase("{\"version\":1}")]
        public void ATakeOfAnotherVersionOrTooShortIsNone(string json) => Assert.That(AttractTake.parse(json), Is.Null);

        [Test]
        public void ATakeWritesItsFieldsInOrderToFourPlaces()
        {
            var take = new AttractTake { pack = "vail", backdrop = true, every = 12.00004 };
            take.replay.samples.Add(new ReplaySample { t = 0.12346, f = 1, hd = 2 });
            take.replay.samples.Add(new ReplaySample { ph = 0.5 });
            Assert.That(take.ToJson(), Is.EqualTo(
                "{\"version\":1,\"pack\":\"vail\",\"discipline\":\"board\",\"stance\":\"regular\",\"outfit\":null,\"backdrop\":true,"
                + "\"shot\":null,\"build\":null,\"every\":12,\"samples\":["
                + "{\"t\":0.1235,\"x\":0,\"y\":0,\"z\":0,\"h\":0,\"lg\":0,\"e\":0,\"f\":1,\"hd\":2,\"vx\":0,\"vy\":0,\"vz\":0,\"ln\":0,"
                + "\"fl\":0,\"sq\":0,\"jc\":0,\"on\":0,\"hc\":0,\"cf\":0,\"cs\":0},"
                + "{\"t\":0,\"x\":0,\"y\":0,\"z\":0,\"h\":0,\"lg\":0,\"e\":0,\"f\":0,\"hd\":0,\"vx\":0,\"vy\":0,\"vz\":0,\"ln\":0,"
                + "\"fl\":0,\"sq\":0,\"jc\":0,\"on\":0,\"hc\":0,\"cf\":0,\"cs\":0,\"ph\":0.5}]}"));
        }

        [Test]
        public void AnImportMergesPastABrokenRun()
        {
            var store = new MemorySaveStore();
            store.setItem("run-pbs", "{\"Riva\":null,\"Simba\":{\"time\":60,\"speed\":20}}");
            SaveImport.import("{\"format\":\"snowboardanywhere-saves\",\"version\":1,\"saves\":{\"run-pbs\":"
                + "{\"Riva\":{\"time\":70,\"speed\":22},\"Simba\":5,\"Born Free\":{\"time\":90}}}}", store);
            Assert.That(store.getItem("run-pbs"), Is.EqualTo(
                "{\"Riva\":{\"time\":70,\"speed\":22},\"Simba\":{\"time\":60,\"speed\":20},\"Born Free\":{\"time\":90}}"));
        }
    }
}
