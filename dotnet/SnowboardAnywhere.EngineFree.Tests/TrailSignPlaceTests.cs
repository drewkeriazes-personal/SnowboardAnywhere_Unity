using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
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
            /// <summary>times it was asked: once for each place a search tries</summary>
            public int Asked;
            public bool OnMap(double x, double y) { Asked++; return Map(x, y); }
            public double Res = 1;
            public double FinestRes(double x, double y) => Res;
            public bool HasMask { get; set; } = true;
            public bool MaskHas(double x, double y) => Has(x, y);
            public double[] MaskSample(double x, double y, double[] o)
            {
                (o[0], o[1], o[2], o[3]) = (Rock(x) ? 1 : 0, 0, Math.Abs(x) < Half ? 1 : 0, Math.Abs(x) >= Trees ? 1 : 0);
                return o;
            }
        }

        internal const double Wide = 3;

        internal static Features Runs(params double[][][] others)
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "South", Difficulty = "easy",
                Points = new[] { new[] { 0.0, 0, 500 }, new[] { 0.0, -600, 380 } } });
            f.Runs.Add(new RunFeature { Name = "East", Difficulty = "easy",
                Points = new[] { new[] { 0.0, -300, 440 }, new[] { 300.0, -330, 420 } } });
            foreach (var p in others) f.Runs.Add(new RunFeature { Points = p });
            return f;
        }

        internal static TrailSignSite Split(Features f) => TrailSignSites.Of(f).Single(s => s.Reason == TrailSignReason.Split);

        internal static TrailSignSpot? Find(Features f, Hill hill, params (double, double, double)[] keepOut)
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
            Assert.That(Find(Runs(), new Hill { Bump = (x, y) => x < 0 ? -0.4 * x : 0 }).Value.X, Is.GreaterThan(0),
                "level on the other side");
            Assert.That(Find(Runs(), new Hill { Rock = x => x < -5, Bump = Cliff }).Value.X, Is.GreaterThan(0));
            Assert.That(Find(Runs(), new Hill { Rock = x => x < -5 }).Value.X, Is.LessThan(0),
                "a summer's rock on gentle ground is under snow");
            Assert.That(Find(Runs(), new Hill { Bump = (x, y) => 0.6 * Math.Abs(x) }), Is.Not.Null, "a bank both sides: better than none");
        }

        /// <summary>50 degrees down the run, level across it</summary>
        static double Cliff(double x, double y) => y;

        /// <summary>trees 1.5 m in radius every 3 m, so none can stand between, either side of the run but where `clear` says</summary>
        static SignTrees Forest(Func<double, double, bool> clear) => new SignTrees(
            from i in Enumerable.Range(-12, 25) from j in Enumerable.Range(-130, 145)
            let x = i * 3.0 let y = j * 3.0
            where Math.Abs(x) > 4 && !clear(x, y) select new SignTree(x, y, 1.5));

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
            Assert.That(trees.InTheWay(spot.Across(-Wide / 2), spot.Across(Wide / 2), 3, 0.2), Is.False);
        }

        [Test]
        public void WhereTheDrawnTreesLeaveNoGapThereIsNone()
        {
            Assert.That(Among(Forest((x, y) => false), out var why), Is.Null);
            Assert.That(why, Is.EqualTo(TrailSignLeftWhy.Trees));
        }

        static double Moved(TrailSignSpot from, params SignTree[] trees)
        {
            var to = Among(new SignTrees(trees)).Value;
            return Geom2D.Length(to.X - from.X, to.Y - from.Y);
        }

        [Test]
        public void NothingGrowsInTheStripBeforeIt()
        {
            var open = Among(new SignTrees(Array.Empty<SignTree>())).Value;
            SignTree At(double aside, double before, double crown, double foot, bool bare = false) =>
                new SignTree(open.X - aside, open.Y + before, 0.1, crown, foot, 12, bare);
            Assert.That(Moved(open, At(0, 6, 2, 1, true)), Is.GreaterThan(1), "bare twigs across it");
            Assert.That(Moved(open, At(Wide / 2 + 1, 8, 2, 1)), Is.GreaterThan(0.5), "boughs that reach in from beside it");
            Assert.That(Moved(open, At(Wide / 2 + 1, 8, 2, 6)), Is.Zero, "boughs over it");
            Assert.That(Moved(open, At(0, 8, 0, 0)), Is.GreaterThan(0.1), "one thin trunk");
            Assert.That(Moved(open, At(Wide / 2 + 1, 12, 2, 1)), Is.Zero, "further up the hill");
            Assert.That(Moved(open, At(0, 12, 0, 0)), Is.GreaterThan(0.1), "a trunk before the strip hides it from close by");
            Assert.That(Moved(open, At(0, -0.25, 0, 0)), Is.GreaterThan(0.1), "a trunk at its back");
        }

        [Test]
        public void ItShowsFromFarOffToo()
        {
            var open = Among(new SignTrees(Array.Empty<SignTree>())).Value;
            // 32 m up the hill from it, between the far eye and the near one
            Assert.That(Moved(open, new SignTree(open.X / 5, open.Y + 32, 1.5)), Is.GreaterThan(1));
            Assert.That(Moved(open, new SignTree(open.X * 0.4, open.Y + 15, 0.1)), Is.GreaterThan(0.1),
                "a trunk on a name from the near eye");
        }

        /// <summary>a sign with one place to go: 30 m above the split, right of the way down</summary>
        static TrailSignPlace OnePlace(params SignTree[] trees) => new TrailSignPlace(Runs(), "test", Glade,
            new[] { (0.0, -150.0, 116.0), (0, -400, 126), (12, -270, 8) }, new SignTrees(trees));

        [Test]
        public void WithNoClearPlaceATreeMayCoverItsEndsButNeverItsNames()
        {
            var site = Split(Runs());
            var clear = OnePlace();
            Assert.That(clear.Find(site, Wide, null, out var spot) && spot != null);
            Assert.That(clear.Partly, Is.Empty);
            // a wide tree before the far eye, nothing before the near one
            var partly = OnePlace(new SignTree(-2, -238, 2.5));
            Assert.That(partly.Find(site, Wide, null, out spot) && spot != null);
            Assert.That(partly.Partly, Is.EqualTo(new[] { site.Id }));
            var hidden = OnePlace(new SignTree(-2, -248, 2.5));
            Assert.That(hidden.Find(site, Wide, null, out spot) && spot == null, "none, before one nobody can read");
            Assert.That(hidden.Partly, Is.Empty);
        }

        [Test]
        public void SevenPlacesAcrossItSayWhatIsSeen()
        {
            var spot = new TrailSignSpot(0, 0, Math.PI);
            (double, bool) Seen(params SignTree[] trees) => new SignTrees(trees).Seen((0, 14), spot, 1.5, 3);
            Assert.That(Seen(), Is.EqualTo((1.0, true)));
            Assert.That(Seen(new SignTree(1.3, 1, 0.2)), Is.EqualTo((6 / 7.0, true)), "a symbol");
            Assert.That(Seen(new SignTree(0, 5, 0.1)).Item2, Is.False, "a name");
            Assert.That(new SignTrees(new[] { new SignTree(0, 12, 0.1, 3, 1, 12, true) }).Seen((0, 20), spot, 1.5, 3).share,
                Is.EqualTo(6 / 7.0), "twigs far before it: only their trunk");
        }

        [Test]
        public void OverADipTheLineOfSightGoesThroughTheCrowns()
        {
            // boughs from 6 m up, half way: over his line on level ground, on it where the ground there is 6 m lower
            bool Names(double z) => new SignTrees(new[] { new SignTree(4.5, 10, 0.1, 3, 6, 20, false, z) })
                .Seen((0.5, 20), new TrailSignSpot(6, 0, Math.PI), 1.5, 3, (x, y) => 0).names;
            Assert.That((Names(0), Names(-6)), Is.EqualTo((true, false)));
        }

        [Test]
        public void ATreeReachesOutByItsBoughsOnlyWhereTheyAre()
        {
            Species Of(double foot, TreeForm form) => new Species { Form = form, Trunk = 0.012, CrownBase = foot };
            var spruce = SignTrees.Tree(Of(0.05, TreeForm.Spruce), 0, 0, 20, 2);
            Assert.That(spruce.Reach(0, 3), Is.InRange(1.9, 2));
            Assert.That(spruce.Reach(10, 12), Is.InRange(0.8, 1.1), "a cone, half as wide half way up");
            var tall = SignTrees.Tree(Of(0.5, TreeForm.Lodgepole), 0, 0, 20, 2);
            Assert.That((tall.Reach(0, 3), tall.Reach(0, 9)), Is.EqualTo((0.25, 2.0)), "only its trunk, up to where they start");
            Assert.That(tall.Foot, Is.EqualTo(8.8).Within(1e-9), "in 1.2 m of snow");
            Assert.That(SignTrees.Tree(Of(0.1, TreeForm.Hardwood), 0, 0, 20, 2).Bare);
            Assert.That(SignTrees.Tree(Of(0.1, TreeForm.Fir), 0, 0, 1, 1).Reach(0, 3), Is.Zero, "a seedling under the snow");
        }

        [Test]
        public void ItSaysWhatMostPlacesRanInto()
        {
            var (f, hill) = (Runs(), new Hill { Trees = 0 });
            var place = new TrailSignPlace(f, "test", hill, new[] { (-11.0, -270.0, 3.0) });
            Assert.That(place.Why(Split(f), Wide), Is.EqualTo(TrailSignLeftWhy.Trees), "not the one gate");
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
                foreach (double x in new[] { -24.0, -12, 12, 24 })
                    f.Lifts.Add(new LiftFeature { Name = "Up", Stations = Line(x, 1000, -1500) });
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
            Assert.That(At(-20, y, null, new SignTrees(new[] { new SignTree(-30, y, 1) })), Is.Empty, "no drawn tree there");
            Assert.That(At(-20, y, null, new SignTrees(new[] { new SignTree(-18.4, y, 0.3) })), Is.EqualTo(new[] { TrailSignDoubt.Trees }));
            Assert.That(At(2, y), Is.EqualTo(new[] { TrailSignDoubt.Run }));
            Assert.That(At(-45, y, new Hill { Trees = 999 }), Is.EqualTo(new[] { TrailSignDoubt.OffRun }));
            Assert.That(At(-11, y - 100), Is.Empty, "far down its run, but still beside it");
            Assert.That(At(-11, y, new Hill { Bump = (x, at) => at > y + 3 && at < y + 20 ? 6 : 0 }),
                Is.EqualTo(new[] { TrailSignDoubt.Sight }));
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
            var lodge = new BuildingFeature
            {
                Points = new[] { new[] { -30.0, 20 }, new[] { 30.0, 20 }, new[] { 30.0, -30 }, new[] { -30.0, -30 } },
            };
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

        /// <summary>every place is on a bank, so it goes through dozens before it settles for one</summary>
        static double Banks(double x, double y) => 2 * Math.Abs(x);

        [Test]
        public void AFramesSearchTriesNoMorePlacesThanItHasTimeFor([Values(1, 4)] int places)
        {
            var site = Split(Runs());
            var hill = new Hill { Bump = Banks };
            var place = new TrailSignPlace(Runs(), "test", hill, Array.Empty<(double, double, double)>());
            double time = 0;
            int frames = 0, tried = 0;
            place.Loaded(site);
            int start = hill.Asked; // the ground is asked for once, before the first place
            TrailSignSpot? spot;
            for (var step = TrailSignStep.Looking; step == TrailSignStep.Looking; frames++)
            {
                hill.Asked = 0;
                step = place.Step(site, Wide, () => time += 1.0 / places, out spot);
                int now = hill.Asked - (frames == 0 ? start : 0);
                Assert.That(now, step == TrailSignStep.Looking ? Is.EqualTo(places) : (NUnit.Framework.Constraints.IResolveConstraint)
                    Is.InRange(1, places), $"frame {frames}");
                tried += now;
            }
            Assert.That(tried, Is.GreaterThan(40));
            Assert.That(frames, Is.EqualTo((tried + places - 1) / places));
        }

        /// <summary>a search of `tries` places or until it is done, one a frame</summary>
        static TrailSignSpot? Try(TrailSignPlace place, TrailSignSite site, int tries, out int tried)
        {
            double time = 0;
            TrailSignSpot? spot = null;
            for (tried = 1; place.Step(site, Wide, () => time++, out spot) == TrailSignStep.Looking && tried < tries; tried++) { }
            return spot;
        }

        [Test]
        public void FinerGroundStartsTheSearchOver()
        {
            var (f, hill) = (Runs(), new Hill { Bump = Banks });
            var site = Split(f);
            var place = new TrailSignPlace(f, "test", hill, Array.Empty<(double, double, double)>());
            Assert.That(Try(place, site, 20, out _), Is.Null);
            (hill.Bump, hill.Res) = ((x, y) => 0, 0.5);
            Assert.That(Try(place, site, 1000, out _), Is.EqualTo(Find(f, hill)), "the first place, level now");
        }

        [Test]
        public void ASignStoodMeanwhileStartsTheSearchOver()
        {
            var site = Split(Runs());
            var tree = new SignTree(-2, -238, 2.5);
            var best = Try(OnePlace(tree), site, 9999, out int all).Value;
            var place = OnePlace(tree);
            Assert.That(Try(place, site, all - 1, out _), Is.Null, "it has the best place, and has yet to say so");
            var fix = JsonConvert.DeserializeObject<TrailSignFix>(FormattableString.Invariant($"{{\"x\":{best.X},\"y\":{best.Y}}}"));
            place.Find(site, Wide, fix, out _);
            var spot = Try(place, site, 9999, out _);
            Assert.That(spot == null || Geom2D.Length(spot.Value.X - best.X, spot.Value.Y - best.Y) > 15, "not on top of the other");
        }

        [TestCase("mount-bohemia")]
        [TestCase("breckenridge")]
        public void ASearchInStepsGivesTheWholeSearchsPlaces(string slug)
        {
            var pack = PackSigns.Of(slug);
            Assert.That(pack.Stepped, Is.EqualTo(pack.Own.Select(s => s.spot)));
            Assert.That(pack.Stepped.Count(s => s != null), Is.GreaterThan(80));
            Assert.That(pack.SteppedPartly, Is.EqualTo(pack.Partly));
        }

        [Test]
        public void APlaceGivenByHandIsTakenAsItIs()
        {
            var fix = JsonConvert.DeserializeObject<TrailSignFix>("{\"x\":1,\"y\":2,\"heading\":90}");
            var place = new TrailSignPlace(Runs(), "test", new Hill { Has = (x, y) => false }, Array.Empty<(double, double, double)>());
            Assert.That(place.Find(Split(Runs()), Wide, fix, out var spot), "the ground can come later");
            Assert.That((spot.Value.X, spot.Value.Y, spot.Value.Heading), Is.EqualTo((1.0, 2.0, 90 * Math.PI / 180)));
        }

        /// <summary>all but these at most stand: on some builds of the pack trees or a lift are in the way of them</summary>
        [TestCase("vail")]
        [TestCase("breckenridge", "top The Back 9", "split Rendezvous, Tiger")]
        public void EverySignIsClearOfRunsTreesLiftsAndEachOther(string slug, params string[] noPlace)
        {
            var pack = PackSigns.Of(slug);
            var lifts = SlowSignSites.LiftClear(pack.Features, 8);
            var buildings = pack.Features.Buildings.Where(b => b.Points != null && b.Points.Length >= 3).ToList();
            const double Post = 1.1; // the narrowest sign's posts stand this far aside
            var stood = new List<(TrailSignSite site, TrailSignSpot spot)>();
            var none = new List<string>();
            foreach (var (site, ready, spot) in pack.Own)
            {
                Assert.That(ready, site.Id + ": its ground is in the pack");
                bool onMap = pack.Meta.Bounds.Contains(site.X, site.Y);
                if (spot == null) { if (onMap) none.Add(site.Id); continue; }
                Assert.That(pack.Meta.Bounds.Contains(spot.Value.X, spot.Value.Y), site.Id + ": on the map");
                stood.Add((site, spot.Value));
            }
            string build = $"{slug} {pack.Meta.Build}";
            Assert.That(none, Is.SubsetOf(noPlace), $"no place on {build}");
            foreach (var (site, spot) in stood)
            {
                double top = TrailSignKit.TopOf(site.Panels.Count);
                Assert.That(pack.Trees.InTheWay(spot.Across(-Post), spot.Across(Post), top, 0), Is.False, $"{site.Id}: in a tree");
                Assert.That(pack.Trees.Before(spot, Post, top) && !pack.Partly.Contains(site.Id), Is.False, $"{site.Id}: behind a tree");
            }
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
