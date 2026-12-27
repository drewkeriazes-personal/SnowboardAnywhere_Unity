using System;
using System.IO;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    public class WinterRockTests
    {
        string _dir;

        [SetUp]
        public void MakeFolder() => _dir = Directory.CreateTempSubdirectory("winter-rock").FullName;

        [TearDown]
        public void DropFolder() => Directory.Delete(_dir, true);

        /// <summary>the meta entry as the pipeline writes it, floats and the keys the game skips included</summary>
        static WinterRockMeta Frame(int w, int h, string res = "10.0") => PackMeta.Parse("{\"zRange\": [0, 1], \"winterRock\": " +
            $"{{\"res\": {res}, \"minX\": -20.0, \"minY\": 100.0, \"w\": {w}, \"h\": {h}, \"file\": \"winter-rock.png\", " +
            "\"dates\": [\"2022-03-27\"]}}").WinterRock;

        WinterRock Load(WinterRockMeta meta, params byte[] rgb)
        {
            File.WriteAllBytes(Path.Combine(_dir, "winter-rock.png"), TestPng.Make(2, 2, 2, 3, rgb));
            return WinterRock.Load(_dir, meta);
        }

        static (double Rock, double Known) Average(WinterRock layer, double x, double y, double size)
        {
            layer.Average(x, y, size, out double rock, out double known);
            return (Math.Round(rock, 9), Math.Round(known, 9));
        }

        /// <summary>north row: a fifth rock, unknown; south row: snow, all rock</summary>
        static readonly byte[] Four = { 51, 255, 0, 0, 0, 0, 0, 255, 0, 255, 255, 0 };

        [Test]
        public void ReadsTheLayerNorthRowFirstAndLinear()
        {
            var layer = Load(Frame(2, 2), Four);
            Assert.That(Average(layer, -20, 110, 10), Is.EqualTo((0.2, 1.0)), "north-west: 51 is a fifth, with no sRGB curve");
            Assert.That(Average(layer, -10, 110, 10), Is.EqualTo((0.0, 0.0)), "north-east");
            Assert.That(Average(layer, -20, 100, 10), Is.EqualTo((0.0, 1.0)), "south-west");
            Assert.That(Average(layer, -10, 100, 10), Is.EqualTo((1.0, 1.0)), "south-east");
        }

        [Test]
        public void AveragesByOverlap()
        {
            var layer = Load(Frame(2, 2), Four);
            Assert.That(Average(layer, -20, 100, 20), Is.EqualTo((0.3, 0.75)), "all four");
            // 16 m from the south-west corner: 10 m of the first column and row, 6 m of the next
            double northWest = 60 / 256.0, southEast = 60 / 256.0, southWest = 100 / 256.0;
            Assert.That(Average(layer, -20, 100, 16), Is.EqualTo((Math.Round(0.2 * northWest + southEast, 9),
                Math.Round(northWest + southEast + southWest, 9))));
            Assert.That(Average(layer, -15, 105, 5), Is.EqualTo((0.0, 1.0)), "inside one cell");
            Assert.That(Average(layer, -5, 95, 10), Is.EqualTo((0.25, 0.25)), "three quarters past the corner");
            Assert.That(Average(layer, 500, 500, 32), Is.EqualTo((0.0, 0.0)), "clear of it");
        }

        [Test]
        public void RockIsNeverMoreThanKnown()
        {
            var layer = Load(Frame(2, 2), 255, 0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0);
            Assert.That(Average(layer, -20, 100, 20), Is.EqualTo((0.0, 0.0)));
        }

        [Test]
        public void AFrameThatDoesNotFitThrows()
        {
            var e = Assert.Throws<InvalidDataException>(() => Load(Frame(3, 2), Four));
            Assert.That(e.Message, Does.Contain("2 x 2").And.Contain("3 x 2"));
            foreach (string res in new[] { "0", "-10", "NaN", "Infinity" })
                Assert.Throws<InvalidDataException>(() => Load(Frame(2, 2, res), Four), res);
        }

        [Test]
        public void APackWithoutTheKeyHasNone()
        {
            Assert.That(PackMeta.Parse("{\"zRange\": [0, 1]}").WinterRock, Is.Null);
            Assert.That(PackMeta.Parse("{\"zRange\": [0, 1], \"winterRock\": null}").WinterRock, Is.Null);
        }
    }
}
