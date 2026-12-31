using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>no time trial and no SLOW row on a cross-country, touring or sled trail, and nothing else changed by them</summary>
    public sealed class RiddenRunsTests
    {
        const string Slug = "hill";

        /// <summary>a green run down to the south, from (x, y) at 1000 m plus y/4</summary>
        static RunFeature South(string name, string kind, double x, double y, double length) => new RunFeature
        {
            Name = name, PisteType = kind, Difficulty = "easy", OsmId = SignedId,
            Points = new[] { new[] { x, y, 1000 + y / 4 }, new[] { x, y - length, 1000 + (y - length) / 4 } },
        };

        /// <summary>a way's id whose hash keeps its SLOW sign</summary>
        static readonly string SignedId = Enumerable.Range(0, 1000).Select(i => $"{i}").First(i => Hash.fnv01($"{Slug}:{i}") < 0.25);

        static Features With(params RunFeature[] runs)
        {
            var f = new Features();
            f.Runs.AddRange(runs);
            return f;
        }

        static List<Course> CoursesOf(Features f) => Courses.buildCourses(f, Repo.Contract.Course);

        [TestCase("\"nordic\"", false)]
        [TestCase("\"skitour\"", false)]
        [TestCase("\"sled\"", false)]
        [TestCase("\"snow_park\"", true)]
        [TestCase("\"downhill\"", true)]
        [TestCase("null", true)]
        public void ACourseAndASlowRowNeedARunPeopleSnowboard(string kind, bool ridden)
        {
            var f = Features.Parse("{\"runs\": [{\"name\": \"Long Way\", \"difficulty\": \"easy\", \"osmId\": \"" + SignedId + "\", \"pisteType\": "
                + kind + ", \"points\": [[0, 500, 1125], [0, 0, 1000]]}]}");
            f.Runs.Add(South("Road", null, 5, 5, 20)); // what Long Way merges into, too short for a course
            Assert.That(CoursesOf(f).Select(c => c.id), Is.EqualTo(ridden ? new[] { "long-way" } : new string[0]));
            Assert.That(SlowSignSites.Sites(f, Slug).Select(s => s.name), Is.EqualTo(ridden ? new[] { "Long Way" } : new string[0]));
        }

        [Test]
        public void ATrailsDropDoesNotSetWhatASmallHillsCoursesNeed()
        {
            var small = South("Bunny", null, 0, 200, 200); // 50 m of drop: under a mountain's 60
            Assert.That(CoursesOf(With(small)).Count, Is.EqualTo(1));
            Assert.That(CoursesOf(With(small, South("Traverse", "nordic", 900, 0, 2000))).Select(c => c.name), Is.EqualTo(new[] { "Bunny" }));
        }

        [Test]
        public void ANameOnBothKindsIsTheRiddenPartWithBestsOfItsOwn()
        {
            var trail = South("Wolf", "skitour", 0, 1000, 600);
            trail.Difficulty = "expert";
            var f = With(trail, South("Wolf", null, 0, 400, 400));
            var course = CoursesOf(f).Single();
            Assert.That((course.id, course.length, course.difficulty), Is.EqualTo(("wolf--run", 400.0, "easy")));

            var store = new MemorySaveStore();
            string old = GameJson.Write(new Best { time = 30, date = "2026-12-20T00:00:00.000Z", jumpMode = JumpMode.Real });
            store.setItem($"ghost:{Slug}:wolf:real", old);
            store.setItem($"ghost:{Slug}:wolf", old); // as saved before bests were per jump mode
            Assert.That(new TimeTrial(Slug, new List<Course> { course }, store).loadGhost(course), Is.Null, "a run down the longer line");
            Assert.That(store.getItem($"ghost:{Slug}:wolf:real"), Is.EqualTo(old));
            Assert.That(store.getItem($"ghost:{Slug}:wolf"), Is.EqualTo(old));
        }

        [Test]
        public void ATrailWithAnAreaOnlyLeavesTheCoursesIdAlone()
        {
            var meadow = South("Wolf", "nordic", 0, 1000, 600);
            meadow.Area = true;
            Assert.That(CoursesOf(With(meadow, South("Wolf", null, 0, 400, 400))).Single().id, Is.EqualTo("wolf"));
        }

        [Test]
        public void ATrailIsNoMergeAndDoesNotCarryItsNamesRunOn()
        {
            var run = South("Wolf", null, 0, 500, 500);
            var road = South("Road", null, 5, 5, 20);
            int Signs(params RunFeature[] runs) => SlowSignSites.Sites(With(runs), Slug).Count;
            Assert.That(Signs(run, road), Is.EqualTo(1));
            Assert.That(Signs(run, South("Track", "nordic", 5, 5, 20)), Is.Zero, "nobody rides in from a cross-country track");
            Assert.That(Signs(run, road, South("Wolf", "skitour", 0, 0, 20)), Is.EqualTo(1), "the run ends where the trail goes on");
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("bigsky")]
        public void NoCourseOrSlowRowOfAPackIsOnATrail(string slug)
        {
            var f = PackReader.Load(Repo.PackDir(slug)).Features;
            var courses = CoursesOf(f);
            var sites = SlowSignSites.Sites(f, slug);
            TestContext.Out.WriteLine($"{slug}: {f.Runs.Count(r => !r.Ridden)} trails nobody snowboards, {courses.Count} courses, {sites.Count} SLOW sites");
            var ridden = new HashSet<(string, double, double)>(
                f.Runs.Where(r => r.Ridden).SelectMany(r => r.Points.Select(p => (r.Name, p[0], p[1]))));
            Assert.That(courses, Is.Not.Empty);
            Assert.That(courses.Where(c => c.points.Any(p => !ridden.Contains((c.name, p[0], p[1])))).Select(c => c.name), Is.Empty);
            Assert.That(courses.Select(c => c.id), Is.Unique);
            Assert.That(sites.Where(s => !f.Runs[s.run].Ridden).Select(s => s.name), Is.Empty);
        }
    }
}
