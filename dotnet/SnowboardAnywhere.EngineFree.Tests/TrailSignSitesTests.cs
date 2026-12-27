using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>which trail signs a resort gets, from made runs and from whole packs</summary>
    public sealed class TrailSignSitesTests
    {
        static RunFeature Run(string name, string difficulty, params double[][] points) =>
            new RunFeature { Name = name, Difficulty = difficulty, Points = points };

        static double[] P(double x, double y, double z) => new[] { x, y, z };

        static Features With(params RunFeature[] runs)
        {
            var f = new Features();
            f.Runs.AddRange(runs);
            return f;
        }

        /// <summary>a run straight down to the south from (0, 0)</summary>
        static RunFeature South(string name = "South", double long_ = 600) =>
            Run(name, "intermediate", P(0, 0, 500), P(0, -long_, 500 - 0.3 * long_));

        static List<TrailSignSite> Splits(Features f) => TrailSignSites.Of(f).Where(s => s.Reason == TrailSignReason.Split).ToList();

        [Test]
        public void ARunThatStartsOffAnotherIsASplitWithTheSignAboveIt()
        {
            var sites = Splits(With(South(), Run("East", "easy", P(0, -300, 410), P(200, -330, 380))));
            Assert.That(sites.Count, Is.EqualTo(1));
            var s = sites[0];
            Assert.That(s.X, Is.Zero.Within(1e-6));
            Assert.That(s.Y, Is.EqualTo(-300 + TrailSignSites.Ahead).Within(10), "above the split");
            Assert.That(s.Side, Is.EqualTo(1), "East leaves to his left, so the sign is on his right");
            Assert.That(s.Panels.Select(p => (p.Name, p.Symbol)),
                Is.EqualTo(new[] { ("East", TrailSymbol.Circle), ("South", TrailSymbol.Square) }), "the left arrow first");
            Assert.That(s.Panels.Select(p => TrailSignSites.Arrow(p.Leaves, s.Stations[0].Heading)), Is.EqualTo(new[] { 6, 0 }));
            Assert.That(s.Stations.Skip(1).Select(t => t.Y), Is.Ordered.And.All.GreaterThan(s.Y), "then further up the hill");
        }

        [Test]
        public void RunsThatOnlyCrossOrMergeAreNoSplit()
        {
            Assert.That(Splits(With(South(), Run("Across", "easy", P(-200, -290, 420), P(200, -310, 400)))), Is.Empty, "a crossing");
            Assert.That(Splits(With(South(), Run("In", "easy", P(-200, -200, 460), P(0, -300, 410)))), Is.Empty, "a merge");
            Assert.That(Splits(With(South("South", 320), Run("Over", "easy", P(0, -10, 497), P(0, -320, 400), P(0, -600, 300)))), Is.Empty,
                "one ends in the other");
        }

        [Test]
        public void RunsThatRanTogetherSplitWhereTheyPart()
        {
            var sites = Splits(With(South(), Run("Joins", "easy", P(-200, -100, 480), P(5, -200, 440), P(5, -400, 380),
                P(200, -420, 360))));
            Assert.That(sites.Count, Is.EqualTo(1));
            Assert.That(sites[0].Y, Is.EqualTo(-400 + TrailSignSites.Ahead).Within(10));
        }

        [Test]
        public void ARunDrawnInPiecesUphillOrWithAHoleHasOneTop()
        {
            var upper = Run("Long", "easy", P(0, 0, 500), P(0, -100, 480));
            var middle = Run("Long", "intermediate", P(0, -200, 450), P(0, -101, 479));
            var past = Run("Long", "intermediate", P(0, -380, 420), P(0, -480, 400));
            var sites = TrailSignSites.Of(With(past, middle, upper));
            Assert.That(sites.Select(s => s.Id), Is.EqualTo(new[] { "top Long" }));
            Assert.That(sites[0].Y, Is.EqualTo(-10).Within(1e-6));
            Assert.That(sites[0].Panels[0].Symbol, Is.EqualTo(TrailSymbol.Circle), "the piece it starts on");
        }

        [Test]
        public void RunsWithNoNameNoAreaNoFallAndNoNumbersHaveNoSign()
        {
            var area = South("Bowl");
            area.Area = true;
            Assert.That(TrailSignSites.Of(With(Run(null, "easy", P(0, 0, 9), P(0, -90, 0)), Run(" ", "easy", P(0, 0, 9), P(0, -90, 0)),
                area,
                Run("Dot", "easy", P(0, 0, 9)), Run("Flat", "easy", P(0, 0, 100), P(0, -500, 99)),
                Run("Bad", "easy", P(0, 0, 100), P(double.NaN, -500, 9)),
                    Run("NoHeight", "easy", new[] { 0.0, 0 }, new[] { 0.0, -90 }))), Is.Empty);
            Assert.That(TrailSignSites.Of(new Features()), Is.Empty);
        }

        [Test]
        public void ALiftsTopListsTheRunsThatStartThereAndTheLiftTheyReach()
        {
            var f = With(South(), Run("West", "advanced", P(-20, 0, 498), P(-400, -100, 380)),
                Run("Away", "easy", P(300, 0, 500), P(400, -300, 400)));
            f.Lifts.Add(new LiftFeature { Name = "Up", Stations = new[] { P(0, -900, 200), P(0, 20, 501) } });
            f.Lifts.Add(new LiftFeature { Name = "Other", Stations = new[] { P(-420, -110, 379), P(-600, 300, 600) } });
            var sites = TrailSignSites.Of(f);
            Assert.That(sites.Select(s => s.Id), Is.EqualTo(new[] { "lift top Other, South, West", "top Away" }),
                "South and West part at once, and the lift's sign already says so");
            Assert.That(sites[0].Panels.Single(p => p.Name == "Other").Symbol, Is.EqualTo(TrailSymbol.None));
        }

        [Test]
        public void MoreRunsThanASignHoldsGoOnASecond()
        {
            var runs = Enumerable.Range(0, 9).Select(i => Run($"R{i}", "easy", P(i, 0, 500), P(-400 + 100 * i, -500, 300))).ToArray();
            var f = With(runs);
            f.Lifts.Add(new LiftFeature { Name = "Up", Stations = new[] { P(0, -900, 200), P(0, 0, 500) } });
            var sites = TrailSignSites.Of(f).Where(s => s.Reason == TrailSignReason.LiftTop).ToList();
            Assert.That(sites.Select(s => s.Panels.Count), Is.EqualTo(new[] { 7, 2 }));
            Assert.That(sites.SelectMany(s => s.Panels).Select(p => p.Name).Distinct().Count(), Is.EqualTo(9));
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("bigsky")]
        [TestCase("synth")]
        public void EveryNamedRunOfAPackIsOnASignNearItsTop(string slug)
        {
            var f = PackReader.Load(Repo.PackDir(slug)).Features;
            var lines = RunLines.Of(f);
            var sites = TrailSignSites.Of(f, lines);
            string kinds = string.Join(", ", sites.GroupBy(s => s.Reason).Select(g => $"{g.Key} {g.Count()}"));
            TestContext.Out.WriteLine($"{slug}: {sites.Count} signs ({kinds}), "
                + $"{sites.Sum(s => s.Panels.Count)} panels, {lines.Select(l => l.Name).Distinct().Count()} runs");
            var none = f.Runs.Where(r => !r.Area && !string.IsNullOrWhiteSpace(r.Name)).Select(r => r.Name).Distinct()
                .Except(lines.Select(l => l.Name)).ToList();
            if (none.Count > 0) TestContext.Out.WriteLine($"no sure way down, so no sign: {string.Join(", ", none)}");
            foreach (var top in lines.Where(l => l.Highest))
                Assert.That(sites.Any(s => s.Panels.Any(p => p.Name == top.Name)
                    && Geom2D.Length(s.X - top.Top[0], s.Y - top.Top[1]) < 120), top.Name);
            Assert.That(sites.Where(s => s.Reason == TrailSignReason.RunTop).SelectMany(s => s.Panels).Select(p => p.Name), Is.Unique);
            Assert.That(sites.Select(s => s.Id), Is.Unique);
            foreach (var s in sites)
            {
                Assert.That(s.Panels.Select(p => p.Name), Is.Unique, s.Id);
                Assert.That(s.Panels.Count, Is.InRange(1, TrailSignSites.MostPanels), s.Id);
                double heading = s.Stations[0].Heading;
                foreach (var p in s.Panels)
                    Assert.That(Math.Abs(TrailSignSites.Turn(heading + TrailSignSites.Arrow(p.Leaves, heading) * Math.PI / 4 - p.Leaves)),
                        Is.LessThanOrEqualTo(Math.PI / 8 + 1e-9), $"{s.Id}: {p.Name}'s arrow");
            }
            Assert.That(TrailSignSites.Of(PackReader.Load(Repo.PackDir(slug)).Features).Select(s => s.Id),
                Is.EqualTo(sites.Select(s => s.Id)));
        }

        [Test]
        public void BornFreeAndCubsWayPartWithOneGoingOnAndOneToTheRight()
        {
            var f = PackReader.Load(Repo.PackDir("vail")).Features;
            var book = TrailSignBook.For(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/TrailSigns.json")), "vail",
                Assert.Fail);
            var sites = TrailSignSites.Of(f);
            Assert.That(book.Unknown(sites.Select(s => s.Id).ToHashSet()), Is.Empty, "the hand file names signs the rule makes");
            var s = sites.Single(o => book.Shown.Contains(o.Id));
            Assert.That(s.Panels.Select(p => (p.Name, p.Symbol, p.Groomed, TrailSignSites.Arrow(p.Leaves, s.Stations[0].Heading))),
                Is.EqualTo(new[]
            {
                // Cub's Way leaves 65 degrees right of the way down, nearer half right than right
                ("Born Free", TrailSymbol.Square, true, 0), ("Cub's Way", TrailSymbol.Circle, true, 1),
            }));
        }
    }
}
