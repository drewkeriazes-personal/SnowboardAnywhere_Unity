using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>what stands at the Back Bowls summit: a yurt, roofs of a measured height and a patio (FEAT-885)</summary>
    public class SummitTests
    {
        sealed class Solids : IBuildingColliders
        {
            public readonly List<(double x, double y, double r, double from, double to)> Posts = new();
            public readonly List<(double[][] pts, double from, double to)> Decks = new();
            public void Post(double x, double y, double radius, double zBase, double zTop) => Posts.Add((x, y, radius, zBase, zTop));
            public void Footprint(double[][] pts, double zBase, double zTop) => Decks.Add((pts, zBase, zTop));
        }

        static double[][] Rect(double x, double y, double wide, double deep) =>
            new[] { new[] { x, y }, new[] { x + wide, y }, new[] { x + wide, y + deep }, new[] { x, y + deep } };

        static double[][] Circle(double r) => Enumerable.Range(0, 18)
            .Select(i => new[] { 40 + r * Math.Cos(i * Math.PI / 9), 30 + r * Math.Sin(i * Math.PI / 9) }).ToArray();

        static BuildingFeature House(double[][] pts, string kind = "yes", double height = 5.5, bool guessed = true, double? roof = null) =>
            new() { Points = pts, Kind = kind, ZBase = 99, ZMax = 100, Height = height, HeightDefault = guessed, RoofHeight = roof };

        static BuildingMesh Town(IReadOnlyList<BuildingFeature> all, params PatioFeature[] patios) =>
            new(all, new Dictionary<BuildingFeature, Shelter>(), Repo.Contract.BigLodge, BuildingRegion.Vail, patios);

        /// <summary>a building's mesh about its first corner at its highest ground, the pieces Low leaves out apart</summary>
        static (BuiltMesh whole, BuiltMesh shapes) Drawn(BuildingPlan p)
        {
            BuiltMesh whole = new(), shapes = new();
            new BuildingKit(p, whole, (0, 0, p.Ground)).Whole(shapes);
            return (whole, shapes);
        }

        [Test]
        public void AYurtIsARoundWallUnderACone()
        {
            var plan = Town(new[] { House(Circle(4.8), "yurt") }).Plans.Single();
            var m = Drawn(plan).whole;
            BuiltTests.Sound(m, "the yurt");
            Assert.That(m.Pos.Max(v => v.Y), Is.EqualTo(4.8).Within(0.25), "the lidar has Vail's 4.8 m to the top");
            double Out(Float3 v) => Math.Sqrt(Math.Pow(v.X - 40, 2) + Math.Pow(v.Z - 30, 2));
            foreach (var v in m.Pos.Where(v => v.Y > 0.2 && v.Y < 1.8)) Assert.That(Out(v), Is.EqualTo(4.8).Within(0.3), "a round wall");
            Assert.That(m.Pos.Where(v => v.Y > 4.4).Max(Out), Is.LessThan(1), "a cone comes to a point");
            var solid = new Solids();
            plan.Solid(solid);
            Assert.That(solid.Decks.Single().to, Is.EqualTo(100 + 2.1).Within(1e-9), "solid to the top of its wall");
            Assert.That(Town(new[] { House(Circle(4.8), "yurt", 7, false) }).Plans.Single() is var tall ? tall.Height + tall.Rise : 0,
                Is.EqualTo(7).Within(1e-9), "a height the map gives is the tip's");
        }

        [TestCase(true, 7.8)]
        [TestCase(true, 4)]
        [TestCase(true, 14)]
        [TestCase(false, 6.5)]
        public void AMeasuredRoofIsAsHighAsItWasMeasured(bool guessed, double roof)
        {
            var plan = Town(new[] { House(Rect(0, 0, 24, 15), height: 5.5, guessed: guessed, roof: roof) }).Plans.Single();
            Assert.That(plan.Flat, Is.False);
            Assert.That(plan.Height + plan.Rise, Is.EqualTo(roof).Within(1e-9));
            Assert.That(plan.Height, guessed ? Is.GreaterThanOrEqualTo(3) : Is.EqualTo(5.5));
            var m = Drawn(plan).whole;
            BuiltTests.Sound(m, "the lodge");
            Assert.That(m.Pos.Max(v => v.Y), Is.EqualTo(roof + plan.Dress.Snow).Within(0.02), "its ridge, under its snow");
        }

        /// <summary>the lidar has the tree beside a small hut, and no roof that narrow reaches it</summary>
        [TestCase("yes", true, 14.6)]
        [TestCase("yes", false, 14.6)]
        [TestCase("yurt", true, 14.6)]
        [TestCase("yes", true, double.NaN)]
        public void ARidgeNoRoofCouldReachIsLeftToTheGuess(string kind, bool guessed, double ridge)
        {
            BuildingPlan Hut(double? roof) => Town(new[]
            {
                House(kind == "yurt" ? Circle(3) : Rect(0, 0, 10, 4.7), kind, guessed: guessed, roof: roof),
            }).Plans.Single();
            BuildingPlan plan = Hut(ridge), guess = Hut(null);
            Assert.That(plan.Flat, Is.False);
            Assert.That((plan.Height, plan.Rise), Is.EqualTo((guess.Height, guess.Rise)));
        }

        [Test]
        public void AnAFrameKeepsItsMeasuredRidgeAndClearsARider()
        {
            var plan = Town(new[] { House(Rect(0, 0, 10, 4.7), roof: 7) }).Plans.Single();
            Assert.That(plan.Height + plan.Rise, Is.EqualTo(7).Within(1e-9), "59.6 degrees over its 3 m walls");
            Assert.That(Drawn(plan).whole.Pos.Where(v => v.Z < -0.1).Min(v => v.Y), Is.GreaterThan(2), "its eaves");
        }

        /// <summary>a level roof has no pitch, so any height measured over it stands</summary>
        [TestCase(4.2)]
        [TestCase(30)]
        public void AMeasuredLevelRoofIsTheDeck(double roof)
        {
            var corner = new[] { new[] { 0.0, 0 }, new[] { 20.0, 0 }, new[] { 20.0, 5 }, new[] { 5.0, 5 }, new[] { 5.0, 20 }, new[] { 0.0, 20 } };
            var plan = Town(new[] { House(corner, roof: roof) }).Plans.Single();
            Assert.That((plan.Flat, plan.Height), Is.EqualTo((true, roof)).Within(1e-9));
        }

        static PatioFeature Deck(double? z = 101.5) =>
            new() { Points = Rect(0, 0, 10, 8), ZBase = 99.5, ZMax = 100.5, Z = z };

        [Test]
        public void APatioIsADeckWithTablesClearOfTheWalls()
        {
            var hut = House(Rect(3, 0, 4, 3));
            var town = Town(new[] { hut }, Deck());
            var patio = town.Patios.Single();
            var solid = new Solids();
            patio.Solid(solid);
            Assert.That(solid.Decks.Single().to, Is.EqualTo(101.5), "the rider stands on it");
            Assert.That(patio.Tables, Is.Not.Empty);
            foreach (var (x, y, r, from, to) in solid.Posts)
            {
                Assert.That(x, Is.InRange(r, 10 - r), "a table hangs off the deck");
                Assert.That(y, Is.InRange(r, 8 - r), "a table hangs off the deck");
                Assert.That(from, Is.EqualTo(101.5));
                Assert.That(Sim.Buildings.polyDist(hut.Points, x, y), Is.GreaterThan(r), "a table in the hut");
            }
            Assert.That(Town(Array.Empty<BuildingFeature>(), Deck()).Patios[0].Tables.Count, Is.GreaterThan(patio.Tables.Count));
            var cell = town.Cells().Single();
            BuiltTests.Sound(cell.Mesh, "the cell");
            var alone = new BuiltMesh();
            patio.Draw(alone, (0, 0, 101.5));
            BuiltTests.Sound(alone, "the patio");
            Assert.That(alone.Pos.Max(v => v.Y), Is.EqualTo(0.75).Within(0.01), "a table's height");
            Assert.That(alone.Pos.Where(v => v.Y > 0.01).Max(v => v.X), Is.LessThan(10));
            var sides = Enumerable.Range(0, alone.Pos.Count).Where(i => alone.Pos[i].Y < -1).ToList();
            Assert.That(sides, Has.Count.EqualTo(8));
            foreach (int i in sides)
                Assert.That((alone.Pos[i].X - 5) * alone.Nrm[i].X + (alone.Pos[i].Z - 4) * alone.Nrm[i].Z, Is.GreaterThan(0), "a side faces under the deck");
        }

        [Test]
        public void APatioWithNoBuildingInItsSquareIsDrawnAndOneNotMeasuredLiesOnItsHighestGround()
        {
            var town = Town(Array.Empty<BuildingFeature>(), Deck(null));
            Assert.That(town.Cells().Single().Mesh.Tri, Is.Not.Empty);
            Assert.That(town.Patios.Single().Top, Is.EqualTo(100.5));
        }

        [Test]
        public void ThePacksNewFieldsAreReadAndMayBeMissing()
        {
            var f = JsonConvert.DeserializeObject<Features>(
                "{\"buildings\":[{\"roofHeight\":7.8,\"points\":[]},{\"points\":[]}],\"patios\":[{\"z\":3429.2,\"zMax\":3428.6,\"points\":[[1,2]]}]}");
            Assert.That(f.Buildings.Select(b => b.RoofHeight), Is.EqualTo(new double?[] { 7.8, null }));
            Assert.That((f.Patios.Single().Z, f.Patios.Single().ZMax), Is.EqualTo(((double?)3429.2, 3428.6)));
            Assert.That(JsonConvert.DeserializeObject<Features>("{}").Patios, Is.Empty);
        }
    }
}
