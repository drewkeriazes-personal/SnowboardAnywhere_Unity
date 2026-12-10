using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.GameplayWorld;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// RunStats, Replay and the time trial's state machine against TS (fixtures/sim/modes-trace.json), on scripted riders
    /// over GameplayWorld. The trial's ghost samples are left out: the port fixes BUG-187 (TimeTrialSampleTests). The
    /// replay is fed TS's frame timer here so everything after the sampling is checked on TS's samples; the port's own
    /// timer is the fixed step (FixedStepSamplingTests).
    /// </summary>
    public class ModesTraceTests
    {
        static Dictionary<string, object> fx(string k) => (Dictionary<string, object>)fixture("modes-trace.json")[k];
        static Dictionary<string, object> obj(object o) => (Dictionary<string, object>)o;

        [Test]
        public void RunStatsMatchesTs()
        {
            var w = fx("runStats");
            var f = new Features();
            foreach (var run in list(w["runs"]).Select(obj))
                f.Runs.Add(new RunFeature { Name = (string)run["name"], Points = list(run["points"]).Select(p => list(p).Select(num).ToArray()).ToArray() });
            var store = new MemorySaveStore();
            var rs = new RunStats(f, store);
            var ends = new List<RunSummary>();
            rs.onRunEnd = ends.Add;
            var cur = list(w["cur"]);
            int row = 0; double dt = 1.0 / 60;
            script(list(w["legs"]), dt, 60 * 150, (i, r, ride) =>
            {
                r.AirTime = r.OnGround ? 0 : r.AirTime + dt; r.LateralG = ((i % 50) - 25) / 10.0;
                rs.update(dt, r, ride.riding);
                if (i % 30 != 0) return;
                var c = list(cur[row++]); string at = $"frame {i}";
                Assert.That(rs.current, Is.EqualTo((string)c[1]), $"{at}: current");
                Assert.That(rs.active ? 1 : 0, Is.EqualTo((int)num(c[2])), $"{at}: active");
                near(num(c[3]), r6(rs.time), $"{at}: time"); near(num(c[4]), r6(rs.vertical), $"{at}: vertical"); near(num(c[5]), r6(rs.distance), $"{at}: distance");
                Assert.That(rs.placeAt(r.X + 30, r.Y), Is.EqualTo((string)c[6]), $"{at}: placeAt");
            });
            var we = list(w["ends"]).Select(obj).ToList();
            Assert.That(ends.Count, Is.EqualTo(we.Count), "runs ended");
            for (int k = 0; k < we.Count; k++)
            {
                var e = we[k]; var s = ends[k];
                Assert.That(s.names, Is.EqualTo(list(e["names"]).Cast<string>()), "names");
                double[] got = { s.time, s.topSpeed, s.distance, s.vertical, s.maxAir, s.maxDrop, s.maxG };
                string[] keys = { "time", "topSpeed", "distance", "vertical", "maxAir", "maxDrop", "maxG" };
                for (int j = 0; j < keys.Length; j++) near(num(e[keys[j]]), got[j], keys[j]);
                Assert.That(s.line.SelectMany(p => p), Is.EqualTo(list(e["line"]).SelectMany(p => list(p).Select(num))), "the line");
                Assert.That(new[] { s.pbTime, s.pbSpeed }, Is.EqualTo(new[] { (bool)e["pbTime"], (bool)e["pbSpeed"] }), "pbs");
                Assert.That(new[] { s.day.runs, s.day.lifts }, Is.EqualTo(new[] { (int)num(obj(e["day"])["runs"]), (int)num(obj(e["day"])["lifts"]) }), "day");
            }
            // what the store holds, as TS's localStorage does (the date aside)
            var day = obj(Json.Parse(store.getItem("session-day"))); var wd = obj(w["day"]);
            Assert.That(new[] { num(day["vertical"]), num(day["runs"]), num(day["lifts"]) }, Is.EqualTo(new[] { num(wd["vertical"]), num(wd["runs"]), num(wd["lifts"]) }), "session-day");
            Assert.That(Json.Parse(store.getItem("run-pbs")), Is.EqualTo(w["pbs"]), "run-pbs");
            TestContext.WriteLine($"{ends.Count} run(s) ended: {string.Join(" -> ", ends[0].names)}, {ends[0].vertical:F1} m down; store {store.getItem("run-pbs")}");
        }

        static void frame(Rider r, int i)
        {
            r.X = i * 0.37; r.Y = i * 0.91; r.Z = -i * 0.2; r.Vx = (i % 17) - 8; r.Vy = 12 + (i % 5); r.Vz = (i % 3) - 1;
            r.Heading = (i % 400) * 0.01 - 2; r.BoardYaw = r.Heading + (i % 7) * 0.1; r.OnGround = i % 90 < 70; r.LateralG = (i % 11) * 0.2;
            r.EdgeAngle = ((i % 13) - 6) / 10.0; r.Lean = (i % 9) * 0.05; r.Flip = i % 90 >= 70 ? (i % 90 - 70) * 0.3 : 0; r.Squat = (i % 4) * 0.25; r.JumpCharge = (i % 6) / 6.0;
            r.Crashed = i % 500 > 480 ? 1 : 0; r.IsOnFoot = i % 1000 > 950; r.Switch = i % 300 > 150; r.Goofy = i % 2000 > 1000; r.HardCarve = (i % 8) / 8.0; r.CrashFall = (i % 3) - 1; r.CrashSide = (i % 5) - 2;
        }

        [Test]
        public void ReplayMatchesTs()
        {
            var w = fx("replay");
            var rp = new Replay(); var r = new Rider(ground, null);
            r.Reset(0, 0, 0);
            double[] dts = { 1.0 / 60, 1.0 / 144, 1.0 / 30 };
            // TS Replay.record: a sample on the first frame at or after 0.05 s, then the timer zeroed
            double acc = 0.05;
            for (int i = 0; i < 3000; i++)
            {
                frame(r, i);
                double dt = dts[i % 3];
                rp.t += dt; acc += dt;
                if (acc < 0.05) continue;
                acc = 0;
                rp.samples.Add(ReplaySample.of(r, i % 40 < 20, rp.t));
            }
            var at = list(w["at"]); var gg = list(w["gg"]);
            for (int k = 0; k < 200; k++)
            {
                double t = rp.start + (rp.end - rp.start) * k / 199;
                var s = rp.at(t);
                double[] got = { t, s.x, s.y, s.z, s.h, s.hd, s.lg, s.e, s.vx, s.vy, s.vz, s.ln, s.fl, s.sq, s.jc, s.hc, s.cf, s.cs, s.f, s.on };
                var want = list(at[k]);
                for (int j = 0; j < got.Length; j++) near(num(want[j]), got[j], $"at({t}) field {j}");
                Assert.That(rp.goodGround(t)?.t ?? -1, Is.EqualTo(num(gg[k])), $"goodGround({t})");
            }
            rp.truncate(rp.start + 20);
            Assert.That(rp.samples.Count, Is.EqualTo((int)num(w["samples"])), "samples kept by truncate");
            Assert.That(rp.t, Is.EqualTo(num(w["t"])), "t");
            Assert.That(new[] { rp.start, rp.end }, Is.EqualTo(new[] { num(w["start"]), num(w["end"]) }));
            frame(r, 77); var before = new[] { r.X, r.Vx, r.Heading, r.BoardYaw, r.Switch ? 1 : 0 };
            rp.overlay(r, rp.at(rp.start + 3), ground);
            double[] shown = { r.X, r.Y, r.Z, r.Vx, r.Heading, r.BoardYaw, r.OnGround ? 1 : 0, r.Switch ? 1 : 0, r.Goofy ? 1 : 0, r.Crashed, r.Speed, r.Normal[0], r.Normal[1], r.Normal[2] };
            var ws = list(w["shown"]);
            for (int j = 0; j < shown.Length; j++) near(num(ws[j]), shown[j], $"overlay field {j}");
            rp.restore(r);
            Assert.That(new[] { r.X, r.Vx, r.Heading, r.BoardYaw, r.Switch ? 1 : 0 }, Is.EqualTo(list(w["after"]).Select(num)), "restored");
            Assert.That(before, Is.EqualTo(list(w["before"]).Select(num)));
        }

        [Test]
        public void TimeTrialStatesMatchTs()
        {
            var w = fx("trial");
            var cj = obj(w["course"]);
            double[] pt(object o) => list(o).Select(num).ToArray();
            var course = new Course
            {
                id = (string)cj["id"], name = (string)cj["name"], difficulty = (string)cj["difficulty"], points = list(cj["points"]).Select(pt).ToArray(), cum = pt(cj["cum"]),
                length = num(cj["length"]), drop = num(cj["drop"]), checkpoints = pt(cj["checkpoints"]), start = pt(cj["start"]), finish = pt(cj["finish"]), dir = pt(cj["dir"]),
            };
            var store = new MemorySaveStore();
            var tt = new TimeTrial("gameplay", new List<Course> { course }, store);
            var events = new List<object[]>();
            tt.onEvent = e => events.Add(new object[]
            {
                e.kind.ToString(), e.kind == TrialEventKind.split || e.kind == TrialEventKind.finish ? e.time : (double?)null,
                e.kind == TrialEventKind.split ? e.index : (int?)null, e.delta, e.kind == TrialEventKind.finish ? e.isBest : (bool?)null, e.reason,
                e.best != null ? Math.Round(e.best.time, 9) : (double?)null,
            });
            double dt = 1.0 / 60;
            foreach (var run in list(w["runs"]).Select(obj))
            {
                events.Clear();
                tt.cancel("next");
                var along = list(run["along"]); int row = 0;
                script(list(run["legs"]), dt, 60 * 60, (i, r, ride) =>
                {
                    tt.update(r, dt, true);
                    if (i % 20 != 0) return;
                    var a = list(along[row++]); string at = $"frame {i}";
                    Assert.That(tt.state.ToString(), Is.EqualTo((string)a[1]), $"{at}: state");
                    near(num(a[2]), r6(tt.along), $"{at}: along"); near(num(a[3]), r6(tt.time), $"{at}: time"); near(num(a[4]), r6(tt.outside), $"{at}: outside");
                });
                var we = list(run["events"]).Select(list).ToList();
                Assert.That(events.Count, Is.EqualTo(we.Count), "events");
                for (int k = 0; k < we.Count; k++)
                {
                    Assert.That(events[k][0], Is.EqualTo(we[k][0]), $"event {k}");
                    for (int j = 1; j < 7; j++)
                    {
                        var want = we[k][j]; var got = events[k][j];
                        if (want == null) Assert.That(got, Is.Null, $"event {k} ({we[k][0]}) field {j}");
                        else if (want is string s) Assert.That(got, Is.EqualTo(s), $"event {k} field {j}");
                        else near(num(want), got is bool b ? (b ? 1 : 0) : Convert.ToDouble(got), $"event {k} ({we[k][0]}) field {j}");
                    }
                }
            }
            var best = tt.loadBest(course); var wb = obj(w["best"]);
            near(num(wb["time"]), best.time, "best time");
            Assert.That(best.splits, Is.EqualTo(list(wb["splits"]).Select(num)), "best splits");
            Assert.That(WireText.Of(best.jumpMode.Value), Is.EqualTo((string)wb["jumpMode"]));
        }
    }
}
