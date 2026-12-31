using System;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The eye camera's Shift+P: the view saved as the resort's menu shot (TS saveMenuShot, attract_files.mjs).</summary>
    public sealed class MenuShotFilesTests
    {
        string _root;

        [SetUp]
        public void Folder()
        {
            _root = Path.Combine(Path.GetTempPath(), "sba-shots-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void Clean() => Directory.Delete(_root, true);

        static readonly ShotWeather Clear = new ShotWeather { Clouds = "off", Hour = 15.5, Month = 2, NewSnow = "none", SnowDay = "mid" };

        static JObject ShotAt(string id, double x) =>
            MenuShotFiles.Shot(new EyePose { x = x, y = -20.04, h = 10.26, pitch = -8.04, fov = 60.06, eye = 12.345 }, id, "", "Vail",
                Clear);

        string Write(string rel, string text)
        {
            string p = Path.Combine(_root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text);
            return p;
        }

        [Test]
        public void TheNameIsSluggedAndChecked()
        {
            Assert.AreEqual("back-bowls-_2", MenuShotFiles.SlugOf("  Back Bowls!!_2-- "));
            Assert.AreEqual("", MenuShotFiles.SlugOf(" !! "), "nothing left: the form stays open");
            Assert.Throws<ArgumentException>(() => ShotAt("_lead", 0), "TS SLUG: a letter or digit first");
            Assert.Throws<ArgumentException>(() => ShotAt(new string('a', 41), 0), "up to 40");
            Assert.Throws<ArgumentException>(() => MenuShotFiles.Shot(new EyePose { x = double.NaN }, "a", "", "", Clear));
        }

        [Test]
        public void TheShotIsRoundedWithTsDefaults()
        {
            var s = ShotAt("rim", 1.25);
            Assert.AreEqual(1.3, (double)s["x"], 1e-12);
            Assert.AreEqual(-20.0, (double)s["y"], 1e-12);
            Assert.AreEqual(11.0, (double)s["h"], 1e-12, "half the 1.5 deg pan right of the view, then to 0.1");
            Assert.AreEqual(-8.0, (double)s["pitch"], 1e-12);
            Assert.AreEqual(60.1, (double)s["fov"], 1e-12);
            Assert.AreEqual(12.35, (double)s["eye"], 1e-12);
            Assert.AreEqual("rim", (string)s["place"], "no place typed: the name");
            Assert.AreEqual(4, (double)s["dolly"]);
            Assert.AreEqual(26, (double)s["period"]);
            var c = (JObject)s["conditions"];
            Assert.AreEqual("off", (string)c["clouds"]);
            Assert.AreEqual(15.5, (double)c["timeOfDay"]);
            Assert.AreEqual(0, (double)c["cloudTime"]);
            var pack = MenuShotFiles.Shot(default(EyePose), "p", "", "", new ShotWeather { Clouds = "few", Month = 3 });
            Assert.AreEqual("pack", (string)pack["conditions"]["timeOfDay"], "no hour: the pack's");
            Assert.False(s.ContainsKey("note"));
        }

        [Test]
        public void TheGamesFolderIsKeyedBySlug()
        {
            Write("index.json", "{\"other\": {\"ghosts\": [\"x.json\"]}}");
            var (file, removed) = MenuShotFiles.Save(Path.Combine(_root, "vail"), "vail", ShotAt("rim", 1));
            Assert.AreEqual(Path.Combine(_root, "vail", "shots.json"), file);
            Assert.IsEmpty(removed);
            var index = JObject.Parse(File.ReadAllText(Path.Combine(_root, "index.json")));
            Assert.True((bool)index["vail"]["shots"]);
            Assert.AreEqual("x.json", (string)index["other"]["ghosts"][0], "another resort stays");
            var shots = JArray.Parse(File.ReadAllText(file));
            Assert.AreEqual(1, shots.Count);
            Assert.AreEqual("rim", (string)shots[0]["id"]);
            StringAssert.DoesNotContain("\r", File.ReadAllText(file), "LF, as the file is in git");
        }

        [Test]
        public void ThePacksGeneratedMenuKeepsGenerated()
        {
            Write("attract/index.json", "{\"generated\": true, \"ghosts\": []}");
            MenuShotFiles.Save(Path.Combine(_root, "attract"), null, ShotAt("rim", 1));
            var index = JObject.Parse(File.ReadAllText(Path.Combine(_root, "attract", "index.json")));
            Assert.True((bool)index["generated"], "AttractRideTool still takes the pack");
            Assert.True((bool)index["shots"]);
            Assert.False(index.ContainsKey("rim"));
        }

        [Test]
        public void ANewShotTakesTheOldShotsFilesWithIt()
        {
            string dir = Path.Combine(_root, "attract");
            Write("attract/shots.json", "[{\"id\": \"old\", \"x\": 5, \"y\": 1, \"h\": 2, \"pitch\": 0, \"fov\": 60, \"eye\": 10}]");
            Write("attract/index.json", "{\"generated\": true, \"ghosts\": [\"take-1.json\", \"old-start-run-1.json\"], " +
                "\"shotGhosts\": {\"old\": [\"old-start-run-1.json\"], \"keep\": [\"k.json\"]}, \"stills\": [\"old\"], " +
                "\"cast\": {\"every\": 9, \"delay\": {\"take-1.json\": 1, \"old-start-run-1.json\": 2}}, " +
                "\"looks\": {\"old\": \"a\", \"keep\": \"b\"}}");
            foreach (var f in new[] { "take-1.json", "old-start-run-1.json", "old.jpg", "k.json" }) Write("attract/" + f, "{}");
            var (_, removed) = MenuShotFiles.Save(dir, null, ShotAt("rim", 1));
            CollectionAssert.AreEquivalent(new[] { "old-start-run-1.json", "old.jpg" }, removed);
            Assert.False(File.Exists(Path.Combine(dir, "old-start-run-1.json")));
            Assert.False(File.Exists(Path.Combine(dir, "old.jpg")));
            Assert.True(File.Exists(Path.Combine(dir, "take-1.json")), "a recorded take is never touched");
            var index = JObject.Parse(File.ReadAllText(Path.Combine(dir, "index.json")));
            CollectionAssert.AreEqual(new[] { "take-1.json" }, index["ghosts"].ToObject<string[]>());
            Assert.AreEqual("{\"take-1.json\":1}", index["cast"]["delay"].ToString(Newtonsoft.Json.Formatting.None), "nor in the cast");
            Assert.Null(index["shotGhosts"]["old"]);
            Assert.NotNull(index["shotGhosts"]["keep"]);
            Assert.IsEmpty(index["stills"]);
            Assert.Null(index["looks"]["old"]);
            Assert.AreEqual("b", (string)index["looks"]["keep"]);
        }

        [Test]
        public void TheSameShotAgainKeepsItsTakes()
        {
            string dir = Path.Combine(_root, "attract");
            var shot = ShotAt("rim", 1);
            var old = (JObject)shot.DeepClone();
            old["note"] = "hand-picked";
            Write("attract/shots.json", new JArray(old).ToString());
            Write("attract/index.json", "{\"ghosts\": [\"g.json\"], \"shotGhosts\": {\"rim\": [\"g.json\"]}}");
            Write("attract/g.json", "{}");
            var (_, removed) = MenuShotFiles.Save(dir, null, shot);
            Assert.IsEmpty(removed, "the note isn't the camera");
            Assert.True(File.Exists(Path.Combine(dir, "g.json")));
        }

        [Test]
        public void AListedPathNeverReachesOutside()
        {
            string outside = Write("escape.json", "{}");
            Write("attract/shots.json", "[{\"id\": \"old\", \"x\": 5, \"y\": 1, \"h\": 2, \"pitch\": 0, \"fov\": 60, \"eye\": 10}]");
            Write("attract/index.json", "{\"shotGhosts\": {\"old\": [\"../escape.json\"]}}");
            MenuShotFiles.Save(Path.Combine(_root, "attract"), null, ShotAt("rim", 1));
            Assert.True(File.Exists(outside));
        }

        [Test]
        public void ACorruptIndexWritesNothing()
        {
            Write("attract/index.json", "{ not json");
            Assert.Catch<Newtonsoft.Json.JsonException>(() => MenuShotFiles.Save(Path.Combine(_root, "attract"), null, ShotAt("rim", 1)));
            Assert.False(File.Exists(Path.Combine(_root, "attract", "shots.json")));
        }
    }
}
