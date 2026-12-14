using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Ride.Tests
{
    /// <summary>
    /// U-29 done-when: the synth ride through the Unity driver matches a recorded input trace. Each FEAT-398 synth trace
    /// (fixtures/traces/*-synth.json, TS game/tools/trace_record.mjs, and moguls-synth-preset from the C# sim) is ridden by RideDriver.Tick with the trace's own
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
            Steer = (double)o["steer"], Tuck = (bool)o["tuck"], Brake = (bool)o["brake"], JumpHeld = (bool)o["jumpHeld"],
            JumpReleased = (bool)o["jumpReleased"], Grab = (bool)o["grab"], Squat = (bool)o["squat"], Skate = (bool)o["skate"],
            Lean = (double)o["lean"], Balance = (double)o["balance"],
        };

        [TestCase("carve-synth")]
        [TestCase("brake-synth")]
        [TestCase("jump-synth")]
        [TestCase("crash-synth")]
        [TestCase("moguls-synth")]
        [TestCase("moguls-synth-preset")]
        public void DriverRideMatchesTrace(string name)
        {
            var trace = Trace(name);
            // a TS trace rides TS's field; a *-preset one the C# shape it was recorded on (dotnet TraceRecordTests)
            Moguls.Shape = trace.TryGetValue("mogulShape", out var shape) ? MogulShape.Parse((string)shape) : MogulShape.Ported;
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
                var r = driver.Session.Rider;
                var n = driver.Session.Ground.groundNormal(r.X, r.Y, new double[] { 0, 0, 1 });
                r.Vx = Math.Sin(h) * v; r.Vy = Math.Cos(h) * v; r.Vz = -(n[0] * r.Vx + n[1] * r.Vy) / n[2]; // along the snow

                double worst = 0; int worstAt = -1, f = 0;
                bool hit = false;
                foreach (Dictionary<string, object> frame in frames)
                {
                    var steps = (List<object>)frame["steps"];
                    int before = r.Steps;
                    driver.Tick((double)frame["dt"], ToInput((Dictionary<string, object>)frame["input"]));
                    Assert.That(r.Steps - before, Is.EqualTo(steps.Count), $"steps in frame {f}");
                    var want = (List<object>)steps[steps.Count - 1];
                    double dx = r.X - (double)want[ix], dy = r.Y - (double)want[iy], dz = r.Z - (double)want[iz];
                    double e = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (e > worst) { worst = e; worstAt = f; }
                    hit |= r.LastHit == "wall";
                    f++;
                }
                Debug.Log($"TraceRideTests {name}: {f} frames, {r.Steps} steps, {driver.Session.Trees.CellCount} tree cells ({driver.Session.Colliders.Collider.cylinderCount} trunks), " +
                          $"worst position error {worst:E2} m{(worstAt >= 0 ? $" at frame {worstAt}" : "")}, hit a tree {hit}");
                Assert.That(worst, Is.LessThan(1e-9), $"worst position error at frame {worstAt}");
                if (name == "crash-synth") Assert.That(hit, Is.True, "the crash trace rides into a tree the driver streamed in");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                Moguls.Shape = MogulShape.Default;
            }
        }

        sealed class NoPuffs : IPuffSink
        {
            public int N;
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) => N++;
            public void Commit() { }
        }

        /// <summary>
        /// U-47 end to end: crash-synth rides into a tree; the driver as the trees' ITreeSnowRide hands that frame's "wall" and
        /// its speed to TreeBrush, which finds the trunk among the generator's cells (TreeCrowns) and shakes the whole tree:
        /// snow comes off it over the next frames and the tree goes to the shader bare all round
        /// </summary>
        [Test]
        public void CrashShakesTheTree()
        {
            var trace = Trace("crash-synth");
            var frames = (List<object>)trace["frames"];
            var st = (Dictionary<string, object>)trace["start"];
            double h = (double)st["heading"], v = (double)st["v"];
            var go = new GameObject("TreeSnowRide");
            try
            {
                var driver = go.AddComponent<RideDriver>();
                driver.Open(stream);
                driver.Place((double)st["x"], (double)st["y"], h, true);
                var r = driver.Session.Rider;
                var n = driver.Session.Ground.groundNormal(r.X, r.Y, new double[] { 0, 0, 1 });
                r.Vx = Math.Sin(h) * v; r.Vy = Math.Cos(h) * v; r.Vz = -(n[0] * r.Vx + n[1] * r.Vy) / n[2];
                var gen = new TreeGenerator(stream.Reader, ShippedContract.Value, treeLines: false);
                var inst = stream.Reader.Meta.Instances;
                var cells = new Dictionary<(int, int), TreeCell>();
                var puffs = new NoPuffs();
                var brush = new TreeBrush(new TreeCrowns(cells, inst), puffs, new TreeSnowDay { Load = 1 }, new System.Random(1).NextDouble);
                ITreeSnowRide ride = driver;
                double hitSpeed = 0, thump = 0, all = 0;
                foreach (Dictionary<string, object> frame in frames)
                {
                    driver.Tick((double)frame["dt"], ToInput((Dictionary<string, object>)frame["input"]));
                    int cx = (int)Math.Floor((r.X - inst.MinX) / inst.CellSize), cy = (int)Math.Floor((r.Y - inst.MinY) / inst.CellSize);
                    for (int j = cy - 1; j <= cy + 1; j++)
                        for (int i = cx - 1; i <= cx + 1; i++)
                            if (!cells.ContainsKey((i, j)) && i >= 0 && j >= 0 && i < inst.CellsX && j < inst.CellsY) cells[(i, j)] = gen.Build(i, j, 0, trim: false);
                    var b = ride.Brush;
                    if (b.LastHit == "wall") hitSpeed = Math.Max(hitSpeed, b.HitSpeed);
                    thump = Math.Max(thump, brush.Update(b, (double)frame["dt"], ride.Brushing));
                    for (int k = 0; k < brush.ShownCount; k++) all = Math.Max(all, brush.Shown[k].All);
                }
                Debug.Log($"TraceRideTests crash-synth snow: hit at {hitSpeed:F2} m/s, thump {thump:F2}, {puffs.N} particles, shaken all round {all:F2}");
                Assert.That(hitSpeed, Is.GreaterThan(2.5), "the crash is a slam (TS SLAM_FROM)");
                Assert.That(thump, Is.GreaterThan(0.4), "the slam thumps");
                Assert.That(puffs.N, Is.GreaterThan(100), "snow comes off the tree");
                Assert.That(all, Is.GreaterThan(0), "the tree is drawn bare all round");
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
            int cells = trees.CellCount, count = feed.Collider.cylinderCount;
            Assert.That(cells, Is.GreaterThan(0));
            trees.Stream(1e5, 1e5);
            Assert.That(trees.CellCount, Is.EqualTo(0));
            Assert.That(feed.Collider.cylinderCount, Is.EqualTo(1), "only the post stays");
            trees.Stream(0, 0);
            Assert.That(feed.Collider.cylinderCount, Is.EqualTo(count), "the same trunks, once");
            feed.Drop("post");
            Assert.That(feed.Collider.cylinderCount, Is.EqualTo(count - 1));
        }
    }
}
