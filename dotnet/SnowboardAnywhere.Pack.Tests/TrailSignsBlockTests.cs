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
                + "{\"name\":\"Up\",\"kind\":\"lift\",\"leaves\":350}]}],\"left\":[{\"id\":\"top C\",\"why\":\"noRoom\"}]}");
            Assert.That((b.Version, b.Estimated, b.Signs.Count), Is.EqualTo((1, true, 1)));
            var s = b.Signs[0];
            Assert.That((s.Id, s.Reason, s.X, s.Y, s.Heading), Is.EqualTo(("split A, B", TrailSignReason.Split, -1.5, 2.0, 289.0)));
            var (run, lift) = (s.Panels[0], s.Panels[1]);
            Assert.That((run.Name, run.Kind, run.Difficulty, run.Groomed, run.Leaves),
                Is.EqualTo(("Évettes", TrailPanelKind.Run, "easy", true, 10.0)));
            Assert.That((lift.Kind, lift.Difficulty, lift.Groomed), Is.EqualTo((TrailPanelKind.Lift, (string)null, false)));
            Assert.That((b.Left[0].Id, b.Left[0].Why), Is.EqualTo(("top C", TrailSignLeftWhy.NoRoom)));
        }

        [Test]
        public void EmptyIsNotAbsent()
        {
            var b = Read("{\"version\":1,\"signs\":[]}");
            Assert.That((b.Version, b.Signs.Count, b.Left.Count), Is.EqualTo((1, 0, 0)));
        }

        [TestCase("{\"version\":2,\"signs\":{\"by\":\"zone\"}}", 2)]
        [TestCase("{\"signs\":[]}", 0)]
        [TestCase("{\"version\":\"new\"}", 0)]
        [TestCase("[]", 0)]
        public void AVersionItDoesNotKnowIsNotReadFurther(string block, int version)
        {
            var b = Read(block);
            Assert.That((b.Version, b.Signs.Count), Is.EqualTo((version, 0)));
        }

        [Test]
        public void WordsItDoesNotKnowReadUnknown()
        {
            var b = Read("{\"version\":1,\"signs\":[{\"id\":\"a\",\"reason\":\"village\"}],\"left\":[{\"id\":\"b\",\"why\":\"cliff\"}]}");
            Assert.That((b.Signs[0].Reason, b.Left[0].Why), Is.EqualTo((TrailSignReason.Unknown, TrailSignLeftWhy.Unknown)));
        }
    }
}
