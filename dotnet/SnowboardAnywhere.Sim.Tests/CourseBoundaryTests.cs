using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Sim.Tests.GameplayWorld;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-27's done-when: course ids match TS. fixtures/sim/courses-boundary.json holds TS buildCourses on the vail and
    /// synth packs (ids, names, lengths, drops, checkpoints, ends), pointAt and nearestOnCourse probes, the boundary rope
    /// Boundary.fromFeatures derives there (every post), crossings round it, and a seeded OutOfBounds walk over it. Needs
    /// the packs (SBA_PACKS, or packs/ above the test directory); skipped without them.
    /// </summary>
    public class CourseBoundaryTests
    {
        static string packDir(string slug)
        {
            string root = Environment.GetEnvironmentVariable("SBA_PACKS");
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); root == null && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) root = Path.Combine(d.FullName, "packs");
            string dir = root == null ? null : Path.Combine(root, slug);
            if (dir == null || !File.Exists(Path.Combine(dir, "features.json"))) Assert.Ignore($"no {slug} pack at {dir} (or set SBA_PACKS)");
            return dir;
        }

        static Dictionary<string, object> want(string slug) => (Dictionary<string, object>)((Dictionary<string, object>)fixture("courses-boundary.json")["packs"])[slug];
        static readonly PackContract Contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);

        /// <summary>the rule comes from the contract: big hills gets minLength and minDrop / small ones half its drop, down to the floor</summary>
        [Test]
        public void ThresholdsFollowTheContract()
        {
            var o = JObject.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, PackContract.RelativePath)));
            o["course"] = JObject.Parse("{\"minLength\": 400.0, \"minDrop\": 80.0, \"minDropFloor\": 30.0}");
            var rule = PackContract.Parse(o.ToString()).Course;
            Assert.That(Courses.courseThresholds(500, rule), Is.EqualTo(new[] { 400.0, 80.0 }));
            Assert.That(Courses.courseThresholds(100, rule), Is.EqualTo(new[] { 250.0, 50.0 }));
            Assert.That(Courses.courseThresholds(20, rule), Is.EqualTo(new[] { 150.0, 30.0 }));
        }

        static Features feats(string slug) => Features.Parse(File.ReadAllText(Path.Combine(packDir(slug), "features.json")));
        static double[] nums(object o) => list(o).Select(num).ToArray();

        [TestCase("vail")]
        [TestCase("synth")]
        public void CoursesMatchTs(string slug)
        {
            var courses = Courses.buildCourses(feats(slug), Contract.Course);
            var w = list(want(slug)["courses"]).Cast<Dictionary<string, object>>().ToList();
            Assert.That(courses.Select(c => c.id), Is.EqualTo(w.Select(c => (string)c["id"])), "course ids, in order");
            for (int i = 0; i < w.Count; i++)
            {
                var c = courses[i]; var e = w[i]; string at = $"{slug} {c.id}";
                Assert.That(c.name, Is.EqualTo((string)e["name"]), at);
                Assert.That(c.difficulty, Is.EqualTo(e["difficulty"] as string), at);
                Assert.That(c.length, Is.EqualTo(num(e["length"])), $"{at}: length");
                Assert.That(c.drop, Is.EqualTo(num(e["drop"])), $"{at}: drop");
                Assert.That(c.points.Length, Is.EqualTo((int)num(e["points"])), $"{at}: points");
                Assert.That(c.checkpoints, Is.EqualTo(nums(e["checkpoints"])), $"{at}: checkpoints");
                Assert.That(c.start, Is.EqualTo(nums(e["start"])), $"{at}: start");
                Assert.That(c.finish, Is.EqualTo(nums(e["finish"])), $"{at}: finish");
                Assert.That(c.dir, Is.EqualTo(nums(e["dir"])), $"{at}: dir");
            }
            foreach (var p in list(want(slug)["probes"]).Select(list))
            {
                var c = courses.First(x => x.id == (string)p[0]);
                var pt = Courses.pointAt(c, num(p[1]));
                var n = Courses.nearestOnCourse(c, pt[0] + 13, pt[1] - 7);
                Assert.That(new[] { pt[0], pt[1], pt[2], n.dist, n.along }, Is.EqualTo(p.Skip(2).Select(num).ToArray()), $"{slug} {c.id} at {p[1]}");
            }
            TestContext.WriteLine($"{slug}: {courses.Count} courses match TS; first {string.Join(", ", courses.Take(5).Select(c => c.id))}");
        }

        [TestCase("vail")]
        [TestCase("synth")]
        public void BoundaryMatchesTs(string slug)
        {
            var meta = PackMeta.Parse(File.ReadAllText(Path.Combine(packDir(slug), "meta.json")));
            var b = Boundary.fromFeatures(feats(slug), meta.Bounds);
            var w = (Dictionary<string, object>)want(slug)["boundary"];
            Assert.That(b.source, Is.EqualTo((string)w["source"]));
            var rings = list(w["rings"]);
            Assert.That(b.rings.Length, Is.EqualTo(rings.Count), "rings");
            for (int i = 0; i < rings.Count; i++)
            {
                Assert.That(b.rings[i], Is.EqualTo(nums(rings[i])), $"ring {i} posts");
                Assert.That(Enumerable.Range(0, b.open[i].Length).Where(k => b.open[i][k] != 0), Is.EqualTo(nums(list(w["open"])[i]).Select(v => (int)v)), $"ring {i} open spans");
            }
            near(num(w["length"]), b.length, "rope length");
            foreach (var s in list(want(slug)["segs"]).Select(list))
                Assert.That(b.crossing(num(s[0]), num(s[1]), num(s[2]), num(s[3])), Is.EqualTo(num(s[4])), $"crossing {string.Join(", ", s.Take(4))}");
            // the seeded dice, walking back and forth over the first span
            var o = (Dictionary<string, object>)want(slug)["oob"];
            var r = b.rings[0];
            double px = r[0], py = r[1], qx = r[2], qy = r[3], ex = qx - px, ey = qy - py;
            double L = DetMath.hypot(ex, ey), nx = ey / L, ny = -ex / L;
            var dice = new OutOfBounds(b, num(o["odds"]), num(o["seed"]));
            var got = new List<string>();
            for (int i = 0; i < 3000; i++)
            {
                double t = i / 30.0, sw = Math.Sin(t * 0.9) * 20;
                var c = dice.update((px + qx) / 2 + nx * sw, (py + qy) / 2 + ny * sw, 1.0 / 30, i % 500 < 480);
                if (c != Crossed.none) got.Add($"{i} {c}");
            }
            Assert.That(got, Is.EqualTo(list(o["steps"]).Select(list).Select(s => $"{s[0]} {s[3]}")), "the dice, frame by frame");
            Assert.That(new[] { dice.crossings, dice.rolls, dice.hits }, Is.EqualTo(new[] { (int)num(o["crossings"]), (int)num(o["rolls"]), (int)num(o["hits"]) }));
            TestContext.WriteLine($"{slug}: {b.rings.Length} rings, {b.posts} posts, {b.length / 1000:F1} km, the same as TS; dice {dice.hits} hits in {dice.rolls} rolls");
        }
    }
}
