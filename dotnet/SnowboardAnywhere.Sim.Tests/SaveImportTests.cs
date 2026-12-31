using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Tests;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-28's done-when, first half: a browser export loads in Unity. fixtures/saves/snowboardanywhere-saves-synth.json was
    /// made by the TS game's own export (core/saveExport.ts `downloadSaves`, at 5c6113d) in Node, after a TS Rider rode a
    /// time trial on the synth pack (the top 1 km of Ridge Run as its own course, `ridge-run-top`) and TS TimeTrial saved
    /// the best and its ghost; the other keys are written as the game writes them, with a legacy (pre BUG-055) best.
    /// </summary>
    public class SaveImportTests
    {
        string dir;

        [SetUp] public void tempDir() { dir = Path.Combine(Path.GetTempPath(), "sba-saves-" + Guid.NewGuid().ToString("N")); }
        [TearDown] public void cleanUp() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        internal static string repoFile(params string[] rel)
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(new[] { d.FullName, "fixtures" }.Concat(rel).ToArray());
                if (File.Exists(p) || Directory.Exists(p)) return p;
            }
            throw new FileNotFoundException($"no fixtures/{string.Join("/", rel)} above the test directory");
        }

        static string exportFile => repoFile("saves", "snowboardanywhere-saves-synth.json");
        static Dictionary<string, object> exported => (Dictionary<string, object>)FixtureJson.File(exportFile)["saves"];

        [TestCase("favoriteResorts", "[\"vail\"]")]
        [TestCase("spawn:synth", "{\"x\":1}")]
        [TestCase("session-day", "{\"runs\":3}")]
        public void ASaveTheExportCouldNotReadLeavesYoursAlone(string key, string mine)
        {
            var store = new MemorySaveStore();
            store.setItem(key, mine);
            var r = SaveImport.import($"{{\"format\":\"{SaveImport.FORMAT}\",\"version\":{SaveImport.VERSION},\"saves\":{{\"{key}\":null}}}}", store);
            Assert.That(r.error, Is.Null);
            Assert.That(store.getItem(key), Is.EqualTo(mine));
            Assert.That(r.skipped, Is.EqualTo(new[] { key }));
        }

        [Test]
        public void BrowserExportLoads()
        {
            var r = SaveImport.importFile(exportFile, new FileSaveStore(dir));
            Assert.That(r.error, Is.Null);
            Assert.That(r.skipped, Is.Empty);
            Assert.That(r.kept, Is.Empty);
            Assert.That(r.imported, Is.EquivalentTo(new[]
            {
                "ghost:synth:ridge-run-top:real", "ghost:synth:fall-line:arcade", "outrun:synth:normal:base", "pressBest:synth",
                "run-pbs", "session-day", "favoriteResorts", "spawn:synth",
            }));

            // a new store on the same folder (the game started again) reads them
            var store = new FileSaveStore(dir);
            var saves = exported;
            // each save as TS stored it: the same JSON text (the export is JSON.stringify of the parsed values)
            foreach (var k in saves.Keys.Where(k => k != "ghost:synth:fall-line"))
                Assert.That(store.getItem(k), Is.EqualTo(GameJson.Write(saves[k])), k);

            var trial = new TimeTrial("synth", new List<Course>(), store);
            var best = trial.loadBest(new Course { id = "ridge-run-top" });
            var want = (Dictionary<string, object>)saves["ghost:synth:ridge-run-top:real"];
            var ws = (List<object>)want["samples"];
            Assert.That(best.time, Is.EqualTo((double)want["time"]));
            Assert.That(best.jumpMode, Is.EqualTo(JumpMode.Real));
            Assert.That(best.samples.Length, Is.EqualTo(ws.Count).And.EqualTo(392));
            for (int i = 0; i < ws.Count; i++)
            {
                var s = (Dictionary<string, object>)ws[i];
                var g = best.samples[i];
                Assert.That(new[] { g.t, g.x, g.y, g.z, g.h, g.lg, g.e, g.f }, Is.EqualTo(new[] { "t", "x", "y", "z", "h", "lg", "e", "f" }.Select(k => (double)s[k]).ToArray()), $"sample {i}");
            }
            Assert.That(best.splits, Is.EqualTo(((List<object>)want["splits"]).Cast<double>()));

            // the legacy best was dated before Real jumps: it is an Arcade best now, and the old key is gone
            Assert.That(store.getItem("ghost:synth:fall-line"), Is.Null);
            trial.mode = JumpMode.Arcade;
            var legacy = trial.loadBest(new Course { id = "fall-line" });
            Assert.That(legacy.jumpMode, Is.EqualTo(JumpMode.Arcade));
            Assert.That(legacy.samples.Length, Is.EqualTo(40));
            Assert.That(trial.loadBest(new Course { id = "fall-line" }, JumpMode.Real), Is.Null);
        }

        [Test]
        public void ExportTextRoundTrips()
        {
            // the writer is JSON.stringify for every value in a real export, so a save the port writes back is byte-identical
            string text = File.ReadAllText(exportFile).TrimEnd('\n');
            Assert.That(GameJson.Write(FixtureJson.Parse(text)), Is.EqualTo(text));
        }

        [Test]
        public void FilesPerKey()
        {
            var store = new FileSaveStore(dir);
            Assert.That(store.getItem("ghost:vail:simba:real"), Is.Null);
            store.setItem("ghost:vail:simba:real", "{\"time\":1}");
            store.setItem("favoriteResorts", "[\"a\"]");
            store.setItem("favoriteresorts", "[\"b\"]"); // a case-blind disk keeps these apart
            Assert.That(Path.GetFileName(store.pathOf("ghost:vail:simba:real")), Is.EqualTo("ghost%3Avail%3Asimba%3Areal.json"));
            Assert.That(store.getItem("favoriteResorts"), Is.EqualTo("[\"a\"]"));
            Assert.That(store.getItem("favoriteresorts"), Is.EqualTo("[\"b\"]"));
            store.setItem("ghost:vail:simba:real", "{\"time\":0.5}"); // replaced in place
            Assert.That(new FileSaveStore(dir).getItem("ghost:vail:simba:real"), Is.EqualTo("{\"time\":0.5}"));
            Assert.That(Directory.GetFiles(dir).Select(Path.GetFileName), Is.EquivalentTo(new[] { "ghost%3Avail%3Asimba%3Areal.json", "favorite%52esorts.json", "favoriteresorts.json" }));
            store.removeItem("ghost:vail:simba:real");
            store.removeItem("not-there");
            Assert.That(store.getItem("ghost:vail:simba:real"), Is.Null);
            Assert.That(FileSaveStore.inFolder("/data").dir, Is.EqualTo(Path.Combine("/data", "saves")));
        }

        static string file(string saves) => "{\"format\":\"snowboardanywhere-saves\",\"version\":1,\"exported\":\"2026-11-30T00:00:00.000Z\",\"saves\":" + saves + "}";

        [Test]
        public void BetterSaveStays()
        {
            var store = new MemorySaveStore();
            store.setItem("ghost:vail:simba:real", "{\"time\":50,\"splits\":[],\"samples\":[],\"date\":\"2026-11-20T00:00:00.000Z\",\"jumpMode\":\"real\"}");
            store.setItem("ghost:vail:born-free:real", "{\"time\":90,\"splits\":[],\"samples\":[],\"date\":\"2026-11-20T00:00:00.000Z\",\"jumpMode\":\"real\"}");
            store.setItem("outrun:vail:normal:base", "{\"score\":900,\"time\":40,\"date\":\"2026-11-21\"}");
            store.setItem("pressBest:vail", "5.5");
            store.setItem("run-pbs", "{\"Simba\":{\"time\":60,\"speed\":20},\"Riva\":{\"time\":70,\"speed\":22}}");
            store.setItem("session-day", "{\"date\":\"2026-11-29\",\"vertical\":5,\"runs\":1,\"lifts\":1}");
            var r = SaveImport.import(file(
                "{\"ghost:vail:simba:real\":{\"time\":55,\"splits\":[],\"samples\":[],\"date\":\"x\",\"jumpMode\":\"real\"}," +
                "\"ghost:vail:born-free\":{\"time\":80,\"splits\":[],\"samples\":[],\"date\":\"2026-11-15T00:00:00.000Z\"}," +
                "\"outrun:vail:normal:base\":{\"score\":1200,\"time\":61,\"date\":\"2026-11-22\"}," +
                "\"pressBest:vail\":4.25," +
                "\"run-pbs\":{\"Simba\":{\"time\":58,\"speed\":19},\"Lost Boy\":{\"time\":90,\"speed\":15}}," +
                "\"session-day\":{\"date\":\"2026-11-30\",\"vertical\":944,\"runs\":1,\"lifts\":0}," +
                "\"settings\":{\"fov\":60},\"lastPack\":\"vail\"}"), store);
            Assert.That(r.error, Is.Null);
            Assert.That(r.kept, Is.EquivalentTo(new[] { "ghost:vail:simba:real", "pressBest:vail" }));
            Assert.That(r.skipped, Is.EquivalentTo(new[] { "settings", "lastPack" }));
            // the faster legacy best (dated after Real jumps) beats the slower Real one
            Assert.That(r.imported, Is.EquivalentTo(new[] { "ghost:vail:born-free:real", "outrun:vail:normal:base", "run-pbs", "session-day" }));
            Assert.That(store.getItem("ghost:vail:simba:real"), Does.Contain("\"time\":50"));
            Assert.That(store.getItem("ghost:vail:born-free:real"), Is.EqualTo("{\"time\":80,\"splits\":[],\"samples\":[],\"date\":\"2026-11-15T00:00:00.000Z\",\"jumpMode\":\"real\"}"));
            Assert.That(store.getItem("outrun:vail:normal:base"), Is.EqualTo("{\"score\":1200,\"time\":61,\"date\":\"2026-11-22\"}"));
            Assert.That(store.getItem("pressBest:vail"), Is.EqualTo("5.5"));
            Assert.That(store.getItem("run-pbs"), Is.EqualTo("{\"Simba\":{\"time\":58,\"speed\":20},\"Riva\":{\"time\":70,\"speed\":22},\"Lost Boy\":{\"time\":90,\"speed\":15}}"));
            Assert.That(store.getItem("session-day"), Is.EqualTo("{\"date\":\"2026-11-30\",\"vertical\":944,\"runs\":1,\"lifts\":0}"));
        }

        /// <summary>the What's new page's tags put away on either PC stay away</summary>
        [Test]
        public void WhatWasTriedOnEitherSideStaysTried()
        {
            var store = new MemorySaveStore();
            Assert.That(SaveImport.import(file("{\"funTried\":[\"skis\"]}"), store).imported, Is.EquivalentTo(new[] { "funTried" }));
            SaveImport.import(file("{\"funTried\":[\"outrun\",\"skis\",3]}"), store);
            Assert.That(store.getItem("funTried"), Is.EqualTo("[\"skis\",\"outrun\"]"));
            var bad = SaveImport.import(file("{\"funTried\":\"skis\"}"), store);
            Assert.That(bad.skipped, Is.EquivalentTo(new[] { "funTried" }));
            Assert.That(store.getItem("funTried"), Is.EqualTo("[\"skis\",\"outrun\"]"), "a list of another shape changes nothing");
        }

        /// <summary>a Challenge best goes in beside Speed's, and only a better one of its own keeps it out</summary>
        [Test]
        public void ChallengeBestsImportApart()
        {
            var store = new MemorySaveStore();
            store.setItem("ghost:vail:simba:real", "{\"time\":50,\"jumpMode\":\"real\"}");
            store.setItem("ghost:vail:simba:real:challenge:ice", "{\"time\":30,\"jumpMode\":\"real\",\"challenge\":\"ice\"}");
            var r = SaveImport.import(file("{\"ghost:vail:simba:real:challenge:fire\":{\"time\":40,\"jumpMode\":\"real\",\"challenge\":\"fire\"},"
                + "\"ghost:vail:simba:real:challenge:ice\":{\"time\":35,\"jumpMode\":\"real\",\"challenge\":\"ice\"}}"), store);
            Assert.That(r.imported, Is.EquivalentTo(new[] { "ghost:vail:simba:real:challenge:fire" }));
            Assert.That(r.kept, Is.EquivalentTo(new[] { "ghost:vail:simba:real:challenge:ice" }));
            Assert.That(store.getItem("ghost:vail:simba:real"), Is.EqualTo("{\"time\":50,\"jumpMode\":\"real\"}"), "Speed's stays");
        }

        [TestCase("not json", "not a SnowboardAnywhere save export")]
        [TestCase("{\"format\":\"snowboardanywhere-saves\",\"version\":1,\"saves\":{\"x\"", "not a SnowboardAnywhere save export")]
        [TestCase("{\"format\":\"other\",\"version\":1,\"saves\":{}}", "not a SnowboardAnywhere save export")]
        [TestCase("{\"format\":\"snowboardanywhere-saves\",\"version\":2,\"saves\":{}}", "made by a newer game (save export version 2)")]
        [TestCase("{\"format\":\"snowboardanywhere-saves\",\"version\":1}", "the file has no saves")]
        public void NotAnExport(string text, string error)
        {
            var store = new MemorySaveStore();
            Assert.That(SaveImport.import(text, store).error, Is.EqualTo(error));
            Assert.That(store.items, Is.Empty);
        }
    }
}
