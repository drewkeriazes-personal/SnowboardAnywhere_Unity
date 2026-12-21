using System;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The eye camera's P: the shot's name, and the pose recorded on a compare spot's view (TS saveShot).</summary>
    public sealed class EyeShotFilesTests
    {
        string _spot;

        [SetUp]
        public void Spot()
        {
            _spot = Path.Combine(Path.GetTempPath(), "sba-spot-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(_spot, "{\"name\": \"Rim\", \"game\": {\"x\": 1, \"y\": 2}, \"weather\": \"clear\", \"views\": [" +
                "{\"id\": \"east\", \"heading\": 98.9}, {\"id\": \"west\", \"weather\": \"storm\"}], \"latlon\": [1, 2]}");
        }

        [TearDown]
        public void Clean() => File.Delete(_spot);

        static readonly EyePose Pose =
            EyeShotFiles.Rounded(new EyePose { x = -620.04, y = 93.95, h = 99.66, pitch = -9.64, fov = 75, eye = 1.705 });

        [Test]
        public void TheNameIsTheTsDownloadName()
        {
            Assert.AreEqual(-620.0, Pose.x, 1e-12);
            Assert.AreEqual(94.0, Pose.y, 1e-12);
            Assert.AreEqual(99.7, Pose.h, 1e-12);
            Assert.AreEqual(1.71, Pose.eye, 1e-12);
            Assert.AreEqual("vail_-620_94_100.png", EyeShotFiles.Name("vail", Pose));
        }

        [Test]
        public void TheViewGetsThePoseAndTheRestStays()
        {
            string warning = EyeShotFiles.RecordView(_spot, "east", Pose, "clear", "eye-east.jpg", new DateTime(2026, 12, 20));
            Assert.Null(warning);
            var spec = JObject.Parse(File.ReadAllText(_spot));
            var eye = spec["views"][0]["eye"];
            Assert.AreEqual(99.7, (double)eye["h"], 1e-12);
            Assert.AreEqual("clear", (string)eye["weather"]);
            Assert.AreEqual("eye-east.jpg", (string)eye["shot"]);
            Assert.AreEqual("2026-12-20", (string)eye["date"]);
            Assert.AreEqual(98.9, (double)spec["views"][0]["heading"], 1e-12, "the view's own keys stay");
            Assert.Null(spec["views"][1]["eye"], "another view is left alone");
            Assert.NotNull(spec["latlon"]);
            Assert.AreEqual(99.7, EyePose.FromSpot(_spot)[0].h, 1e-12, "StillCapture re-shoots this framing");
            Assert.False(File.Exists(_spot + ".tmp"));
        }

        [Test]
        public void AMissingViewIsAdded()
        {
            EyeShotFiles.RecordView(_spot, "north", Pose, null, "eye-north.jpg", DateTime.Today);
            var views = (JArray)JObject.Parse(File.ReadAllText(_spot))["views"];
            Assert.AreEqual(3, views.Count);
            Assert.AreEqual("north", (string)views[2]["id"]);
            Assert.Null(views[2]["eye"]["weather"], "no weather known, none written");
        }

        [Test]
        public void OtherWeatherThanTheTagWarns()
        {
            StringAssert.Contains("tagged clear", EyeShotFiles.RecordView(_spot, "east", Pose, "overcast", "e.jpg", DateTime.Today));
            StringAssert.Contains("tagged storm", EyeShotFiles.RecordView(_spot, "west", Pose, "clear", "w.jpg", DateTime.Today),
                "the view's tag over the spot's");
            Assert.AreEqual("clear", EyeShotFiles.SpotWeather("off"));
        }
    }
}
