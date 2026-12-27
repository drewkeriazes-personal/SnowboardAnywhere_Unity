using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    public class ReliefMapTests
    {
        const double Degree = Math.PI / 180;
        const int Tile = 64;

        /// <summary>a square height set from the height at each sample's centre, its south-west corner at (min, min)</summary>
        internal static HeightSet Set(double res, int tiles, double min, Func<double, double, double> z)
        {
            double max = min + res * Tile * tiles;
            var set = new HeightSet("none", new GridMeta
            {
                Res = res, TileSize = Tile, TilesX = tiles, TilesY = tiles, MinX = min, MinY = min, MaxX = max, MaxY = max,
            });
            for (int ty = 0; ty < tiles; ty++)
                for (int tx = 0; tx < tiles; tx++)
                {
                    var data = new float[Tile * Tile];
                    for (int row = 0; row < Tile; row++) // a tile's first row is its north one
                    {
                        double y = min + ((ty + 1) * Tile - row - 0.5) * res;
                        for (int col = 0; col < Tile; col++)
                            data[row * Tile + col] = (float)z(min + (tx * Tile + col + 0.5) * res, y);
                    }
                    set.SetTile(tx, ty, data);
                }
            return set;
        }

        /// <summary>4,096 m of 16 m heights, so 128 x 128 cells of 32 m</summary>
        static ReliefMap Mid(Func<double, double, double> z) => ReliefMap.Mid(Set(16, 4, -2048, z));

        /// <summary>the cell over (x, y), its values as they are before the known share is multiplied in</summary>
        static (double East, double North, double Rock, double Known) At(ReliefMap map, double x, double y)
        {
            int col = (int)Math.Floor((x - map.MinX) / map.Res), row = (int)Math.Floor((y - map.MinY) / map.Res);
            int at = (row * map.Width + col) * ReliefMap.Channels;
            double known = map.Cells[at + 3];
            return (map.Cells[at] / known, map.Cells[at + 1] / known, map.Cells[at + 2] / known, known);
        }

        /// <summary>a face rising toward uphill (degrees from north), ribs 160 m apart running down it, one through (0, 0)</summary>
        static Func<double, double, double> RibbedFace(double pitch, double uphill)
        {
            double ux = Math.Sin(uphill * Degree), uy = Math.Cos(uphill * Degree), rise = Math.Tan(pitch * Degree);
            return (x, y) => 2000 + rise * (x * ux + y * uy) + 8 * Math.Cos(2 * Math.PI * (x * uy - y * ux) / 160);
        }

        // the copy, for a set with tiles still on disk, is in TerrainReliefTests (edit mode), which has a pack to read
        [Test]
        public void ASetWithNothingLeftToReadIsUsedAsItIs()
        {
            var loaded = Set(16, 1, 0, (x, y) => 0);
            Assert.AreSame(loaded, ReliefMap.Whole(loaded));
            Assert.IsNull(ReliefMap.Whole(null));
        }

        [Test]
        public void SlopesFallAwayFromAnOffCentreTop()
        {
            const double X = 600, Y = -400, D = 480;
            var map = Mid((x, y) => 2000 - 0.3 * Geom2D.Length(x - X, y - Y));
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var c = At(map, X + dx * D, Y + dy * D);
                Assert.AreEqual(-0.3 * dx, c.East, 0.02, $"{dx}, {dy}");
                Assert.AreEqual(-0.3 * dy, c.North, 0.02, $"{dx}, {dy}");
            }
        }

        [Test]
        public void RockRibsStandBetweenSnowGullies([Values(0, 45, 90, 200)] double uphill)
        {
            var map = Mid(RibbedFace(40, uphill));
            double ux = Math.Sin(uphill * Degree), uy = Math.Cos(uphill * Degree);
            for (double along = -800; along <= 800; along += 40)
                for (int rib = -4; rib <= 4; rib++)
                {
                    double Rock(double across) => At(map, along * ux + across * uy, along * uy - across * ux).Rock;
                    Assert.Greater(Rock(rib * 160), 0.9, $"rib {rib}, {along} m up the face");
                    Assert.Less(Rock(rib * 160 + 80), 0.25, $"the gully beside it, {along} m up the face");
                }
        }

        [Test]
        public void GentleGroundStaysWhite()
        {
            var ribbed = Mid(RibbedFace(20, 0));
            var dome = Mid((x, y) => 3600 - (x * x + y * y) / 3000); // 25 degrees at 700 m out
            var flat = Mid((x, y) => 300);
            for (double x = -400; x <= 400; x += 32)
                for (double y = -400; y <= 400; y += 32)
                {
                    Assert.AreEqual(0, At(ribbed, x, y).Rock, $"ribs {x}, {y}");
                    Assert.AreEqual(0, At(dome, x, y).Rock, $"dome {x}, {y}");
                    Assert.AreEqual(0, At(flat, x, y).Rock, $"flat {x}, {y}");
                }
        }

        [Test]
        public void ACliffThinnerThanACellStillCounts()
        {
            // the step is on the line between two cells: the sample above it is rock, the rest of that cell flat
            var c = At(Mid((x, y) => x > 0 ? 1530 : 1500), 16, 16);
            Assert.AreEqual(0.5, c.Rock, 1e-6, "half the cell");
            Assert.AreEqual(0, Exposure.Steep(Math.Atan(c.East), 16), "its mean slope says none");
        }

        [Test]
        public void SmallBumpsUpHighStayWhite()
        {
            // 5 m bumps 96 m apart: the terrain's swept ridge rule takes these for ridge tops
            var map = Mid((x, y) => 3700 + 5 * Math.Cos(2 * Math.PI * x / 96) * Math.Cos(2 * Math.PI * y / 96));
            for (double x = -96; x <= 96; x += 32)
                for (double y = -96; y <= 96; y += 32) Assert.AreEqual(0, At(map, x, y).Rock, $"{x}, {y}");
        }

        [Test]
        public void AHoleIsLeftOutAndMakesNoCliff()
        {
            // one sample gone near the middle, and the south-west tile (up to -1,024 m)
            var set = Set(16, 4, -2048, (x, y) => x == 8 && y == 8 ? double.NaN : 1500 + 0.1 * x);
            set.SetTile(0, 0, null);
            var map = ReliefMap.Mid(set);
            for (double x = map.MinX + map.Res / 2; x < -map.MinX; x += map.Res)
                for (double y = map.MinY + map.Res / 2; y < -map.MinY; y += map.Res)
                {
                    var c = At(map, x, y);
                    if (c.Known == 0) continue;
                    Assert.AreEqual(0.1, c.East, 1e-4, $"{x}, {y}");
                    Assert.AreEqual(0, c.Rock, $"{x}, {y}");
                }
            CollectionAssert.DoesNotContain(map.Cells, float.NaN);
            Assert.AreEqual(0.25, At(map, 16, 16).Known, 1e-6, "one of its four samples has all it needs");
            Assert.AreEqual(61 * map.Res / ReliefMap.EdgeM, At(map, 16, -80).Known, 1e-6, "out of the hole's reach, 61 cells in");
            Assert.AreEqual(0, At(map, -1500, -1500).Known, "the missing tile");
            Assert.Greater(At(map, -1500, 1500).Known, 0, "its mirror image");
        }

        [Test]
        public void TheMapEasesOutTowardItsLastHeights([Values(4, 5)] int tiles)
        {
            // five tiles reach past the last heights, at 2,048 m
            const double Edge = 2048;
            var map = ReliefMap.Mid(Set(16, tiles, -Edge, (x, y) => x > Edge || y > Edge ? double.NaN : 1500 + 0.1 * x));
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                double Known(double metres)
                {
                    double d = Edge - map.Res / 2 - metres; // from the outermost cell's centre
                    return At(map, dx * d + 1, dy * d + 1).Known;
                }
                Assert.AreEqual(0, Known(0), $"{dx}, {dy}");
                Assert.AreEqual(992 / ReliefMap.EdgeM, Known(992), 1e-6, $"{dx}, {dy}");
                Assert.AreEqual(1, Known(2016), 1e-6, $"{dx}, {dy}");
            }
        }

        /// <summary>262 km of 128 m heights from -100 km, ending at <paramref name="last"/>, falling from an off-centre top</summary>
        static ReliefMap Far(double last, double topX, double topY) => ReliefMap.Far(Set(128, 32, -100000, (x, y) =>
            x > last || y > last ? double.NaN : 9000 - 0.1 * Geom2D.Length(x - topX, y - topY)));

        [Test]
        public void TheFarMapIsRoundTheResort()
        {
            const double X = 9000, Y = -20000;
            var map = Far(100000, X, Y);
            // the samples' grid puts it within one of them of the origin
            Assert.AreEqual((1024, 1024, 128.0, -65568.0, -65568.0), (map.Width, map.Height, map.Res, map.MinX, map.MinY));
            Assert.AreEqual(-0.1, At(map, X + 4000, Y).East, 0.005);
            Assert.AreEqual(0.1, At(map, X, Y - 4000).North, 0.005);
        }

        [Test]
        public void TheFarMapMovesOverToStayOnItsHeights()
        {
            var map = Far(40000, 0, 0);
            Assert.AreEqual((1024, 1024), (map.Width, map.Height));
            Assert.AreEqual(40000, map.MinX + map.Width * map.Res, map.Res);
            Assert.AreEqual(1, At(map, 37000, 37000).Known, 1e-6, "whole 2 km inside the last heights");
        }

        [Test]
        public void FarRockTellsRibsFromGulliesToo()
        {
            // a 36 degree face looking south, ribs 512 m apart, one through x = 64
            double rise = Math.Tan(36 * Degree);
            var map = ReliefMap.Far(Set(128, 4, -16384, (x, y) => 2000 + rise * y + 40 * Math.Cos(2 * Math.PI * (x - 64) / 512)));
            for (double y = -8000; y <= 8000; y += 500)
            {
                Assert.Greater(At(map, 64, y).Rock, 0.9, $"rib, {y}");
                Assert.Less(At(map, 320, y).Rock, 0.1, $"gully, {y}");
            }
        }

        [Test]
        public void EachMapStartsItsRockAtItsOwnSpacingsAngle()
        {
            double Face(double x, double y) => 2000 + Math.Tan(36 * Degree) * y;
            double mid = At(Mid(Face), 16, 16).Rock, far = At(ReliefMap.Far(Set(128, 4, -16384, Face)), 64, 64).Rock;
            Assert.AreEqual(Exposure.Steep(36 * Degree, 16), mid, 1e-3);
            Assert.AreEqual(Exposure.Steep(36 * Degree, 128), far, 1e-3);
            Assert.Greater(far, mid + 0.3, "128 m slopes come out gentler than the ground's");
        }

        [Test]
        public void NoHeightsNoMap()
        {
            Assert.IsNull(ReliefMap.Mid(null));
            Assert.IsNull(ReliefMap.Far(null));
            Assert.IsNull(ReliefMap.Mid(Set(16, 2, -1024, (x, y) => double.NaN)), "tiles with nothing in them");
        }
    }
}
