using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Ride.Tests
{
    /// <summary>
    /// U-29 done-when: the synth ride through the Unity driver matches a recorded input trace. Each FEAT-398 synth trace
    /// (fixtures/traces/*-synth.json, TS game/tools/trace_record.mjs) is ridden by RideDriver.Tick with the trace's own
    /// per-frame dt and Input, from the recorder's start (reset, then the start speed along the snow), with the pack
    /// streamed and the trees fed into the collider by the driver itself. After every frame the step count and the
    /// position are compared with the TS state after that frame's last step. Needs packs/synth (SBA_PACKS).
    /// </summary>
    public sealed class TraceRideTests
    {
        static PackStream stream;

        [OneTimeSetUp]
        public void OpenPack()
        {
            string dir = PackStream.DefaultPacksDir();
            if (!File.Exists(Path.Combine(dir, "synth", "meta.json"))) Assert.Ignore($"no synth pack in {dir} (set SBA_PACKS)");
            stream = PackStream.Open("synth");
        }

        static Dictionary<string, object> Trace(string name) =>
            (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "traces", name + ".json"))));

        static Sim.Input ToInput(Dictionary<string, object> o) => new Sim.Input
        {
            steer = (double)o["steer"], tuck = (bool)o["tuck"], brake = (bool)o["brake"], jumpHeld = (bool)o["jumpHeld"],
            jumpReleased = (bool)o["jumpReleased"], grab = (bool)o["grab"], squat = (bool)o["squat"], skate = (bool)o["skate"],
            lean = (double)o["lean"], balance = (double)o["balance"],
        };

        [TestCase("carve-synth")]
        [TestCase("brake-synth")]
        [TestCase("jump-synth")]
        [TestCase("crash-synth")]
        [TestCase("moguls-synth", Ignore = "the mogul field and the surface mask are U-22's (DemGround has neither)")]
        public void DriverRideMatchesTrace(string name)
        {
            var trace = Trace(name);
            Assert.That(((Dictionary<string, object>)trace["ground"])["build"], Is.EqualTo(stream.Reader.Meta.Build), "the trace was recorded on this synth build");
            var fields = (List<object>)trace["fields"];
            int ix = fields.IndexOf("x"), iy = fields.IndexOf("y"), iz = fields.IndexOf("z"), ig = fields.IndexOf("surface.groomed");
            var frames = (List<object>)trace["frames"];
            var st = (Dictionary<string, object>)trace["start"];
            double h = (double)st["heading"], v = (double)st["v"];
            // TS sets the surface from the mask on every step; DemGround has no mask yet (U-22), so the driver is given the
            // groomed flag the mask gave at the start, as a run start gives it (RunStart.groomed)
            bool groomed = (double)((List<object>)((List<object>)((Dictionary<string, object>)frames[0])["steps"])[0])[ig] > 0;

            var go = new GameObject("TraceRide");
            try
            {
                var driver = go.AddComponent<RideDriver>();
                driver.Open(stream);
                driver.Place((double)st["x"], (double)st["y"], h, groomed);
                var r = driver.session.sim;
                var n = driver.session.ground.groundNormal(r.x, r.y, new double[] { 0, 0, 1 });
                r.vx = Math.Sin(h) * v; r.vy = Math.Cos(h) * v; r.vz = -(n[0] * r.vx + n[1] * r.vy) / n[2]; // along the snow

                double worst = 0; int worstAt = -1, f = 0;
                bool hit = false;
                foreach (Dictionary<string, object> frame in frames)
                {
                    var steps = (List<object>)frame["steps"];
                    int before = r.steps;
                    driver.Tick((double)frame["dt"], ToInput((Dictionary<string, object>)frame["input"]));
                    Assert.That(r.steps - before, Is.EqualTo(steps.Count), $"steps in frame {f}");
                    var want = (List<object>)steps[steps.Count - 1];
                    double dx = r.x - (double)want[ix], dy = r.y - (double)want[iy], dz = r.z - (double)want[iz];
                    double e = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (e > worst) { worst = e; worstAt = f; }
                    hit |= r.lastHit == "wall";
                    f++;
                }
                Debug.Log($"TraceRideTests {name}: {f} frames, {r.steps} steps, {driver.session.trees.CellCount} tree cells ({driver.session.colliders.collider.cylinderCount} trunks), " +
                          $"worst position error {worst:E2} m{(worstAt >= 0 ? $" at frame {worstAt}" : "")}, hit a tree {hit}");
                Assert.That(worst, Is.LessThan(1e-9), $"worst position error at frame {worstAt}");
                if (name == "crash-synth") Assert.That(hit, Is.True, "the crash trace rides into a tree the driver streamed in");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        /// <summary>BUG-082 through the feed: leaving drops a cell's own trunks, coming back adds the same ones once</summary>
        [Test]
        public void TreeCellsStreamInAndOut()
        {
            var feed = new ColliderFeed();
            feed.Cylinder("post", 0, 0, 0.3, 0, 2);
            var trees = new TreeColliders(stream.Reader, feed) { Reach = 200 };
            trees.Stream(0, 0);
            int cells = trees.CellCount, count = feed.collider.cylinderCount;
            Assert.That(cells, Is.GreaterThan(0));
            trees.Stream(1e5, 1e5);
            Assert.That(trees.CellCount, Is.EqualTo(0));
            Assert.That(feed.collider.cylinderCount, Is.EqualTo(1), "only the post stays");
            trees.Stream(0, 0);
            Assert.That(feed.collider.cylinderCount, Is.EqualTo(count), "the same trunks, once");
            feed.Drop("post");
            Assert.That(feed.collider.cylinderCount, Is.EqualTo(count - 1));
        }
    }
}
