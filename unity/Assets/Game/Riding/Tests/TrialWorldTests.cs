using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding.Tests
{
    /// <summary>
    /// The time trial's world against TS: fixtures/trial/trial-vectors.json is printed by tools/trial_vectors.mjs from TS
    /// world/TrialWorld.ts on Vail's Born Free and an analytic ground (the walls, their drawn stretch, the beacons, the
    /// wall colour, and the ghost of a made-up best). Then when TrialWorld shows and hides each part for the trial's
    /// states. Needs packs/vail (SBA_PACKS) for the courses.
    /// </summary>
    public sealed partial class TrialWorldTests
    {
        /// <summary>the props tests' ground (TS gen.mjs), with its exact normal</summary>
        sealed class Analytic : IGround, IPropGround
        {
            public double groundHeight(double x, double y, double z = double.NaN) => Height(x, y);
            public double Height(double x, double y) => 3000 + 0.05 * x - 0.12 * y + 4 * Math.Sin(x / 23) * Math.Cos(y / 31);

            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                double hx = 0.05 + 4.0 / 23 * Math.Cos(x / 23) * Math.Cos(y / 31);
                double hy = -0.12 - 4.0 / 31 * Math.Sin(x / 23) * Math.Sin(y / 31);
                double l = Math.Sqrt(hx * hx + hy * hy + 1);
                o[0] = -hx / l; o[1] = -hy / l; o[2] = 1 / l;
                return o;
            }

            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
            public bool OnMap(double x, double y) => true;
            public double FinestRes(double x, double y) => 1;
            public bool MaskHas(double x, double y) => false;
            public double[] MaskSample(double x, double y, double[] o) => o;
            public bool HasMask => false;
        }

        static Dictionary<string, object> want;
        static List<Course> courses;
        readonly Analytic ground = new Analytic();
        GameObject parent;
        TrialWorld world;

        [OneTimeSetUp]
        public void Load()
        {
            string f = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "trial", "trial-vectors.json"));
            want = (Dictionary<string, object>)Json.Parse(File.ReadAllText(f));
        }

        [SetUp]
        public void Make()
        {
            if (courses == null)
            {
                string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
                if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack in {dir} (set SBA_PACKS)");
                courses = Courses.buildCourses(PackReader.Load(dir).Features, ShippedContract.Value.Course);
            }
            parent = new GameObject("trial test");
            world = new TrialWorld(parent.transform, ground, null);
            world.SetEnabled(true);
        }

        [TearDown]
        public void Clean()
        {
            world?.Destroy();
            world = null;
            if (parent != null) UnityEngine.Object.DestroyImmediate(parent);
        }

        static List<object> L(object o) => (List<object>)o;
        static double D(object o) => (double)o;
        static Course Course(string id) => courses.Find(c => c.id == id);
        Course BornFree => Course((string)want["course"]);
        /// <summary>a TS three.js position (x, y up, z = -north) as Unity's</summary>
        static Vector3 Three(List<object> p, int i = 0) => new Vector3((float)D(p[i]), (float)D(p[i + 1]), -(float)D(p[i + 2]));
        static void Near(Vector3 ts, Vector3 got, float tol, string what) =>
            Assert.That(Vector3.Distance(ts, got), Is.LessThanOrEqualTo(tol), $"{what}: TS {ts:F4}, C# {got:F4}");

        Mesh WallMesh(int k) => world.Route.Walls[k].GetComponent<MeshFilter>().sharedMesh;

        [Test]
        public void WallsMatchTs()
        {
            var c = BornFree;
            world.Route.Show(c, 0, c.checkpoints[0], 0, false);
            var cum = L(want["cum"]);
            Assert.AreEqual(cum.Count, world.Route.WallCum.Length, "wall sections");
            for (int i = 0; i < cum.Count; i++) Assert.That(world.Route.WallCum[i], Is.EqualTo(D(cum[i])).Within(1e-6), $"cum {i}");
            var walls = L(want["walls"]);
            for (int k = 0; k < 2; k++)
            {
                var w = (Dictionary<string, object>)walls[k];
                var mesh = WallMesh(k);
                var pos = L(w["pos"]);
                var v = mesh.vertices;
                Assert.AreEqual(pos.Count / 3, v.Length, $"wall {k} vertices");
                for (int i = 0; i < v.Length; i++) Near(Three(pos, 3 * i), v[i], 2e-3f, $"wall {k} vertex {i}");
                var foot = L(w["footAlpha"]);
                var col = mesh.colors;
                for (int i = 0; i < foot.Count; i++)
                {
                    Assert.That(col[2 * i].a, Is.EqualTo(D(foot[i])).Within(1e-6), $"wall {k} foot alpha {i}");
                    Assert.AreEqual(0, col[2 * i + 1].a, $"wall {k} top alpha {i}");
                }
                // the submesh holds only the drawn stretch; the index buffer is one quad per section, as TS's
                Assert.AreEqual((int)D(w["index"]), (world.Route.WallCum.Length - 1) * 6, $"wall {k} indices");
            }
        }

        [Test]
        public void DrawnStretchMatchesTs()
        {
            var c = BornFree;
            foreach (Dictionary<string, object> r in L(want["ranges"]))
            {
                double along = D(r["along"]);
                world.Route.Show(c, along, c.checkpoints[0], 0, false);
                for (int k = 0; k < 2; k++)
                {
                    var sub = WallMesh(k).GetSubMesh(0);
                    Assert.AreEqual((int)D(r["start"]), sub.indexStart, $"along {along}: wall {k} start");
                    Assert.AreEqual((int)D(r["count"]), sub.indexCount, $"along {along}: wall {k} count");
                }
            }
        }

        [Test]
        public void BeaconsMatchTs()
        {
            var c = BornFree;
            foreach (Dictionary<string, object> b in L(want["beacons"]))
            {
                double next = D(b["next"]);
                world.Route.Show(c, 100, next, 0, false);
                Assert.True(world.Route.FinishBeacon.activeSelf, $"next {next}: finish beacon shown");
                Near(Three(L(b["finish"])), world.Route.FinishBeacon.transform.position, 2e-3f, $"next {next}: finish beacon");
                Assert.AreEqual(b["check"] != null, world.Route.CheckBeacon.activeSelf, $"next {next}: checkpoint beacon shown");
                if (b["check"] != null)
                    Near(Three(L(b["check"])), world.Route.CheckBeacon.transform.position, 2e-3f, $"next {next}: checkpoint beacon");
            }
        }

        [Test]
        public void WallColourMatchesTs()
        {
            foreach (Dictionary<string, object> w in L(want["colors"]))
            {
                var rgb = L(w["rgb"]);
                var got = TrialRoute.WallColor(D(w["time"]), (bool)w["outside"]);
                for (int i = 0; i < 3; i++)
                    Assert.That(got[i], Is.EqualTo(D(rgb[i])).Within(1e-6), $"{w["outside"]} at {w["time"]}: channel {i}");
            }
        }

        /// <summary>a running trial on <paramref name="c"/> (no rider needed for what the world reads)</summary>
        TimeTrial Running(Course c, Best best = null) =>
            new TimeTrial("vail", courses, null) { state = TrialState.running, course = c, best = best };

        static Best FixtureBest()
        {
            var b = (Dictionary<string, object>)want["best"];
            return new Best
            {
                time = D(b["time"]),
                samples = L(b["samples"]).Cast<Dictionary<string, object>>().Select(s => new GhostSample
                {
                    t = D(s["t"]), x = D(s["x"]), y = D(s["y"]), z = D(s["z"]),
                    h = D(s["h"]), lg = D(s["lg"]), e = D(s["e"]), f = (int)D(s["f"]),
                }).ToArray(),
            };
        }

        [Test]
        public void GhostWithinOneCentimetreOfTs()
        {
            var trial = Running(BornFree, FixtureBest());
            foreach (Dictionary<string, object> g in L(want["ghost"]))
            {
                trial.time = D(g["t"]);
                world.Frame(trial, 1 / 60.0);
                Assert.AreEqual((bool)g["visible"], world.Ghost.Visible, $"t {trial.time}: shown");
                Near(Three(L(g["pos"])), world.Ghost.Body.position, 0.01f, $"t {trial.time}: ghost");
            }
        }

        [Test]
        public void GhostTakesTheSampleFlags()
        {
            var best = FixtureBest();
            var trial = Running(BornFree, best);
            var view = world.Ghost.View;
            foreach (var (t, flags) in new[] { (1.0, 1), (2.5, 9), (3.6, 7), (5.5, 17) })
            {
                trial.time = t;
                world.Frame(trial, 1 / 60.0);
                bool sw = (flags & 8) != 0, goofy = (flags & 16) != 0;
                Assert.AreEqual(sw != goofy ? -1 : 1, view.Facing, $"t {t}: drawn turned round for switch or goofy");
                Assert.False(view.Tumble.active, $"t {t}: no ragdoll, a crash is the crash pose");
            }
        }

        /// <summary>armed at the start place of <paramref name="c"/>, with its lines as the candidates</summary>
        static TimeTrial Armed(Course c)
        {
            var trial = new TimeTrial("vail", courses, null) { state = TrialState.armed, course = c };
            trial.candidates.AddRange(trial.Starts.First(g => g.Courses.Contains(c)).Lines);
            return trial;
        }

        static Course Solo => courses.First(c => !new TimeTrial("vail", courses, null).Starts.First(g => g.Courses.Contains(c)).Shared);

        [Test]
        public void ArmedOnOneCourseShowsItsRouteAndLine()
        {
            var c = Solo;
            world.Frame(Armed(c), 1 / 60.0);
            Assert.True(world.Route.Walls[0].gameObject.activeSelf, "walls");
            Assert.True(world.Route.FinishBeacon.activeSelf, "finish beacon");
            Assert.AreSame(c, world.Route.WallCourse);
            Assert.False(world.Ghost.Visible, "no ghost before the run");
            Assert.True(world.Route.Bands.gameObject.activeSelf, "the start line's band");
            Assert.False(world.Route.Lanes.gameObject.activeSelf, "no fork for one course");
            var band = world.Route.Bands.GetComponent<MeshFilter>().sharedMesh.bounds;
            var line = new TimeTrial("vail", courses, null).Starts.First(g => g.Courses.Contains(c)).Lines[0];
            var at = WorldFrame.ToUnity(line.X, line.Y, 0);
            Assert.That(Vector2.Distance(new Vector2(band.center.x, band.center.z), new Vector2(at.x, at.z)), Is.LessThan(0.5f),
                "the band is across the line, 15 m down the course");
        }

        [Test]
        public void ArmedOnSharedStartForksIntoLanes()
        {
            var c = courses.First(o => o.id == "born-free"); // shares its start with Practice Parkway
            var trial = Armed(c);
            Assert.That(trial.candidates.Count, Is.GreaterThan(1), "a shared start");
            world.Frame(trial, 1 / 60.0);
            Assert.False(world.Route.Walls[0].gameObject.activeSelf, "no 50 m walls until a course is picked");
            Assert.False(world.Route.FinishBeacon.activeSelf, "no finish beacon either");
            Assert.True(world.Route.Lanes.gameObject.activeSelf, "the lanes");
            Assert.True(world.Route.Bands.gameObject.activeSelf, "a band per sub-gate");
            var lanes = world.Route.Lanes.GetComponent<MeshFilter>().sharedMesh;
            var alpha = lanes.colors.Where((_, i) => i % 2 == 0).Select(k => k.a).ToList();
            Assert.That(alpha.Count(a => a == 0), Is.GreaterThan(0), "where the lanes overlap their walls fade out");
            Assert.That(alpha.Count(a => a > 0), Is.GreaterThan(0), "and stand where they part");

            trial.cancel("off");
            world.Frame(trial, 1 / 60.0);
            Assert.False(world.Route.Lanes.gameObject.activeSelf || world.Route.Bands.gameObject.activeSelf, "gone with the arming");
        }

        [Test]
        public void IdleHidesEverything()
        {
            var trial = Running(BornFree, FixtureBest());
            trial.time = 1;
            world.Frame(trial, 1 / 60.0);
            Assert.True(world.Route.Walls[1].gameObject.activeSelf && world.Ghost.Visible, "running: walls and ghost");
            trial.cancel("Off course");
            world.Frame(trial, 1 / 60.0);
            Assert.False(world.Route.Walls[0].gameObject.activeSelf || world.Route.Walls[1].gameObject.activeSelf, "walls");
            Assert.False(world.Route.FinishBeacon.activeSelf || world.Route.CheckBeacon.activeSelf, "beacons");
            Assert.False(world.Ghost.Visible, "ghost");
        }

        [Test]
        public void NewCourseRebuildsWalls()
        {
            var other = courses.First(o => o != BornFree);
            world.Frame(Running(BornFree), 1 / 60.0);
            Assert.AreSame(BornFree, world.Route.WallCourse);
            world.Frame(Running(other), 1 / 60.0);
            Assert.AreSame(other, world.Route.WallCourse);
            Assert.AreEqual(Math.Max(2, (int)Math.Ceiling(other.length / 5) + 1), world.Route.WallCum.Length, "the new course's sections");
        }

        [Test]
        public void OffCourseTurnsTheWallsRed()
        {
            var c = BornFree;
            var trial = Running(c);
            var p = c.start;
            var r = new Sim.Rider(ground, null) { X = p[0] + 200, Y = p[1], Z = ground.Height(p[0] + 200, p[1]) };
            trial.update(r, 0.1, false);
            Assert.That(trial.outside, Is.GreaterThan(0), "outside the 50 m limit");
            world.Frame(trial, 1 / 60.0);
            Assert.AreEqual(1, world.Route.WallMaterial.GetVector("_Color").x, 1e-6, "red");
            r.X = p[0]; r.Y = p[1];
            trial.update(r, 0.1, false);
            world.Frame(trial, 1 / 60.0);
            Assert.AreEqual(0.75, world.Route.WallMaterial.GetVector("_Color").x, 1e-6, "back to the tint");
        }

        [Test]
        public void DisabledDropsGatesRouteAndGhost()
        {
            var gates = new TrialGates(courses, ground);
            var w = new TrialWorld(parent.transform, ground, gates);
            try
            {
                w.SetEnabled(true);
                Assert.True(gates.Enabled, "gates on with the trial");
                var trial = Running(BornFree, FixtureBest());
                trial.time = 1;
                w.Frame(trial, 1 / 60.0);
                Assert.True(w.Route.Walls[0].gameObject.activeSelf && w.Ghost.Visible);
                w.SetEnabled(false);
                Assert.False(gates.Enabled, "gates off");
                Assert.False(w.Route.Walls[0].gameObject.activeSelf || w.Route.FinishBeacon.activeSelf, "route gone");
                Assert.False(w.Ghost.Visible, "ghost gone");
                w.Frame(trial, 1 / 60.0);
                Assert.False(w.Route.Walls[0].gameObject.activeSelf || w.Ghost.Visible, "a frame while off draws nothing");
            }
            finally
            {
                w.Destroy();
                UnityEngine.Object.DestroyImmediate(gates.root);
            }
        }
    }
}
