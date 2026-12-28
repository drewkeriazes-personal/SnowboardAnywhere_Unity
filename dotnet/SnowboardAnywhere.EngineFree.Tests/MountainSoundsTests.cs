using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>Which buildings sound like a lodge and from where (<see cref="LodgeSounds"/>), and which of the crowd is heard
    /// going by (<see cref="CrowdSounds"/>).</summary>
    public sealed class MountainSoundsTests
    {
        const double Noon = 40, Night = -20;

        static WorldSound World(V3 ear)
        {
            var noise = new Rng(3);
            var clip = new WindClip(Enumerable.Range(0, 96000).Select(_ => (float)noise.next() - 0.5f).ToArray(), 1, 48000);
            var world = new WorldSound(48000, new WorldTakes(_ => new[] { clip, clip }), 1);
            world.Listen(new Ear(ear, new V3(0, 1, 0), new V3(0, 0, 1)));
            return world;
        }

        /// <summary>the sound's level, both sides, once it is up</summary>
        static (double left, double right) Heard(WorldSound world, Action ask)
        {
            float[] left = new float[800], right = new float[800];
            double l = 0, r = 0;
            for (int f = 0; f < 120; f++)
            {
                ask();
                world.Step();
                Array.Clear(left, 0, 800);
                Array.Clear(right, 0, 800);
                world.Render(left, right, 800);
                if (f < 30) continue;
                l += left.Sum(x => x * x);
                r += right.Sum(x => x * x);
            }
            return (Math.Sqrt(l), Math.Sqrt(r));
        }

        /// <summary>a building `size` m square with its corner at (x, y)</summary>
        static BuildingFeature Building(string name, double x, double y, double size = 30, string kind = "yes") => new BuildingFeature
        {
            Name = name, Kind = kind, ZBase = 3000,
            Points = new[] { new[] { x, y }, new[] { x + size, y }, new[] { x + size, y + size }, new[] { x, y + size } },
        };

        /// <summary>a run along y -10 and a lift's bottom at (0, 60)</summary>
        static LodgeSounds Lodges(params BuildingFeature[] buildings)
        {
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "Home", Points = new[] { new[] { -1000.0, -10, 3000 }, new[] { 1000.0, -10, 2990 } } });
            f.Lifts.Add(new LiftFeature { Name = "One", Stations = new[] { new[] { 0.0, 60, 3000 }, new[] { 0.0, 1500, 3400 } } });
            f.Buildings.AddRange(buildings);
            return new LodgeSounds(f);
        }

        [Test]
        public void ALodgeSoundsFromTheWallThatFacesTheRun()
        {
            var at = Lodges(Building("Lodge", 0, 0)).Terraces.Single();
            Assert.That((at.x, at.y, at.z), Is.EqualTo((15.0, 0.0, 3002.0)));
        }

        [TestCase(null, "yes", 0, 30)] // nameless
        [TestCase("Condos", "apartments", 0, 30)]
        [TestCase("Barn", "garage", 0, 30)]
        [TestCase("Chair One", "roof", 0, 30)]
        [TestCase("Ticket window", "yes", 0, 10)]
        [TestCase("Across town", "yes", 400, 30)] // no lift
        public void NotEveryBuildingIsALodge(string name, string kind, double x, double size) =>
            Assert.That(Lodges(Building(name, x, 0, size, kind)).Terraces, Is.Empty);

        [Test]
        public void ALodgeAwayFromTheRunsIsNone() => Assert.That(Lodges(Building("Hotel", 0, 100)).Terraces, Is.Empty);

        [Test]
        public void ABrokenBuildingIsSkipped()
        {
            var flat = Building("Flat", 0, 0);
            flat.Points = new[] { new[] { 0.0, 0 }, new[] { 50.0, 0 } };
            var none = Building("None", 0, 0);
            none.Points = null;
            Assert.That(Lodges(flat, none, Building("Lodge", 0, 0)).Terraces, Has.Count.EqualTo(1));
        }

        [Test]
        public void OfTwoSideBySideTheLargerIsTheLodge()
        {
            var at = Lodges(Building("Small", -60, 0, 25), Building("Large", 0, 0, 40)).Terraces.Single();
            Assert.That(at.x, Is.EqualTo(20));
        }

        [Test]
        public void ALodgeIsHeardFromItsSideAndGoesInAtNight()
        {
            var lodge = Lodges(Building("Lodge", 0, 0));
            (double left, double right) At(V3 ear, double sun, double storm = 0)
            {
                var world = World(ear);
                return Heard(world, () => lodge.Step(sun, storm, world));
            }
            var beside = new V3(-15, -8, 3002);
            var (left, right) = At(beside, Noon);
            Assert.That(right, Is.GreaterThan(2 * left), "it is to the east, facing north");
            Assert.That(At(beside, Night).right, Is.InRange(0.2 * right, 0.7 * right));
            Assert.That(At(beside, Noon, storm: 1).right, Is.InRange(0.2 * right, 0.75 * right));
            Assert.That(At(new V3(-250, -8, 3002), Noon).right, Is.Zero, "out of reach");
        }

        [TestCase("vail", "Mid-Vail")] [TestCase("vail", "Two Elk Lodge")] [TestCase("vail", "Golden Peak Lodge")]
        [TestCase("breckenridge", "One Ski Hill Place")] [TestCase("bigsky", "The Huntley Lodge")]
        public void TheRealLodgesAreFound(string pack, string name)
        {
            var f = Features.Parse(File.ReadAllText(Path.Combine(Repo.PackDir(pack), "features.json")));
            var found = new LodgeSounds(f).Terraces;
            Assert.That(found.Count, Is.InRange(3, 15), "a place here and there, not a town");
            var lodge = f.Buildings.First(b => b.Name == name);
            Assert.That(found.Any(t => SnowboardAnywhere.Sim.Buildings.polyDist(lodge.Points, t.x, t.y) < 1), name);
        }

        [Test]
        public void APackWithNoBuildingsHasNoLodge()
        {
            var lodges = new LodgeSounds(new Features());
            Assert.That(lodges.Terraces, Is.Empty);
            var world = World(default);
            lodges.Step(Noon, 0, world);
            world.Step();
            Assert.That(world.Loudest, Is.Zero);
        }

        static CrowdRider Rider(int id, double x, double y, double speed = 9) =>
            new CrowdRider { Id = id, X = x, Y = y, Z = 0, Speed = speed, LeanMax = 0.5, Skis = true };

        static (double left, double right) Passing(params CrowdRider[] riders)
        {
            var world = World(default);
            var sounds = new CrowdSounds();
            return Heard(world, () => sounds.Step(riders, world));
        }

        [Test]
        public void ARiderIsHeardGoingByOnItsSide()
        {
            var (left, right) = Passing(Rider(0, 5, 0));
            Assert.That(right, Is.GreaterThan(1.2 * left).And.GreaterThan(1e-2));
            Assert.That(Passing(Rider(0, 5, 0, speed: 3)).right, Is.LessThan(right / 2), "slower is quieter");
            Assert.That(Passing(Rider(0, 60, 0)).right, Is.Zero, "too far");
        }

        [Test]
        public void ARiderWhoStandsOrIsNotDrawnIsSilent()
        {
            var standing = Rider(0, 5, 0);
            standing.State = CrowdState.Stand;
            var gone = Rider(1, 5, 0);
            gone.Z = double.NaN;
            Assert.That(Passing(standing, gone, Rider(2, 5, 0, speed: 0)).right, Is.Zero);
            Assert.That(Passing(standing, gone, Rider(2, 5, 0)).right, Is.GreaterThan(1e-2), "and they do not take a mover's place");
            Assert.That(Passing().right, Is.Zero, "other riders off");
        }

        [Test]
        public void OfABusyRunTheTwoNearestAreHeard()
        {
            var near = new[] { Rider(0, 5, 0), Rider(1, 0, 9) };
            var far = Enumerable.Range(2, 60).Select(i => Rider(i, 10 + i % 7, 10 + i % 5));
            var (_, two) = Passing(near);
            Assert.That(Passing(far.Concat(near).ToArray()).right, Is.EqualTo(two).Within(5).Percent);
        }
    }
}
