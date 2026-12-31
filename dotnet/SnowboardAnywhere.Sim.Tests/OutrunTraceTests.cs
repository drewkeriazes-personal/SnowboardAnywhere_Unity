using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Tests;
using static SnowboardAnywhere.Sim.Tests.GameplayWorld;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-27's done-when: Outrun with a fixed seed traces like TS. fixtures/sim/outrun-trace.json holds five runs printed from
    /// TS sim/Outrun.ts on scripted riders over GameplayWorld (caught after a stop, a lift ride with the monster on the
    /// cable, an escape to the base, the second monster of an endless run, the out of bounds yeti's startChase): the
    /// phase, clocks, score and every monster's pose every 8th frame and on every event. TS drops its crumbs on a frame
    /// timer; the trace was printed with the port's fixed-step crumb timer patched into TS's Outrun, and the harness steps
    /// the crumbs twice a frame (the rider's 1/120 s steps, none on a lift) as Rider.OnStep does.
    /// </summary>
    public class OutrunTraceTests
    {
        static IEnumerable<string> Runs() => list(fixture("outrun-trace.json")["outrun"]).Cast<Dictionary<string, object>>().Select(s => (string)s["name"]);

        [TestCaseSource(nameof(Runs))]
        public void MatchesTs(string name)
        {
            var sc = list(fixture("outrun-trace.json")["outrun"]).Cast<Dictionary<string, object>>().First(s => (string)s["name"] == name);
            var cfgJ = (Dictionary<string, object>)sc["cfg"];
            var cfg = new OutrunConfig { difficulty = Enum.Parse<OutrunDifficulty>((string)cfgJ["difficulty"]), escape = (string)cfgJ["escape"] == "base" ? Escape.@base : Escape.endless };
            var store = new MemorySaveStore();
            var o = new Outrun(ground, features(), "gameplay", network, store) { seed = (uint)num(sc["seed"]) };
            var rows = list(sc["rows"]);
            int row = 0, ff = 0, compared = 0;
            double dt = 1.0 / 60;
            script(list(sc["legs"]), dt, (int)num(sc["frames"]), (i, r, ride) =>
            {
                if (i == 0) { if (sc.ContainsKey("chase")) o.startChase(cfg, r, num(sc["chase"])); else o.start(cfg, r); }
                if (i == 2400 && name == "lift") o.boost();
                o.clearNews(); // the frame before was read
                if (!ride.riding) { o.step(r); o.step(r); } // the rider's two 1/120 s steps (none on a lift)
                o.update(dt, r, ride.riding ? ride : null);
                var loud = o.events.Where(e => e.kind != OutrunEventKind.footfall).ToList();
                ff += o.events.Count - loud.Count;
                if (i % 8 != 0 && loud.Count == 0) return;
                var w = list(rows[row++]);
                string at = $"{name} frame {i}";
                Assert.That(num(w[0]), Is.EqualTo(i), $"{at}: TS recorded frame {w[0]} here");
                Assert.That(ff, Is.EqualTo((int)num(w[1])), $"{at}: footfalls");
                Assert.That(o.phase.ToString(), Is.EqualTo((string)w[2]), $"{at}: phase");
                near(num(w[3]), r6(o.t), $"{at}: t"); near(num(w[4]), r6(o.time), $"{at}: time"); near(num(w[5]), r6(o.score), $"{at}: score");
                near(num(w[6]), r6(o.adrenaline), $"{at}: adrenaline");
                Assert.That(o.closeCalls, Is.EqualTo((int)num(w[7])), $"{at}: close calls");
                near(num(w[8]), r6(o.descended), $"{at}: descended");
                near(num(w[9]), double.IsInfinity(o.dist) ? -1 : r6(o.dist), $"{at}: dist");
                Assert.That(string.Join(" ", loud.Select(e => e.kind + (e.m != null ? e.m.id.ToString() : ""))), Is.EqualTo((string)w[10]), $"{at}: events");
                var ms = list(w[11]);
                Assert.That(o.monsters.Count, Is.EqualTo(ms.Count), $"{at}: monsters");
                for (int k = 0; k < ms.Count; k++)
                {
                    var q = list(ms[k]); var m = o.monsters[k]; string mk = $"{at} monster {m.id}";
                    Assert.That(m.id, Is.EqualTo((int)num(q[0])), mk);
                    Assert.That(m.mode.ToString(), Is.EqualTo((string)q[1]), $"{mk}: mode");
                    double[] got = { m.x, m.y, m.z, m.heading, m.speed, m.along, m.liftUp, m.phase, m.hop };
                    string[] what = { "x", "y", "z", "heading", "speed", "along", "liftUp", "gait", "hop" };
                    for (int j = 0; j < got.Length; j++) near(num(q[2 + j]), r6(got[j]), $"{mk}: {what[j]}");
                    Assert.That(m.sight ? 1 : 0, Is.EqualTo((int)num(q[11])), $"{mk}: sight");
                }
                compared++;
            });
            Assert.That(row, Is.EqualTo(rows.Count), $"{name}: rows compared");
            // the base, and the best score (the yeti keeps none, so its key holds the caught run's)
            var wantBase = sc["base"] as List<object>;
            if (wantBase == null) Assert.That(o.@base, Is.Null); else { near(num(wantBase[0]), o.@base[0], "base x"); near(num(wantBase[1]), o.@base[1], "base y"); }
            if (sc["best"] == null) Assert.That(o.loadBest(), Is.Null, "no best saved");
            else if (name != "yeti")
            {
                var want = (Dictionary<string, object>)FixtureJson.Parse((string)sc["best"]);
                var got = o.loadBest();
                Assert.That(got.score, Is.EqualTo(num(want["score"])), "best score");
                near(num(want["time"]), got.time, "best time");
            }
            else Assert.That(store.items.Keys.Any(k => k.StartsWith("outrun:")), Is.False, "the yeti keeps no best");
            TestContext.WriteLine($"{name}: {compared} rows, final {o.phase} at {o.time:F2} s, score {o.score:F1}, {o.monsters.Count} monster(s)");
        }
    }
}
