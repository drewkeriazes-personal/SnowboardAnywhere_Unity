using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Pack.Tests;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    public class WinterRockMapTests
    {
        const byte All = 255, Fifth = 51;

        /// <summary>a 40 degree face, about half rock by the relief map's rule</summary>
        static readonly double Rise = Math.Tan(40 * Math.PI / 180), Steep = Exposure.Steep(40 * Math.PI / 180, 16);
        static double Face(double x, double y) => 9000 + Rise * y;

        string _dir;
        readonly List<string> _warnings = new List<string>();

        [SetUp]
        public void MakeFolder()
        {
            _dir = Directory.CreateTempSubdirectory("winter-rock").FullName;
            _warnings.Clear();
        }

        [TearDown]
        public void DropFolder() => Directory.Delete(_dir, true);

        /// <summary>the relief map of 16 m heights over a square of tiles x 1,024 m round (0, 0)</summary>
        static ReliefMap Relief(int tiles, Func<double, double, double> z) =>
            ReliefMap.Mid(ReliefMapTests.Set(16, tiles, -512 * tiles, z));

        /// <summary>a square layer round (0, 0), written to disk from the (rock, known) bytes at each cell's centre</summary>
        WinterRockMeta Layer(double res, int cells, Func<double, double, (byte Rock, byte Known)> at)
        {
            var px = new byte[cells * cells * 3];
            double half = cells * res / 2;
            for (int row = 0; row < cells; row++)
                for (int col = 0; col < cells; col++)
                {
                    var (rock, known) = at((col + 0.5) * res - half, half - (row + 0.5) * res);
                    px[(row * cells + col) * 3] = rock;
                    px[(row * cells + col) * 3 + 1] = known;
                }
            File.WriteAllBytes(Path.Combine(_dir, "winter-rock.png"), TestPng.Make(cells, cells, 2, 3, px));
            return new WinterRockMeta { Res = res, MinX = -half, MinY = -half, W = cells, H = cells, File = "winter-rock.png" };
        }

        WinterRockMap Load(WinterRockMeta meta, ReliefMap relief) => WinterRockMap.Load(_dir, meta, relief, _warnings.Add);

        /// <summary>where the cell over (x, y) starts in either map's values</summary>
        static int CellAt(ReliefMap relief, double x, double y) =>
            ((int)Math.Floor((y - relief.MinY) / relief.Res) * relief.Width + (int)Math.Floor((x - relief.MinX) / relief.Res)) * 4;

        /// <summary>the rock as the shader is to work it out, from the mean of <paramref name="cells"/> as a mip holds it</summary>
        static double Rock(ReliefMap relief, WinterRockMap winter, FarRock from, params int[] cells)
        {
            double Mean(float[] values, int channel)
            {
                double sum = 0;
                foreach (int at in cells) sum += values[at + channel];
                return sum / cells.Length;
            }
            var w = WinterRockMap.Weights(from);
            return Mean(relief.Cells, 2) + w.Rock * Mean(winter.Cells, 0)
                + w.Steep * Mean(winter.Cells, 2) + w.Inside * Mean(winter.Cells, 3);
        }

        [Test]
        public void EachSettingMixesItsOwnWay()
        {
            var relief = Relief(8, Face);
            // the west was seen, a fifth of it rock; the east was in shade
            var winter = Load(Layer(16, 512, (x, y) => x < 0 ? (Fifth, All) : ((byte)0, (byte)0)), relief);
            int seen = CellAt(relief, -500, 16), shade = CellAt(relief, 500, 16);
            foreach (var (from, west, east) in new[]
                { (FarRock.Steepness, Steep, Steep), (FarRock.Winter, 0.2, 0.0), (FarRock.Both, 0.2, Steep) })
            {
                Assert.AreEqual(west, Rock(relief, winter, from, seen), 1e-3, $"{from}, seen");
                Assert.AreEqual(east, Rock(relief, winter, from, shade), 1e-3, $"{from}, in shade");
            }
            double SummerRockLeft(FarRock from, int at) => 1 + WinterRockMap.Weights(from).Known * winter.Cells[at + 1];
            Assert.AreEqual(1, SummerRockLeft(FarRock.Steepness, seen), 1e-6);
            Assert.AreEqual(0, SummerRockLeft(FarRock.Winter, seen), 1e-6);
            Assert.AreEqual(0, SummerRockLeft(FarRock.Both, seen), 1e-6);
            Assert.AreEqual(1, SummerRockLeft(FarRock.Both, shade), 1e-6, "nothing seen there, so it stays");
            CollectionAssert.IsEmpty(_warnings);
        }

        [Test]
        public void MixingHoldsWhenCellsAreAveraged()
        {
            // steep north of the origin and flat south of it; only the flat half was seen, a fifth of it rock
            var relief = Relief(8, (x, y) => 2000 + Rise * Math.Max(0, y));
            var winter = Load(Layer(16, 512, (x, y) => y < 0 ? (Fifth, All) : ((byte)0, (byte)0)), relief);
            double rock = Rock(relief, winter, FarRock.Both, CellAt(relief, 16, -200), CellAt(relief, 16, 200));
            Assert.AreEqual((0.2 + Steep) / 2, rock, 1e-3, "each half as it is on its own");
        }

        [Test]
        public void ACellHalfInShadeIsWithinAQuarter()
        {
            // a step on a cell's west edge: the 16 m beside it are all rock, the rest of the cell flat
            var relief = Relief(4, (x, y) => x > 0 ? 1530 : 1500);
            int at = CellAt(relief, 16, 16);
            WinterRockMap Snow(byte onTheCliff, byte elsewhere) =>
                Load(Layer(16, 256, (x, y) => ((byte)0, x > 0 && x < 16 ? onTheCliff : elsewhere)), relief);
            Assert.AreEqual(0.5, Rock(relief, Snow(0, All), FarRock.Both, at), 0.25 + 1e-6, "cliff in shade: half the cell is right");
            Assert.AreEqual(0, Rock(relief, Snow(All, 0), FarRock.Both, at), 0.25 + 1e-6, "cliff seen white: none is right");
        }

        [Test]
        public void TheLayerEasesOutToSteepness()
        {
            // 8 km of heights with 5 km of layer in the middle, all of it seen and all snow
            var relief = Relief(8, Face);
            var winter = Load(Layer(10, 500, (x, y) => ((byte)0, All)), relief);
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                foreach (var from in new[] { FarRock.Winter, FarRock.Both })
                {
                    double last = 0;
                    for (double away = 16; away < 4000; away += relief.Res)
                    {
                        // 1 m to the side, off the line between two cells
                        int at = CellAt(relief, dx * away + dy * dy, dy * away + dx * dx);
                        double share = Rock(relief, winter, from, at) / relief.Cells[at + 2];
                        string where = $"{from}, {dx}, {dy}, {away} m out";
                        if (away < 450) Assert.AreEqual(0, share, 1e-5, where);
                        if (away > 2550) Assert.AreEqual(1, share, 1e-5, where);
                        Assert.Less(Math.Abs(share - last), 1.5 * relief.Res / ReliefMap.EdgeM, where);
                        last = share;
                    }
                }
        }

        [Test]
        public void HolesInTheHeightsHoldForTheLayerToo()
        {
            var relief = Relief(4, (x, y) => x == 8 && y == 8 ? double.NaN : Face(x, y));
            var winter = Load(Layer(16, 256, (x, y) => (All, All)), relief);
            int hole = CellAt(relief, 16, 16);
            Assert.AreEqual(0.25, relief.Cells[hole + 3], 1e-6, "one of its four samples has all it needs");
            Assert.Greater(relief.Cells[hole + 2], 0, "and that one is part rock");
            Assert.AreEqual(0.25, Rock(relief, winter, FarRock.Winter, hole), 1e-6, "rock on the quarter there is, no steepness");
            Assert.AreEqual(0.25, Rock(relief, winter, FarRock.Both, hole), 1e-6, "and none counted twice");
            for (int at = 0; at < relief.Cells.Length; at += 4)
                Assert.LessOrEqual(Rock(relief, winter, FarRock.Both, at), relief.Cells[at + 3] + 1e-6, $"cell {at / 4}");
            CollectionAssert.DoesNotContain(winter.Cells, float.NaN);
        }

        [Test]
        public void NoLayerNoMap()
        {
            Assert.IsNull(Load(null, Relief(4, Face)), "a pack without it");
            Assert.IsNull(Load(new WinterRockMeta(), null), "no mid heights");
            CollectionAssert.IsEmpty(_warnings, "neither is a fault");
        }

        [Test]
        public void ABrokenLayerWarnsAndLeavesSteepness()
        {
            var relief = Relief(4, Face);
            var good = Layer(16, 256, (x, y) => ((byte)0, All));
            Assert.IsNotNull(Load(good, relief));
            string path = Path.Combine(_dir, good.File);
            byte[] png = File.ReadAllBytes(path);
            void Broken(string what, WinterRockMeta meta)
            {
                _warnings.Clear();
                Assert.IsNull(Load(meta, relief), what);
                Assert.AreEqual(1, _warnings.Count, what);
            }
            Broken("another size", new WinterRockMeta { Res = 16, W = 128, H = 256, File = good.File });
            Broken("no cell size", new WinterRockMeta { W = 256, H = 256, File = good.File });
            Broken("no file name", new WinterRockMeta { Res = 16, W = 256, H = 256 });
            File.WriteAllBytes(path, png[..(png.Length / 2)]);
            Broken("cut off", good);
            File.WriteAllText(path, "not a PNG");
            Broken("not a PNG", good);
            File.WriteAllBytes(path, new byte[0]);
            Broken("empty", good);
            File.Delete(path);
            Broken("missing", good);
        }

        [TestCase("steepness", FarRock.Steepness)]
        [TestCase("Winter", FarRock.Winter)]
        [TestCase("both", FarRock.Both)]
        [TestCase("7", FarRock.Both)]
        [TestCase("rocks", FarRock.Both)]
        [TestCase(null, FarRock.Both)]
        public void ReadsTheSwitch(string word, FarRock from) => Assert.AreEqual(from, WinterRockMap.Parse(word));
    }
}
