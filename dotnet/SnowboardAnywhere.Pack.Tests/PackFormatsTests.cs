using System;
using System.IO;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>reads.json, the pack formats the game reads, and the reader refusing the rest.</summary>
    public class PackFormatsTests
    {
        static string Folder => TestContext.CurrentContext.TestDirectory;

        [Test]
        public void TheShippedRangeReadsTheContractsFormat()
        {
            var formats = PackFormats.Load(Folder);
            var contract = PackContract.Load(Folder);
            Assert.That(formats.Reads(contract.FormatVersion), Is.True,
                $"reads.json ({formats}) must read the format MapPacker writes ({contract.FormatVersion}), "
                + "or MapPacker's contract check fails");
        }

        [TestCase("{\"reads\": [1, 1]}", 1, 1)]
        [TestCase("{ \"reads\": [1, 3], \"note\": \"ignored\" }", 1, 3)]
        [TestCase("{\"reads\": [2.0, 2]}", 2, 2)]
        public void ParsesARange(string json, int lo, int hi)
        {
            var f = PackFormats.Parse(json);
            Assert.That((f.Lowest, f.Newest), Is.EqualTo((lo, hi)));
        }

        [TestCase("{\"reads\": [2, 1]}")]
        [TestCase("{\"reads\": [0, 1]}")]
        [TestCase("{\"reads\": [1.5, 2]}")]
        [TestCase("{\"reads\": [1]}")]
        [TestCase("{\"reads\": [1, 2, 3]}")]
        [TestCase("{\"reads\": null}")]
        [TestCase("{\"reads\": \"1\"}")]
        [TestCase("{}")]
        [TestCase("not json")]
        public void RefusesAnyOtherShape(string json) =>
            Assert.Throws<InvalidDataException>(() => PackFormats.Parse(json), json);

        [Test]
        public void ReaderAcceptsOnlyTheRange()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-formats-" + Guid.NewGuid().ToString("N"));
            void meta(string format) =>
                File.WriteAllText(Path.Combine(dir, "meta.json"), $"{{\"slug\":\"tiny\",{format}\"zRange\":[0,1]}}");
            Directory.CreateDirectory(dir);
            try
            {
                var one = new PackFormats(1, 1);
                meta("\"formatVersion\":1,");
                Assert.That(PackReader.Load(dir, one).Meta.FormatVersion, Is.EqualTo(1));
                meta("\"formatVersion\":0,");
                Assert.That(Assert.Throws<InvalidDataException>(() => PackReader.Load(dir, one)).Message,
                    Is.EqualTo("the tiny pack is format 0, this game reads 1: rebuild it in MapPacker"));
                meta("");
                Assert.That(Assert.Throws<InvalidDataException>(() => PackReader.Load(dir, one)).Message,
                    Is.EqualTo("the tiny pack is format 0, this game reads 1: rebuild it in MapPacker"), "no formatVersion is format 0");
                meta("\"formatVersion\":2,");
                Assert.That(Assert.Throws<InvalidDataException>(() => PackReader.Load(dir, one)).Message,
                    Is.EqualTo("the tiny pack is format 2, newer than this game's 1: update the game"));
                Assert.That(PackReader.Load(dir, new PackFormats(1, 2)).Meta.FormatVersion, Is.EqualTo(2),
                    "a range reads each format in it");
                Assert.That(PackReader.Load(dir).Meta.FormatVersion, Is.EqualTo(2), "no range: the tests' fixture reads");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
