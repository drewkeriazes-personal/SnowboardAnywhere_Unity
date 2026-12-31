using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The replay viewer's take saved into the game's attract folder and listed in its index.json.</summary>
    public sealed class TakeFilesTests
    {
        string _dir;

        [SetUp]
        public void Folder()
        {
            _dir = Path.Combine(Path.GetTempPath(), "sba-takes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void Clean() => Directory.Delete(_dir, true);

        string Index => File.ReadAllText(Path.Combine(_dir, "index.json"));

        [Test]
        public void TheFirstTakeMakesTheIndexAndTheResortsFolder()
        {
            string file = TakeFiles.Save(_dir, "synth", "{\"version\":1}");
            Assert.AreEqual(Path.Combine(_dir, "synth", "take-1.json"), file);
            Assert.AreEqual("{\"version\":1}", File.ReadAllText(file));
            Assert.AreEqual("{\n  \"synth\": {\n    \"ghosts\": [\n      \"take-1.json\"\n    ]\n  }\n}\n", Index,
                "pretty, two spaces, LF, as TS writeIndex");
        }

        [Test]
        public void AResortsOtherKeysAndTheOtherResortsStay()
        {
            var before = new JObject
            {
                ["vail"] = new JObject
                {
                    ["shots"] = true, ["stills"] = new JArray("back-bowls"), ["ghosts"] = new JArray("take-2.json", "line-red-lead.json"),
                },
                ["breckenridge"] = new JObject { ["ghosts"] = new JArray("take-9.json") },
            };
            File.WriteAllText(Path.Combine(_dir, "index.json"), before.ToString(Formatting.Indented));
            TakeFiles.Save(_dir, "vail", "{}");
            var after = JObject.Parse(Index);
            Assert.That(after["vail"]["ghosts"].ToObject<string[]>(),
                Is.EqualTo(new[] { "take-2.json", "line-red-lead.json", "take-3.json" }),
                "listed after the others, one past the resort's highest");
            Assert.That((bool)after["vail"]["shots"] && (string)after["vail"]["stills"][0] == "back-bowls");
            Assert.That(after["breckenridge"]["ghosts"].ToObject<string[]>(), Is.EqualTo(new[] { "take-9.json" }));
        }

        [Test]
        public void ANumberOnDiskIsNotReused()
        {
            var onDisk = new[] { Path.Combine("x", "take-7.json"), "line-a.json" };
            Assert.AreEqual("take-8.json", TakeFiles.NextName(new[] { "take-2.json" }, onDisk),
                "a file moved out of the index still holds its number");
            Assert.AreEqual("take-1.json", TakeFiles.NextName(new string[0], new[] { "take-x.json", "my-take-4.json" }));
        }

        [TestCase("16", "take-17.json", TestName = "ADeletedTakesNumberIsNotReused")]
        [TestCase("\"many\"", "take-14.json", TestName = "ABrokenLastTakeCountsFromTheList")]
        public void LastTake(string last, string next)
        {
            const string cast = "{\"every\":58,\"delay\":{\"take-13.json\":0}}";
            File.WriteAllText(Path.Combine(_dir, "index.json"),
                "{\"vail\": {\"ghosts\": [\"take-13.json\"], \"cast\": " + cast + ", \"lastTake\": " + last + "}}");
            Assert.AreEqual(next, Path.GetFileName(TakeFiles.Save(_dir, "vail", "{}")));
            Assert.AreEqual(cast, JObject.Parse(Index)["vail"]["cast"].ToString(Formatting.None), "the cast is kept");
        }

        [Test]
        public void ACorruptIndexThrowsWithNothingWritten()
        {
            File.WriteAllText(Path.Combine(_dir, "index.json"), "{ not json");
            Assert.Throws<JsonReaderException>(() => TakeFiles.Save(_dir, "synth", "{}"));
            Assert.False(Directory.Exists(Path.Combine(_dir, "synth")), "no orphan take");
            Assert.AreEqual("{ not json", Index);
        }
    }
}
