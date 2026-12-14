using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The time trial starts on crossing its course's start line, 15 m down from the start (BUG-246); courses sharing a
    /// start fork, and the line crossed picks the course. Riders are moved by hand, a frame at a time.
    /// </summary>
    public class TrialStartTests
    {
        /// <summary>a straight course from (x0, y0) along (dx, dy), `length` m, on flat ground</summary>
        static Course Line(string id, double x0, double y0, double dx, double dy, double length = 400)
        {
            double l = Geom2D.Length(dx, dy); dx /= l; dy /= l;
            double[] a = { x0, y0, 0 }, b = { x0 + dx * length, y0 + dy * length, 0 };
            return new Course
            {
                id = id, name = id, points = new[] { a, b }, cum = new[] { 0, length }, length = length, drop = 100,
                checkpoints = new[] { length / 2 }, start = a, finish = b, dir = new[] { dx, dy },
            };
        }

        sealed class Run
        {
            public readonly TimeTrial Trial;
            public readonly Rider Rider = new Rider(new PlaneGround(0), null);
            public readonly List<TrialEvent> Events = new List<TrialEvent>();

            public Run(params Course[] courses)
            {
                Trial = new TimeTrial("plane", courses.ToList(), new MemorySaveStore());
                Trial.onEvent = Events.Add;
            }

            public void At(double x, double y, bool ground = true)
            {
                Rider.X = x; Rider.Y = y; Rider.OnGround = ground;
                Trial.update(Rider, 1 / 60.0, false);
            }

            /// <summary>straight from where the rider is to (x, y) in 0.25 m frames</summary>
            public void To(double x, double y)
            {
                double x0 = Rider.X, y0 = Rider.Y; int n = (int)Math.Ceiling(Geom2D.Length(x - x0, y - y0) / 0.25);
                for (int i = 1; i <= n && Trial.state != TrialState.running; i++) At(x0 + (x - x0) * i / n, y0 + (y - y0) * i / n);
            }

            public TrialEventKind[] Kinds => Events.Select(e => e.kind).ToArray();
        }

        [Test]
        public void TheClockStartsAtTheLineNotTheCircle()
        {
            var run = new Run(Line("solo", 0, 0, 0, 1));
            run.At(0, -6);
            Assert.AreEqual(TrialState.armed, run.Trial.state, "armed in the circle");
            run.To(0, 14.9);
            Assert.AreEqual(TrialState.armed, run.Trial.state, "out of the 14 m circle, above the line: not started");
            run.To(0, 15.1);
            Assert.AreEqual(TrialState.running, run.Trial.state, "across the line: started");
            Assert.AreEqual(new[] { TrialEventKind.armed, TrialEventKind.start }, run.Kinds);
            Assert.AreEqual(0, run.Trial.time, "the clock at 0 on the crossing frame");
            Assert.AreEqual(1, run.Trial.Starts.Single().Lines.Count);
            Assert.AreEqual(TrialStarts.LineAt, run.Trial.Starts.Single().Lines[0].Along);
        }

        [Test]
        public void RidingRoundTheGateDisarms()
        {
            var run = new Run(Line("solo", 0, 0, 0, 1));
            run.At(0, -6);
            run.To(12, 5);
            Assert.AreEqual(TrialState.armed, run.Trial.state, "out of the circle but above the line");
            run.To(12, 30);
            Assert.AreEqual(TrialState.idle, run.Trial.state, "past the line 12 m from its middle: no start, disarmed");
            Assert.AreEqual(new[] { TrialEventKind.armed }, run.Kinds, "silently");

            var sideways = new Run(Line("solo", 0, 0, 0, 1));
            sideways.At(0, -6);
            sideways.To(70, 0);
            Assert.AreEqual(TrialState.idle, sideways.Trial.state, "off sideways past the 50 m limit");
        }

        [Test]
        public void JumpingTheLineStartsOnLanding()
        {
            var run = new Run(Line("solo", 0, 0, 0, 1));
            run.At(0, 10);
            run.At(0, 14);
            run.At(0, 18, ground: false);
            run.At(0, 24, ground: false);
            Assert.AreEqual(TrialState.armed, run.Trial.state, "in the air over the line: nothing yet");
            run.At(0, 27);
            Assert.AreEqual(TrialState.running, run.Trial.state, "landed below it: started");
            Assert.AreEqual(0, run.Trial.time);
        }

        [Test]
        public void HeldOrTeleportedFramesNeverCross()
        {
            var held = new Run(Line("solo", 0, 0, 0, 1));
            held.At(0, 10);
            held.Rider.Y = 20;
            held.Trial.Hold(held.Rider); // a replay moved the rider over the line while the trial waited
            held.At(0, 20.5);
            Assert.AreEqual(TrialState.idle, held.Trial.state, "a held move is not a crossing");

            var teleported = new Run(Line("solo", 0, 0, 0, 1), Line("far", 0, -200, 0, 1, 150));
            teleported.At(0, -195);
            Assert.AreEqual("far", teleported.Trial.course.id);
            teleported.At(0, -190);
            teleported.At(0, -120); // 70 m down past far's line in one frame
            Assert.AreEqual(TrialState.idle, teleported.Trial.state, "a 70 m move is a teleport, not a crossing");
        }

        [Test]
        public void CancelThenRearmMeasuresFromTheNewSpot()
        {
            var run = new Run(Line("solo", 0, 0, 0, 1));
            run.At(0, 10);
            run.Rider.Y = 40;
            run.Trial.Hold(run.Rider); // held below the line, then the trial is stopped
            run.Trial.cancel("Moved");
            run.At(0, 10); // armed again here: the crossing is measured from 10, not from 40
            run.At(0, 16);
            Assert.AreEqual(TrialState.running, run.Trial.state);
        }

        [Test]
        public void TwoLinesCrossedAtOnceTheNearerPicks()
        {
            var run = new Run(Line("p", 0, 0, 0, 1), Line("q", 5, 0, 0, 1)); // parallel: both lines at the 120 m cap
            run.At(4, 5);
            run.At(4, 119.9 - 0.2);
            run.At(4, 120.1);
            Assert.AreEqual(TrialState.running, run.Trial.state);
            Assert.AreEqual("q", run.Trial.course.id, "1 m from q's middle, 4 from p's");
        }

        [Test]
        public void FinishesWithin120mShareOneSign()
        {
            var courses = new[] { Line("a", 0, 1000, 0, -1), Line("b", 60, 1000, 0, -1), Line("c", 110, 1000, 0, -1), Line("d", 400, 1000, 0, -1) };
            var finishes = TrialSigns.Layout(courses).Where(p => p.Kind == SignKind.Finish).Select(p => p.Signs.Single()).ToList();
            Assert.AreEqual(new[] { "a,b,c", "d" }, finishes.Select(f => string.Join(",", f.Courses.Select(c => c.id))));
            Assert.AreEqual(170 / 3.0, finishes[0].X, 1e-9, "at their middle");
        }

        static Course Straight => Line("straight", 0, 0, 0, 1);
        static Course Right => Line("right", 0, 0, 1, 1);

        [Test]
        public void ASharedStartForksAndTheLineCrossedPicksTheCourse()
        {
            var starts = TrialStarts.Group(new[] { Straight, Right });
            Assert.AreEqual(1, starts.Count, "one place");
            var lines = starts[0].Lines;
            // 45 degrees apart: a point d along one is d sin 45 from the other, 20 m apart at d = 28.3
            Assert.AreEqual(29, lines[0].Along, "straight's sub-gate");
            Assert.AreEqual(29, lines[1].Along, "right's sub-gate");

            var straight = new Run(Straight, Right);
            straight.At(0, -3);
            Assert.AreEqual(2, straight.Trial.candidates.Count, "both courses are candidates");
            straight.To(0, 20);
            Assert.AreEqual(TrialState.armed, straight.Trial.state, "past 15 m, still above both sub-gates");
            straight.To(0, 32);
            Assert.AreEqual(TrialState.running, straight.Trial.state);
            Assert.AreEqual("straight", straight.Trial.course.id);

            var right = new Run(Straight, Right);
            right.At(0, -3);
            right.To(22, 22);
            Assert.AreEqual(TrialState.running, right.Trial.state);
            Assert.AreEqual("right", right.Trial.course.id);
        }

        [Test]
        public void ArmedNearOneStartTheOtherLaneStillPicks()
        {
            // two starts 20 m apart share a place; arming by the left one, the rider rides the right one's lane
            var a = Line("a", 0, 0, 0, 1); var b = Line("b", 20, 0, 0, 1);
            var run = new Run(a, b);
            run.At(0, -2);
            Assert.AreEqual("a", run.Trial.course.id, "shows the nearest start's course while armed");
            run.To(20, 10);
            run.To(20, 16);
            Assert.AreEqual(TrialState.running, run.Trial.state);
            Assert.AreEqual("b", run.Trial.course.id, "the line crossed picks");
        }

        [Test]
        public void CandidatesAreLeftToRightAsTheRiderFaces()
        {
            var run = new Run(Straight, Right);
            run.Rider.Heading = 0; // facing +y (north): `right` forks to the east, the rider's right
            run.At(0, -3);
            Assert.AreEqual(new[] { "straight", "right" }, run.Trial.candidates.Select(l => l.Course.id));
            run.Rider.Heading = Math.PI; // facing south, uphill
            run.At(0, -2.5);
            Assert.AreEqual(new[] { "right", "straight" }, run.Trial.candidates.Select(l => l.Course.id));
            run.Rider.Speed = 5; run.Rider.Vx = 0; run.Rider.Vy = 5; // moving north overrides the heading
            run.At(0, -2);
            Assert.AreEqual(new[] { "straight", "right" }, run.Trial.candidates.Select(l => l.Course.id));
        }

        [Test]
        public void ALineNeverPassesItsCourse()
        {
            Assert.AreEqual(9, TrialStarts.LineAlong(Line("tiny", 0, 0, 0, 1, 10), new[] { Line("tiny", 0, 0, 0, 1, 10) }), "a 10 m course: 1 m short of its end");
            var parallel = new[] { Line("p", 0, 0, 0, 1), Line("q", 5, 0, 0, 1) };
            Assert.AreEqual(TrialStarts.ForkMax, TrialStarts.LineAlong(parallel[0], parallel), "lanes that never part stop at the cap");
        }

        // ---------------------------------------------------------------- the real resorts

        static readonly PackContract Contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);

        static List<Course> PackCourses(string slug)
        {
            string root = Environment.GetEnvironmentVariable("SBA_PACKS");
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); root == null && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) root = Path.Combine(d.FullName, "packs");
            string f = root == null ? null : Path.Combine(root, slug, "features.json");
            if (f == null || !File.Exists(f)) Assert.Ignore($"no {slug} pack at {f} (or set SBA_PACKS)");
            return Courses.buildCourses(Features.Parse(File.ReadAllText(f)), Contract.Course);
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void SubGatesStandApart(string slug)
        {
            var shared = TrialStarts.Group(PackCourses(slug)).Where(g => g.Shared).ToList();
            Assert.That(shared, Is.Not.Empty, $"{slug} has shared starts");
            foreach (var g in shared)
                foreach (var l in g.Lines)
                {
                    Assert.That(l.Along, Is.LessThan(TrialStarts.ForkMax), $"{l.Course.name} leaves the others before the cap");
                    foreach (var o in g.Lines.Where(o => o != l))
                        Assert.That(Geom2D.Length(l.X - o.X, l.Y - o.Y), Is.GreaterThanOrEqualTo(2 * TrialStarts.HalfWidth - 1e-9),
                            $"{l.Course.name} and {o.Course.name}'s sub-gates");
                }
            TestContext.WriteLine($"{slug}: {shared.Count} shared starts, sub-gates {string.Join(", ", shared.SelectMany(g => g.Lines).Select(l => $"{l.Along:F0}"))} m down");
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void NoTwoSignsOverlap(string slug)
        {
            var courses = PackCourses(slug);
            var signs = TrialSigns.Layout(courses).SelectMany(p => p.Signs).ToList();
            var finishes = signs.Where(s => s.Kind == SignKind.Finish).ToList();
            Assert.AreEqual(courses.Count, finishes.Sum(f => f.Courses.Count), "every course's finish on one sign");
            for (int i = 0; i < finishes.Count; i++)
                for (int j = i + 1; j < finishes.Count; j++)
                    Assert.That(Geom2D.Length(finishes[i].X - finishes[j].X, finishes[i].Y - finishes[j].Y), Is.GreaterThan(30),
                        $"{finishes[i].Courses[0].name} and {finishes[j].Courses[0].name}'s finish signs are separate places");
            int pairs = 0;
            for (int i = 0; i < signs.Count; i++)
                for (int j = i + 1; j < signs.Count; j++, pairs++)
                    Assert.That(signs[i].Gap(signs[j]), Is.GreaterThanOrEqualTo(TrialSigns.MinGap),
                        $"{signs[i].Kind} {string.Join("/", signs[i].Courses.Select(c => c.name))} and {signs[j].Kind} {string.Join("/", signs[j].Courses.Select(c => c.name))}");
            TestContext.WriteLine($"{slug}: {signs.Count} signs ({finishes.Count} finishes for {courses.Count} courses), {pairs} pairs clear");
        }
    }
}
