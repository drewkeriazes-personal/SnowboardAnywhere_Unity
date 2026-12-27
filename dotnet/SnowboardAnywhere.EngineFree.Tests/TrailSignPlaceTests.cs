using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>where a trail sign stands across its run</summary>
    public sealed class TrailSignPlaceTests
    {
        /// <summary>a hill down to the south, groomed `half` m either side of x = 0, trees from `trees` m out</summary>
        sealed class Hill : IPropGround
        {
            public double Half = 10, Trees = 14;
            public Func<double, double, double> Bump = (x, y) => 0;
            public Func<double, double, bool> Has = (x, y) => true;
            public double Height(double x, double y) => Has(x, y) ? 500 + 0.2 * y + Bump(x, y) : double.NaN;
            public double FinestRes(double x, double y) => 1;
            public bool HasMask { get; set; } = true;
            public bool MaskHas(double x, double y) => Has(x, y);
            public double[] MaskSample(double x, double y, double[] o)
            {
                (o[0], o[1], o[2], o[3]) = (0, 0, Math.Abs(x) < Half ? 1 : 0, Math.Abs(x) >= Trees ? 1 : 0);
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
            Assert.That(new TrailSignPlace(f, "test", hill, keepOut).Find(Split(f), Wide, out var spot), Is.True);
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
            Assert.That(place.Find(Split(f), Wide, out var spot), Is.False);
            Assert.That(spot, Is.Null);
            hill.Has = (x, y) => true;
            Assert.That(place.Find(Split(f), Wide, out spot), Is.True);
            Assert.That(spot, Is.Not.Null);
            Assert.That(new TrailSignPlace(f, "test", new Hill { HasMask = false }, Array.Empty<(double, double, double)>())
                .Find(Split(f), Wide, out spot) && spot != null, "a pack with no mask");
        }

        [Test]
        public void TwoSignsNeverShareAPlace()
        {
            var f = Runs();
            var place = new TrailSignPlace(f, "test", new Hill(), Array.Empty<(double, double, double)>());
            place.Find(Split(f), Wide, out var a);
            place.Find(Split(f), Wide, out var b);
            Assert.That(Geom2D.Length(a.Value.X - b.Value.X, a.Value.Y - b.Value.Y), Is.GreaterThan(9));
        }

        [TestCase("vail")]
        public void OnVailEverySignIsClearOfRunsTreesLiftsAndEachOther(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            pack.LoadAllTiles();
            var place = new TrailSignPlace(pack.Features, slug, new PackGround(pack), Array.Empty<(double, double, double)>());
            var clear = SlowSignSites.SignClear(pack.Features);
            var stood = new List<(TrailSignSite site, TrailSignSpot spot)>();
            var none = new List<string>();
            foreach (var site in TrailSignSites.Of(pack.Features))
            {
                Assert.That(place.Find(site, Wide, out var spot), Is.True, site.Id + ": its ground is in the pack");
                if (spot == null) { none.Add(site.Id); continue; }
                stood.Add((site, spot.Value));
            }
            foreach (var (site, spot) in stood)
                foreach (double along in new[] { -Wide / 2, Wide / 2 })
                {
                    var (x, y) = spot.Across(along);
                    Assert.That(clear(x, y), $"{site.Id}: lifts and buildings");
                    Assert.That(pack.Mask.SampleBilinear(x, y, new double[4])[3], Is.LessThan(0.5), $"{site.Id}: trees");
                    foreach (var r in pack.Features.Runs.Where(r => !r.Area))
                        for (int i = 1; i < r.Points.Length; i++)
                            Assert.That(Geom2D.SegDist(x, y, r.Points[i - 1][0], r.Points[i - 1][1], r.Points[i][0], r.Points[i][1]),
                                Is.GreaterThanOrEqualTo(5), $"{site.Id}: on {r.Name}'s line");
                }
            for (int i = 0; i < stood.Count; i++)
                for (int j = 0; j < i; j++)
                    Assert.That(Geom2D.Length(stood[i].spot.X - stood[j].spot.X, stood[i].spot.Y - stood[j].spot.Y),
                        Is.GreaterThanOrEqualTo(9 - Wide / 2));
            TestContext.Out.WriteLine($"{slug}: {stood.Count} stand, {none.Count} have no place: {string.Join("; ", none)}");
            var born = stood.Single(s => s.site.Id == "split Born Free, Cub's Way");
            TestContext.Out.WriteLine($"Born Free and Cub's Way: {born.spot.X:F1}, {born.spot.Y:F1} "
                + $"facing {born.spot.Heading * 180 / Math.PI:F0}");
        }
    }
}
