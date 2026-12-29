using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>features.json `trailSigns` as the game reads it</summary>
    public sealed class TrailSignsBlockTests
    {
        static TrailSignsBlock Read(string block) => Features.Parse("{\"trailSigns\":" + block + "}").TrailSigns;

        [Test]
        public void AbsentOrNullReadsNull()
        {
            Assert.That(Features.Parse("{\"runs\": []}").TrailSigns, Is.Null);
            Assert.That(Read("null"), Is.Null);
        }

        [Test]
        public void ReadsSignsPanelsAndThoseLeftOut()
        {
            var b = Read("{\"version\":1,\"estimated\":true,"
                + "\"signs\":[{\"id\":\"split A, B\",\"reason\":\"split\",\"x\":-1.5,\"y\":2,\"heading\":289,"
                + "\"panels\":[{\"name\":\"Évettes\",\"kind\":\"run\",\"difficulty\":\"easy\",\"groomed\":true,\"leaves\":10},"
                + "{\"name\":\"Up\",\"kind\":\"lift\",\"leaves\":350}]}],\"left\":[{\"id\":\"top C\",\"x\":3,\"y\":4.5,\"why\":\"trees\"}]}");
            Assert.That((b.Version, b.Estimated, b.Signs.Count), Is.EqualTo((1, true, 1)));
            var s = b.Signs[0];
            Assert.That((s.Id, s.Reason, s.X, s.Y, s.Heading), Is.EqualTo(("split A, B", TrailSignReason.Split, -1.5, 2.0, 289.0)));
            var (run, lift) = (s.Panels[0], s.Panels[1]);
            Assert.That((run.Name, run.Kind, run.Difficulty, run.Groomed, run.Leaves),
                Is.EqualTo(("Évettes", TrailPanelKind.Run, "easy", true, 10.0)));
            Assert.That((lift.Kind, lift.Difficulty, lift.Groomed), Is.EqualTo((TrailPanelKind.Lift, (string)null, false)));
            var left = b.Left[0];
            Assert.That((left.Id, left.X, left.Y, left.Why), Is.EqualTo(("top C", 3.0, 4.5, TrailSignLeftWhy.Trees)));
            Assert.That(b.Problem, Is.Null);
        }

        [Test]
        public void EmptyIsNotAbsent()
        {
            var b = Read("{\"version\":1,\"signs\":[]}");
            Assert.That((b.Version, b.Signs.Count, b.Left.Count, b.Problem), Is.EqualTo((1, 0, 0, (string)null)));
        }

        [TestCase("{\"version\":2,\"signs\":{\"by\":\"zone\"}}", 2)]
        [TestCase("{\"signs\":[]}", 0)]
        [TestCase("{\"version\":\"new\"}", 0)]
        [TestCase("[]", 0)]
        public void AVersionItDoesNotKnowIsNotReadFurther(string block, int version)
        {
            var b = Read(block);
            Assert.That((b.Version, b.Signs.Count), Is.EqualTo((version, 0)));
            Assert.That(b.Problem, Does.Contain($"version {version}"));
        }

        const string Sign = "{\"version\":1,\"signs\":[{\"id\":\"a\",\"x\":1,\"y\":2,\"heading\":3,\"panels\":[{\"name\":\"A\",\"leaves\":4}]}]}";

        [TestCase("{\"version\":1}")]
        [TestCase("{\"version\":1,\"signs\":{}}")]
        [TestCase("{\"version\":1,\"signs\":[null]}")]
        [TestCase("\"x\":1,", "")]
        [TestCase("\"heading\":3", "\"heading\":\"north\"")]
        [TestCase("\"y\":2", "\"y\":\"NaN\"")]
        [TestCase("\"name\":\"A\",", "")]
        [TestCase("[{\"name\":\"A\",\"leaves\":4}]", "null")]
        [TestCase("{\"name\":\"A\",\"leaves\":4}", "null")]
        public void ABlockWithAFaultSaysSoAndThePackStillLoads(string was, string now = null)
        {
            Assert.That(Read(Sign).Problem, Is.Null, "sound before");
            var f = Features.Parse("{\"runs\":[{\"name\":\"A\",\"points\":[]}],\"trailSigns\":" + (now == null ? was : Sign.Replace(was, now)) + "}");
            Assert.That(f.Runs.Count, Is.EqualTo(1));
            Assert.That(f.TrailSigns.Problem ?? "none", Does.Contain("can't be read"));
            Assert.That(f.TrailSigns.Signs, Is.Empty, "none of it is kept");
        }

        [Test]
        public void WordsItDoesNotKnowReadUnknown()
        {
            var b = Read("{\"version\":1,\"signs\":[{\"id\":\"a\",\"reason\":\"village\",\"x\":0,\"y\":0,\"heading\":0,\"panels\":[]}],\"left\":[{\"id\":\"b\",\"why\":\"cliff\"}]}");
            Assert.That((b.Signs[0].Reason, b.Left[0].Why), Is.EqualTo((TrailSignReason.Unknown, TrailSignLeftWhy.Unknown)));
        }
    }
}
