using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The menu's attract content read from the game's own attract folder, as Unity passes it from StreamingAssets.</summary>
    public sealed class AttractContentTests
    {
        static string GameAttract => Path.Combine(Repo.StreamingAssets, "attract");

        [Test]
        public void VailsShotsAndTakesComeFromTheGameFolder()
        {
            var a = AttractContent.Load(PackReader.Load(Repo.PackDir("vail")), GameAttract);
            Assert.AreEqual(Path.Combine(GameAttract, "vail"), a.dir);
            Assert.That(a.ghosts, Is.Not.Empty, "the hand-made takes");
            var shot = a.Shot("Vail", 0, 0, 0);
            Assert.AreEqual(("back-bowls", 50.0), (shot.id, shot.fov), "the first of shots.json");
        }

        [Test]
        public void NoEntryFallsBackToTheStart()
        {
            var a = AttractContent.Load(PackReader.Load(Repo.PackDir("synth")), GameAttract);
            Assert.AreEqual(((string)null, 0, 0), (a.dir, a.shots.Count, a.ghosts.Count), "no entry");
            var shot = a.Shot("Synth", 10, 20, System.Math.PI / 2);
            Assert.AreEqual(("start", 10.0, 20.0, 90.0, -10.0, 55.0, 15.0),
                (shot.id, shot.x, shot.y, shot.h, shot.pitch, shot.fov, shot.eye), "downhill from 15 m up");
        }

        const string Build = "20261125T165832Z-503a2e";
        const string Conditions =
            "{\"clouds\": \"off\", \"timeOfDay\": 11, \"month\": 2, \"newSnow\": \"none\", \"snowDay\": \"mid\", \"valleyFog\": false, \"cloudTime\": 0}";

        /// <summary>a pose and conditions in shots.json's form, at `x` (the shot itself is at 10)</summary>
        static string Pose(double x, string conditions = Conditions) =>
            "{\"x\": " + x.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ", \"y\": 20, \"h\": 150, \"pitch\": -12, \"fov\": 50, \"eye\": 9, \"conditions\": " + conditions + "}";

        static readonly string Shot = "{\"id\": \"bowl\", " + Pose(10).Substring(1);

        /// <summary>a game attract folder holding `entry` for slug "r" and a shots.json with the one shot above</summary>
        static AttractContent Content(string entry)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-attract-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "r"));
            File.WriteAllText(Path.Combine(dir, "index.json"), "{\"r\": " + entry + "}");
            File.WriteAllText(Path.Combine(dir, "r", "shots.json"), "[" + Shot + "]");
            return AttractContent.From(AttractEntry.find(dir, "r", null));
        }

        static string Layer(string look) =>
            "{\"shots\": true, \"stills\": [\"bowl\"], \"engines\": {\"unity\": {\"stills\": [\"bowl\"], \"looks\": {\"bowl\": "
            + look + "}}}}";

        static string StillOf(AttractContent a) => a.StillFor(a.Shot("R", 0, 0, 0), Build);

        [Test]
        public void TheUnityStillShowsOnItsPackBuild()
        {
            var a = Content(Layer("{\"code\": \"c\", \"pack\": \"" + Build + "\"}"));
            Assert.AreEqual(Path.Combine(a.dir, "unity", "bowl.jpg"), StillOf(a));
            Assert.IsNull(a.StillFor(a.Shot("R", 0, 0, 0), "20261201T000000Z-000000"), "another build: not this picture");
            Assert.IsNull(a.StillFor(a.Shot("R", 0, 0, 0), null), "a pack with no build");
        }

        [Test]
        public void OnlyTheUnityLayerGivesAStill()
        {
            Assert.IsNull(StillOf(Content("{\"shots\": true, \"stills\": [\"bowl\"], \"looks\": {\"bowl\": {\"pack\": \"" + Build
                + "\"}}}")),
                "the TS still is another engine's picture");
            Assert.IsNull(StillOf(Content("{\"shots\": true, \"engines\": 3}")), "engines not an object");
            Assert.IsNull(StillOf(Content("{\"shots\": true, \"engines\": {\"unity\": {\"looks\": {}}}}")), "no stills");
            Assert.IsNull(StillOf(Content("{\"shots\": true, \"engines\": {\"unity\": {\"stills\": [\"other\"]}}}")), "not this shot");
            Assert.IsNull(StillOf(Content("{\"shots\": true, \"engines\": {\"unity\": {\"stills\": [\"bowl\"]}}}")), "no look");
        }

        [Test]
        public void ALookWithItsShotShowsOnAnyBuildWhileThePoseAndConditionsMatch()
        {
            string Look(string shot) => Layer("{\"code\": \"c\", \"pack\": \"old\", \"shot\": " + shot + "}");
            Assert.NotNull(StillOf(Content(Look(Pose(10.004)))), "under a centimetre off, another build");
            Assert.IsNull(StillOf(Content(Look(Pose(10.02)))), "two centimetres off");
            Assert.IsNull(StillOf(Content(Look(Pose(10, Conditions.Replace("\"off\"", "\"storm\""))))), "other weather");
            Assert.IsNull(StillOf(Content(Look(Pose(10, Conditions.Replace(", \"cloudTime\": 0", ""))))), "a condition the still does not record");
        }

        /// <summary>the game's own shots open on their Unity still on a first launch, whatever the pack's build: the look's
        /// `shot` must stay the shot in shots.json, so editing the pose or conditions there fails here until it is reshot</summary>
        [TestCase("vail", "back-bowls")]
        [TestCase("breckenridge", "top-of-imperial-bowl")]
        public void TheGameOwnedShotsShowTheirUnityStill(string slug, string shotId)
        {
            var a = AttractContent.From(AttractEntry.find(GameAttract, slug, null));
            var shot = a.Shot(slug, 0, 0, 0);
            Assert.AreEqual(shotId, shot.id);
            string still = a.StillFor(shot, "20990101T000000Z-000000");
            Assert.AreEqual(Path.Combine(GameAttract, slug, "unity", shotId + ".jpg"), still);
            Assert.That(still, Does.Exist);
        }

        [Test]
        public void ShotsCarryTheirConditions()
        {
            var c = Content("{\"shots\": true}").Shot("R", 0, 0, 0).conditions;
            Assert.AreEqual((Cover.Off, (double?)11, 2, "none", SnowDay.mid, false, 0.0),
                (c.Clouds, c.Hour, c.Month, c.NewSnow, c.Day, c.ValleyFog, c.CloudTime));
            Assert.AreSame(ShotConditions.Default, new AttractContent().Shot("R", 0, 0, 0).conditions,
                "the start shot: TS DEFAULT_CONDITIONS");
        }

        [Test]
        public void MissingOrUnknownConditionsReadAsTheDefaults()
        {
            ShotConditions Read(string json, out bool complete) =>
                ShotConditions.Parse((Dictionary<string, object>)Json.Parse(json), out complete);
            var d = ShotConditions.Default;
            Assert.AreEqual((Cover.Few, (double?)null, 2, "none", SnowDay.mid, false, 0.0),
                (d.Clouds, d.Hour, d.Month, d.NewSnow, d.Day, d.ValleyFog, d.CloudTime), "TS DEFAULT_CONDITIONS");
            Assert.True(Read(Conditions, out bool all).SameAs(Read(Conditions, out _)));
            Assert.True(all);
            var c = Read("{\"clouds\": \"hail\", \"timeOfDay\": \"pack\", \"month\": 13, \"snowDay\": \"slush\"}", out bool some);
            Assert.False(some, "three fields missing");
            Assert.AreEqual((Cover.Scattered, (double?)null, 2, "none", SnowDay.mid), (c.Clouds, c.Hour, c.Month, c.NewSnow, c.Day),
                "an unknown weather is scattered, as the setting; the pack's sun; a month out of range is February");
            Assert.AreSame(d, ShotConditions.Parse(null, out bool none));
            Assert.False(none);
        }
    }
}
