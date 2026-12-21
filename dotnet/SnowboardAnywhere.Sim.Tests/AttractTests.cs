using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-28's done-when, second half: every attract take plays. fixtures/attract/attract-playback.json is the TS menu
    /// ghosts (world/AttractGhosts.ts at 5c6113d) in Node, every take of vail (52) and breckenridge (32) from the TS game's
    /// game/public/attract/: each take's length, delay and cycle, its pose at four take times, the visible window fitted
    /// with a disk in place of the frustum, and the menu clock at 12 moments (every 24th frame for the two takes copied to
    /// fixtures/attract/, so CI plays those). The rest need the TS game's attract folder: SBA_ATTRACT, else skipped.
    /// </summary>
    public class AttractTests
    {
        static Dictionary<string, object> playback => (Dictionary<string, object>)Json.Parse(File.ReadAllText(SaveImportTests.repoFile("attract", "attract-playback.json")));

        static string tsAttract()
        {
            string dir = Environment.GetEnvironmentVariable("SBA_ATTRACT");
            if (dir == null || !File.Exists(Path.Combine(dir, "index.json"))) Assert.Ignore($"no TS attract folder at {dir} (set SBA_ATTRACT to the TS game's game/public/attract)");
            return dir;
        }

        static double n(object o) => o is bool b ? (b ? 1 : 0) : (double)o;
        static double[] nums(object o) => ((List<object>)o).Select(n).ToArray();
        static double[] pose(ReplaySample s) => new double[] { s.t, s.x, s.y, s.z, s.h, s.hd, s.f, s.ln, s.fl, s.cf };
        const double EPS = 1e-9;

        /// <summary>every take in `dir`'s manifest for `slug` plays as TS played it; returns how many</summary>
        static int playsAsTs(string dir, string slug)
        {
            var resort = (Dictionary<string, object>)((Dictionary<string, object>)playback["resorts"])[slug];
            var want = ((List<object>)resort["takes"]).Cast<Dictionary<string, object>>().ToDictionary(t => (string)t["file"]);
            var dts = nums(playback["dts"]);
            var ghosts = AttractEntry.find(dir, slug, null).load();
            foreach (var g in ghosts)
            {
                var w = want[g.file];
                string at = $"{slug}/{g.file}";
                Assert.That(g.take.replay.samples.Count, Is.EqualTo(n(w["samples"])), at);
                Assert.That(new[] { g.dur, g.delay, g.every }, Is.EqualTo(new[] { n(w["dur"]), n(w["delay"]), n(w["every"]) }), at);
                var poses = (List<object>)w["poses"];
                double[] us = { 0, 0.37, 0.71, 1 };
                for (int i = 0; i < 4; i++) Assert.That(pose(g.take.replay.at(g.dur * us[i])), Is.EqualTo(nums(poses[i])).Within(EPS), $"{at} pose at {us[i]}");

                var c = nums(w["centre"]);
                g.fitWindow(s => DetMath.hypot(s.x - c[0], s.y - c[1]) < 60);
                Assert.That(new[] { g.from, g.to, g.fadeIn ? 1 : 0, g.fadeOut ? 1 : 0 }, Is.EqualTo(new[] { n(w["from"]), n(w["to"]), n(w["fadeIn"]), n(w["fadeOut"]) }), $"{at} window");

                // the menu clock: TS adds each frame's dt to its time, so this does too
                var clock = ((List<object>)w["clock"]).Select(nums).ToList();
                double t = 0;
                for (int f = 0, k = 0; k < clock.Count; f++)
                {
                    t += dts[f % 4];
                    if (clock[k][0] != f) continue;
                    var e = clock[k++];
                    Assert.That(t, Is.EqualTo(e[1]), $"{at} frame {f}");
                    double lt = g.localTime(t);
                    Assert.That(lt, Is.EqualTo(e[2]).Within(EPS), $"{at} frame {f} take time");
                    var s = g.poseAt(t);
                    Assert.That(s != null ? 1 : 0, Is.EqualTo(e[3]), $"{at} frame {f} shown");
                    if (s == null) continue;
                    Assert.That(g.alpha(lt), Is.EqualTo(e[4]).Within(EPS), $"{at} frame {f} alpha");
                    Assert.That(new[] { s.x, s.y, s.z }, Is.EqualTo(e.Skip(5).ToArray()).Within(EPS), $"{at} frame {f} pose");
                }
            }
            return ghosts.Count;
        }

        [Test]
        public void FixtureTakesPlayAsTs()
        {
            string dir = SaveImportTests.repoFile("attract");
            // a file the manifest lists but the folder lacks is left out, as TS does
            Assert.That(playsAsTs(dir, "vail"), Is.EqualTo(1));
            Assert.That(playsAsTs(dir, "breckenridge"), Is.EqualTo(1));
            var breck = AttractEntry.find(dir, "breckenridge", null).load()[0].take;
            Assert.That(new object[] { breck.pack, breck.discipline, breck.stance, breck.backdrop, breck.delay > 0 }, Is.EqualTo(new object[] { "breckenridge", "board", "regular", true, true }));
        }

        [Test]
        public void EveryTakePlaysAsTs()
        {
            string dir = tsAttract();
            Assert.That(playsAsTs(dir, "vail"), Is.EqualTo(52));
            Assert.That(playsAsTs(dir, "breckenridge"), Is.EqualTo(32));
        }

        [Test]
        public void PackEntryWhenTheGameHasNone()
        {
            string root = Environment.GetEnvironmentVariable("SBA_PACKS");
            string vail = root == null ? null : Path.Combine(root, "vail");
            if (vail == null || !File.Exists(Path.Combine(vail, "attract", "index.json"))) Assert.Ignore("no vail pack with attract/ (set SBA_PACKS)");
            // no game entry: the pack's own (generated: one still, no takes yet)
            var own = AttractEntry.find(null, "vail", vail);
            Assert.That(own.dir, Is.EqualTo(Path.Combine(vail, "attract")));
            Assert.That(own.shots, Is.True);
            Assert.That(own.stills, Is.EqualTo(new[] { "born-free" }));
            Assert.That(own.load(), Is.Empty);
            // the game's hand-made entry wins
            Assert.That(AttractEntry.find(SaveImportTests.repoFile("attract"), "vail", vail).ghosts.Length, Is.EqualTo(2));
            // synth has neither
            Assert.That(AttractEntry.find(SaveImportTests.repoFile("attract"), "synth", Path.Combine(root, "synth")), Is.Null);
        }

        [Test]
        public void NotATake()
        {
            Assert.That(AttractTake.parse("{\"version\":2,\"samples\":[{\"t\":0},{\"t\":1}]}"), Is.Null);
            Assert.That(AttractTake.parse("{\"version\":1,\"samples\":[{\"t\":0}]}"), Is.Null);
            Assert.That(AttractTake.parse("not json"), Is.Null);
            var t = AttractTake.parse("{\"version\":1,\"pack\":\"x\",\"samples\":[{\"t\":5,\"x\":1},{\"t\":5.5,\"x\":2}]}");
            Assert.That(t.replay.samples.Select(s => s.t), Is.EqualTo(new[] { 0, 0.5 }));
            Assert.That(new AttractGhost(t, "f").localTime(0.75), Is.EqualTo(0.25));
        }

        [Test]
        public void ATakeOfASpanKeepsItsSamplesWithTimesFromItsIn()
        {
            var rec = new Replay();
            foreach (double t in new[] { 9.95, 10.0, 10.05, 11.0, 11.05 }) rec.samples.Add(new ReplaySample { t = t, x = t * 2, f = 1 });
            var take = AttractTake.Of(rec, 10.0, 11.0, "synth", "ski", "goofy", "Neon 90s");
            Assert.That(take.replay.samples.Select(s => s.t), Is.EqualTo(new[] { 0, 0.05, 1 }), "the span's ends kept, times from 0");
            Assert.That(take.replay.samples[1].x, Is.EqualTo(20.1).Within(1e-9), "the pose itself untouched");
            Assert.That(rec.samples[2].t, Is.EqualTo(10.05), "the recording untouched");
            var back = AttractTake.parse(take.ToJson());
            Assert.That((back.pack, back.discipline, back.stance, back.outfit), Is.EqualTo(("synth", "ski", "goofy", "Neon 90s")));
            Assert.That(back.replay.samples.Count, Is.EqualTo(3), "it reads back as a menu take");
        }
    }
}
