using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>where a trail sign stands across its run</summary>
    public sealed class TrailSignPlaceTests
    {
        /// <summary>a hill down to the south, groomed `half` m either side of x = 0, trees from `trees` m out</summary>
        internal sealed class Hill : IPropGround
        {
            public double Half = 10, Trees = 14;
            public Func<double, double, double> Bump = (x, y) => 0;
            public Func<double, bool> Rock = x => false;
            public Func<double, double, bool> Has = (x, y) => true;
            public double Height(double x, double y) => Has(x, y) ? 500 + 0.2 * y + Bump(x, y) : double.NaN;
            public Func<double, double, bool> Map = (x, y) => true;
            public bool OnMap(double x, double y) => Map(x, y);
            public double FinestRes(double x, double y) => 1;
            public bool HasMask { get; set; } = true;
            public bool MaskHas(double x, double y) => Has(x, y);
            public double[] MaskSample(double x, double y, double[] o)
            {
                (o[0], o[1], o[2], o[3]) = (Rock(x) ? 1 : 0, 0, Math.Abs(x) < Half ? 1 : 0, Math.Abs(x) >= Trees ? 1 : 0);
                return o;
            }
        }

        const double Wide = 3;

        static Features Runs(params double[][][] others)
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "South", Difficulty = "easy",
                Points = new[] { new[] { 0.0, 0, 500 }, new[] { 0.0, -600, 380 } } });
            f.Runs.Add(new RunFeature { Name = "East", Difficulty = "easy",
                Points = new[] { new[] { 0.0, -300, 440 }, new[] { 300.0, -330, 420 } } });
            foreach (var p in others) f.Runs.Add(new RunFeature { Points = p });
            return f;
        }

        static TrailSignSite Split(Features f) => TrailSignSites.Of(f).Single(s => s.Reason == TrailSignReason.Split);

        static TrailSignSpot? Find(Features f, Hill hill, params (double, double, double)[] keepOut)
        {
            Assert.That(new TrailSignPlace(f, "test", hill, keepOut).Find(Split(f), Wide, null, out var spot), Is.True);
            return spot;
        }

        [Test]
        public void ItStandsOnTheEdgeAwayFromTheRunThatLeaves()
        {
            var spot = Find(Runs(), new Hill()).Value;
            Assert.That(spot.X, Is.InRange(-12.5, -10), "right of the way down, its near post just off the groomed snow");
            Assert.That(spot.Heading, Is.EqualTo(Math.PI).Within(1e-9).Or.EqualTo(-Math.PI).Within(1e-9));
            var near = Find(Runs(), new Hill { Trees = 11 }).Value;
            Assert.That(Math.Abs(near.X) + Wide / 2, Is.LessThan(11), "no room before the trees: on the last of the snow");
        }

        [Test]
        public void NothingGroomedSoItStandsBeforeTheTreesOrWellOut()
        {
            Assert.That(Math.Abs(Find(Runs(), new Hill { Half = 0 }).Value.X), Is.InRange(10, 14 - Wide / 2), "before the trees");
            Assert.That(Math.Abs(Find(Runs(), new Hill { Half = 0, Trees = 999 }).Value.X), Is.InRange(10, 14), "an open bowl");
        }

        [Test]
        public void OnAWideRunItStaysNearEnoughToRead()
        {
            Assert.That(Math.Abs(Find(Runs(), new Hill { Half = 40, Trees = 60 }).Value.X), Is.InRange(10, 14));
            Assert.That(Math.Abs(Find(Runs(), new Hill { Half = 16, Trees = 60 }).Value.X), Is.InRange(10, 14));
        }

        [Test]
        public void TheOtherSideThenUphillThenNone()
        {
            var first = Find(Runs(), new Hill()).Value;
            var other = Find(Runs(), new Hill(), (first.X, first.Y, 8)).Value;
            Assert.That(other.X, Is.EqualTo(-first.X).Within(1.1));
            var up = Find(Runs(), new Hill(), (first.X, first.Y, 8), (other.X, other.Y, 8)).Value;
            Assert.That(up.Y, Is.EqualTo(first.Y + 10).Within(1e-6));
            Assert.That(Find(Runs(), new Hill(), (0, first.Y, 100)), Is.Null);
        }

        [Test]
        public void ItKeepsOffEveryRunsLine()
        {
            // an unnamed track joins from the right just there
            var spot = Find(Runs(new[] { new[] { -200.0, -262, 460 }, new[] { 0.0, -272, 440 } }), new Hill()).Value;
            Assert.That(spot.X, Is.GreaterThan(0), "the other side");
        }

        [Test]
        public void AKnollThatHidesItSendsItOn()
        {
            var first = Find(Runs(), new Hill()).Value;
            var hill = new Hill { Bump = (x, y) => x < -4 && y > first.Y + 5 && y < first.Y + 12 ? 4 : 0 };
            Assert.That(Find(Runs(), hill).Value.X, Is.GreaterThan(0));
        }

        [Test]
        public void ItWaitsForTheGroundAndTheMask()
        {
            var f = Runs();
            var hill = new Hill { Has = (x, y) => x > -15 };
            var place = new TrailSignPlace(f, "test", hill, Array.Empty<(double, double, double)>());
            Assert.That(place.Find(Split(f), Wide, null, out var spot), Is.False);
            Assert.That(spot, Is.Null);
            hill.Has = (x, y) => true;
            Assert.That(place.Find(Split(f), Wide, null, out spot), Is.True);
            Assert.That(spot, Is.Not.Null);
            Assert.That(new TrailSignPlace(f, "test", new Hill { HasMask = false }, Array.Empty<(double, double, double)>())
                .Find(Split(f), Wide, null, out spot) && spot != null, "a pack with no mask");
        }

        [Test]
        public void TwoSignsNeverShareAPlace()
        {
            var f = Runs();
            var place = new TrailSignPlace(f, "test", new Hill(), Array.Empty<(double, double, double)>());
            place.Find(Split(f), Wide, null, out var a);
            place.Find(Split(f), Wide, null, out var b);
            Assert.That(Geom2D.Length(a.Value.X - b.Value.X, a.Value.Y - b.Value.Y), Is.GreaterThan(9));
        }

        [Test]
        public void WhereTheBestPlaceIsTakenItStandsAsNearToItAsItCan()
        {
            var open = new Hill { Half = 0, Trees = 999 };
            double y = Find(Runs(), open).Value.Y;
            var spot = Find(Runs(), open, (-14, y, 1)).Value;
            Assert.That(spot.X, Is.EqualTo(-11).Within(1e-6), "two metres in from 13, its far post clear");
            Assert.That(spot.Y, Is.EqualTo(y).Within(1e-6));
        }

        [Test]
        public void ItLeavesTheBankOfACutRoadAndBareRock()
        {
            Assert.That(Find(Runs(), new Hill { Bump = (x, y) => x < 0 ? -0.4 * x : 0 }).Value.X, Is.GreaterThan(0), "level on the other side");
            Assert.That(Find(Runs(), new Hill { Rock = x => x < -5, Bump = Cliff }).Value.X, Is.GreaterThan(0));
            Assert.That(Find(Runs(), new Hill { Rock = x => x < -5 }).Value.X, Is.LessThan(0), "a summer's rock on gentle ground is under snow");
            Assert.That(Find(Runs(), new Hill { Bump = (x, y) => 0.6 * Math.Abs(x) }), Is.Not.Null, "a bank both sides: better than none");
        }

        /// <summary>50 degrees down the run, level across it</summary>
        static double Cliff(double x, double y) => y;

        /// <summary>trees 1.5 m in radius every 3 m, so none can stand between, either side of the run but where `clear` says</summary>
        static SignTrees Forest(Func<double, double, bool> clear) => new SignTrees(
            from i in Enumerable.Range(-12, 25) from j in Enumerable.Range(-130, 145)
            let x = i * 3.0 let y = j * 3.0
            where Math.Abs(x) > 4 && !clear(x, y) select new SignTree(x, y, 1.5, 1.5));

        /// <summary>a gladed run: the mask says forest from side to side</summary>
        static readonly Hill Glade = new Hill { Half = 0, Trees = 0 };

        static TrailSignSpot? Among(SignTrees trees) => Among(trees, out _);

        static TrailSignSpot? Among(SignTrees trees, out TrailSignLeftWhy why)
        {
            var f = Runs();
            var place = new TrailSignPlace(f, "test", Glade, Array.Empty<(double, double, double)>(), trees);
            Assert.That(place.Find(Split(f), Wide, null, out var spot), Is.True);
            why = place.Why(Split(f), Wide);
            return spot;
        }

        [Test]
        public void OnAGladedRunItStandsInAGapBetweenTheDrawnTrees()
        {
            Assert.That(Among(null), Is.Null, "no trees to ask: the closed canopy is one wall");
            Assert.That(Among(Forest((x, y) => true)), Is.Not.Null, "not a tree there");
            var trees = Forest((x, y) => x < 0 && x > -16 && y > -290 && y < -230);
            var spot = Among(trees).Value;
            Assert.That(spot.X, Is.LessThan(0), "the side with the gap");
            Assert.That(trees.InTheWay(spot.Across(-Wide / 2), spot.Across(Wide / 2), 0.2), Is.False);
        }

        [Test]
        public void WhereTheDrawnTreesLeaveNoGapThereIsNone()
        {
            Assert.That(Among(Forest((x, y) => false), out var why), Is.Null);
            Assert.That(why, Is.EqualTo(TrailSignLeftWhy.Trees));
        }

        [Test]
        public void ATreeBeforeItSendsItOn()
        {
            var open = Among(new SignTrees(Array.Empty<SignTree>())).Value;
            // 8 m up the hill from it, wide enough to hide it all from the rider
            var spot = Among(new SignTrees(new[] { new SignTree(open.X, open.Y + 8, 0.3, 4) })).Value;
            Assert.That(Geom2D.Length(spot.X - open.X, spot.Y - open.Y), Is.GreaterThan(1));
        }

        [Test]
        public void ATreeTakesTheRoomOfItsBoughsOnlyWhereTheyReachTheSign()
        {
            Species Of(double foot, TreeForm form) => new Species { Form = form, Trunk = 0.012, CrownBase = foot };
            var spruce = SignTrees.Tree(Of(0.05, TreeForm.Spruce), 0, 0, 20, 2);
            Assert.That((spruce.Room, spruce.Hides > 1.5), Is.EqualTo((2.0, true)));
            var tall = SignTrees.Tree(Of(0.5, TreeForm.Lodgepole), 0, 0, 20, 2);
            Assert.That((tall.Room, tall.Hides), Is.EqualTo((0.25, 0.25)), "its boughs start 10 m up: only the trunk");
            var bare = SignTrees.Tree(Of(0.1, TreeForm.Hardwood), 0, 0, 20, 2);
            Assert.That((bare.Room, bare.Hides), Is.EqualTo((2.0, 0.25)), "bare twigs take room but hide nothing");
        }

        [TestCase(TrailSignLeftWhy.OffMap)]
        [TestCase(TrailSignLeftWhy.Gate)]
        [TestCase(TrailSignLeftWhy.Building)]
        [TestCase(TrailSignLeftWhy.Park)]
        [TestCase(TrailSignLeftWhy.Lift)]
        [TestCase(TrailSignLeftWhy.Run)]
        [TestCase(TrailSignLeftWhy.Rock)]
        [TestCase(TrailSignLeftWhy.Trees)]
        [TestCase(TrailSignLeftWhy.Sight)]
        public void ItSaysWhatWasInTheWay(TrailSignLeftWhy why)
        {
            var f = Runs();
            var hill = new Hill { Half = 0, Trees = 999 };
            var keepOut = new List<(double, double, double)>();
            var block = new[] { new[] { -60.0, 50 }, new[] { 60.0, 50 }, new[] { 60.0, -400 }, new[] { -60.0, -400 } };
            if (why == TrailSignLeftWhy.OffMap) hill.Map = (x, y) => false;
            if (why == TrailSignLeftWhy.Gate) keepOut.Add((0, -250, 200));
            if (why == TrailSignLeftWhy.Building)
                foreach (int side in new[] { -1, 1 }) // a wall of them either side, the run open between
                    f.Buildings.Add(new BuildingFeature { Points = block.Select(p => new[] { side * (33 + p[0] / 2), p[1] }).ToArray() });
            if (why == TrailSignLeftWhy.Park) f.Parks = new ParksBlock { Parks = { new Park { Outline = block } } };
            if (why == TrailSignLeftWhy.Lift)
                foreach (double x in new[] { -24.0, -12, 12, 24 }) f.Lifts.Add(new LiftFeature { Name = "Up", Stations = Line(x, 1000, -1500) });
            if (why == TrailSignLeftWhy.Run)
                foreach (double x in new[] { -25.0, -17, -9, 9, 17, 25 }) f.Runs.Add(new RunFeature { Points = Line(x, 100, -500) });
            if (why == TrailSignLeftWhy.Rock) (hill.Rock, hill.Bump) = (x => true, Cliff);
            if (why == TrailSignLeftWhy.Trees) hill.Trees = 0;
            if (why == TrailSignLeftWhy.Sight) hill.Bump = (x, y) => Math.Abs(x) > 5 ? -20 : 0; // the run on a shelf
            var place = new TrailSignPlace(f, "test", hill, keepOut);
            var site = Split(f);
            Assert.That(place.Find(site, Wide, null, out var spot) && spot == null, $"it stands at {spot?.X}, {spot?.Y}");
            Assert.That(place.Why(site, Wide), Is.EqualTo(why));
        }

        [Test]
        public void ItDoubtsAPlaceGivenByHand()
        {
            var f = Runs();
            var site = Split(f);
            double y = site.Y;
            IEnumerable<TrailSignDoubt> At(double x, double at, Hill hill = null, SignTrees trees = null) =>
                new TrailSignPlace(f, "test", hill ?? new Hill(), Array.Empty<(double, double, double)>(), trees)
                    .Doubts(site, new TrailSignSpot(x, at, Math.PI), Wide);
            Assert.That(At(-11, y), Is.Empty);
            Assert.That(At(-20, y), Does.Contain(TrailSignDoubt.Trees), "the mask's forest");
            Assert.That(At(-20, y, null, new SignTrees(new[] { new SignTree(-30, y, 1, 1) })), Is.Empty, "no drawn tree there");
            Assert.That(At(-20, y, null, new SignTrees(new[] { new SignTree(-19, y, 1, 0.25) })), Is.EqualTo(new[] { TrailSignDoubt.Trees }));
            Assert.That(At(2, y), Is.EqualTo(new[] { TrailSignDoubt.Run }));
            Assert.That(At(-45, y, new Hill { Trees = 999 }), Is.EqualTo(new[] { TrailSignDoubt.OffRun }));
            Assert.That(At(-11, y - 100), Is.Empty, "far down its run, but still beside it");
            Assert.That(At(-11, y, new Hill { Bump = (x, at) => at > y + 3 && at < y + 20 ? 6 : 0 }), Is.EqualTo(new[] { TrailSignDoubt.Sight }));
        }

        [Test]
        public void ItKeepsOffATrailThatHasNoSign()
        {
            var f = Runs(new[] { new[] { -11.0, 0, 500 }, new[] { -11.0, -600, 380 } });
            f.Runs[2].PisteType = "nordic";
            Assert.That(Find(f, new Hill()).Value.X, Is.GreaterThan(0));
        }

        [Test]
        public void OffTheMapThereIsNothingToWaitFor()
        {
            var f = Runs();
            TrailSignSpot? spot;
            bool Asked(Hill hill) =>
                new TrailSignPlace(f, "test", hill, Array.Empty<(double, double, double)>()).Find(Split(f), Wide, null, out spot);
            Assert.That(Asked(new Hill { Has = (x, y) => false, Map = (x, y) => false }), Is.True);
            Assert.That(spot, Is.Null);
            Assert.That(Asked(new Hill { Map = (x, y) => false }), Is.True);
            Assert.That(spot, Is.Null, "bare ground past the edge");
            Assert.That(Asked(new Hill { Has = (x, y) => x > -15, Map = (x, y) => x > -15 }), Is.True, "the edge runs beside it");
            Assert.That(spot, Is.Not.Null);
        }

        [Test]
        public void WhereBothRunsStartItMayStandJustPastTheSplit()
        {
            var f = new Features();
            foreach (var (name, x) in new[] { ("A", 200.0), ("B", -200) })
                f.Runs.Add(new RunFeature { Name = name, Points = new[] { new[] { 0.0, 0, 500 }, new[] { x, -300, 400 } } });
            var top = Split(f).Stations.Single();
            Assert.That(Find(f, new Hill { Half = 0, Trees = 999 }).Value.Y, Is.EqualTo(top.Y).Within(12),
                "beside the top where there is room");
            var past = Find(f, new Hill { Half = 0, Trees = 999 }, (top.X, top.Y, 16)).Value;
            Assert.That(Geom2D.Length(past.X - top.X, past.Y - top.Y), Is.InRange(16, 35), "read from the top, ahead of him");
        }

        [Test]
        public void ARunsNameMayStandFurtherDownItWhenItsTopIsTaken()
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "Lone", Points = new[] { new[] { 0.0, 0, 500 }, new[] { 0.0, -600, 380 } } });
            var site = TrailSignSites.Of(f).Single();
            var place = new TrailSignPlace(f, "test", new Hill(), new[] { (0.0, 0.0, 53.0) });
            Assert.That(place.Find(site, Wide, null, out var spot) && spot != null);
            Assert.That(spot.Value.Y, Is.InRange(-60, -51));
        }

        static double[][] Line(double x, double from, double to) => new[] { new[] { x, from, 700 }, new[] { x, to, 100 } };

        [Test]
        public void BetweenTwoLiftsItStandsNearerThemThanASlowSignMay()
        {
            var f = Runs();
            foreach (double x in new[] { -21.0, 21 }) f.Lifts.Add(new LiftFeature { Name = "Up", Stations = Line(x, 1000, -1500) });
            Assert.That(Math.Abs(Find(f, new Hill()).Value.X) + Wide / 2, Is.InRange(6, 13), "8 m off a line, where 15 has no room");
            foreach (double x in new[] { -13.0, 13 }) f.Lifts.Add(new LiftFeature { Name = "In", Stations = Line(x, 1000, -1500) });
            Assert.That(Find(f, new Hill()), Is.Null, "never under the chairs");
        }

        [Test]
        public void AGondolasSignWaitsUntilRidersAreOutOfItsLodge()
        {
            var f = Runs();
            f.Lifts.Add(new LiftFeature { Name = "Gondola", Stations = new[] { new[] { 0.0, 900, 200 }, new[] { 0.0, 0, 500 } } });
            var lodge = new BuildingFeature { Points = new[] { new[] { -30.0, 20 }, new[] { 30.0, 20 }, new[] { 30.0, -30 }, new[] { -30.0, -30 } } };
            var site = TrailSignSites.Of(f).Single(s => s.Reason == TrailSignReason.LiftTop);
            TrailSignSpot Stand()
            {
                Assert.That(new TrailSignPlace(f, "test", new Hill(), Array.Empty<(double, double, double)>())
                    .Find(site, Wide, null, out var spot) && spot != null);
                return spot.Value;
            }
            Assert.That(Stand().Y, Is.EqualTo(-22).Within(1e-6), "no lodge: just past the ramp");
            f.Buildings.Add(lodge);
            Assert.That(Stand().Y, Is.LessThan(-40));
        }

        [Test]
        public void APlaceGivenByHandIsTakenAsItIs()
        {
            var fix = TrailSignBook.For("{\"vail\":{\"fixes\":{\"a\":{\"x\":1,\"y\":2,\"heading\":90}}}}", "vail", Assert.Fail).Fixes["a"];
            var place = new TrailSignPlace(Runs(), "test", new Hill { Has = (x, y) => false }, Array.Empty<(double, double, double)>());
            Assert.That(place.Find(Split(Runs()), Wide, fix, out var spot), "the ground can come later");
            Assert.That((spot.Value.X, spot.Value.Y, spot.Value.Heading), Is.EqualTo((1.0, 2.0, 90 * Math.PI / 180)));
        }

        /// <summary>The Back 9 has no place a rider sees past its trees</summary>
        [TestCase("vail")]
        [TestCase("breckenridge", "top The Back 9")]
        public void EverySignIsClearOfRunsTreesLiftsAndEachOther(string slug, params string[] noPlace)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            pack.LoadAllTiles();
            var trees = SignTrees.Near(pack, Repo.Contract, TrailSignSites.Of(pack.Features));
            var place = new TrailSignPlace(pack.Features, slug, new PackGround(pack), TrailSignPlace.KeepOut(pack.Meta,
                TrialSigns.Layout(Courses.buildCourses(pack.Features, Repo.Contract.Course))), trees);
            var lifts = SlowSignSites.LiftClear(pack.Features, 8);
            var buildings = pack.Features.Buildings.Where(b => b.Points != null && b.Points.Length >= 3).ToList();
            var font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));
            var book = TrailSignBook.For(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/TrailSigns.json")), slug, Assert.Fail);
            const double Post = 1.1; // the narrowest sign's posts stand this far aside
            var stood = new List<(TrailSignSite site, TrailSignSpot spot)>();
            var none = new List<string>();
            foreach (var site in TrailSignSites.Of(pack.Features))
            {
                double wide = new TrailSignKit(site.Panels, site.Stations[0].Comes, font).Wide;
                Assert.That(place.Find(site, wide, book.Fixes.GetValueOrDefault(site.Id), out var spot), Is.True, site.Id + ": its ground is in the pack");
                bool onMap = pack.Meta.Bounds.Contains(site.X, site.Y);
                if (spot == null) { if (onMap) none.Add(site.Id); continue; }
                Assert.That(pack.Meta.Bounds.Contains(spot.Value.X, spot.Value.Y), site.Id + ": on the map");
                stood.Add((site, spot.Value));
            }
            string build = $"{slug} {pack.Meta.Build}";
            Assert.That(none, Is.EquivalentTo(noPlace), $"no place on {build}");
            foreach (var (site, spot) in stood.Where(s => book.Fixes.GetValueOrDefault(s.site.Id)?.X == null))
                Assert.That(trees.InTheWay(spot.Across(-Post), spot.Across(Post), 0), Is.False, $"{site.Id}: trees");
            foreach (var (site, spot) in stood)
                foreach (double along in new[] { -Post, Post })
                {
                    var (x, y) = spot.Across(along);
                    Assert.That(lifts(x, y), $"{site.Id}: lifts");
                    Assert.That(buildings.Any(b => Geom2D.PointInPolygon(b.Points, x, y)), Is.False, $"{site.Id}: buildings");
                    foreach (var r in pack.Features.Runs.Where(r => !r.Area))
                        for (int i = 1; i < r.Points.Length; i++)
                            Assert.That(Geom2D.SegDist(x, y, r.Points[i - 1][0], r.Points[i - 1][1], r.Points[i][0], r.Points[i][1]),
                                Is.GreaterThanOrEqualTo(5), $"{site.Id}: on {r.Name}'s line");
                }
            for (int i = 0; i < stood.Count; i++)
                for (int j = 0; j < i; j++)
                    Assert.That(Geom2D.Length(stood[i].spot.X - stood[j].spot.X, stood[i].spot.Y - stood[j].spot.Y),
                        Is.GreaterThanOrEqualTo(20));
            TestContext.Out.WriteLine($"{build}: {stood.Count} stand");
            if (slug != "vail") return;
            var born = stood.Single(s => s.site.Id == "split Born Free, Cub's Way");
            TestContext.Out.WriteLine($"Born Free and Cub's Way: {born.spot.X:F1}, {born.spot.Y:F1} "
                + $"facing {born.spot.Heading * 180 / Math.PI:F0}");
        }
    }
}
