using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>The day's ski lines on a made-up face 2 km wide, level at the top and the bottom, and on Vail where it is there.</summary>
    public class SkiLineTests
    {
        const int Side = 512; // cells of 4 m, round the origin
        const double Edge = Side * SkiLineGround.Res / 2;

        /// <summary>down to the south: level past 600 m either way, 1 in 2.5 between</summary>
        static double Face(double x, double y) => 3000 + 0.4 * Math.Clamp(y, -600, 600);

        static SkiLineGround Ground(Func<double, double, bool> open = null, Func<double, double, double> z = null)
        {
            var ridden = new byte[Side * Side];
            for (int row = 0; row < Side; row++)
                for (int col = 0; col < Side; col++)
                    if (open == null || open(Centre(col), Centre(row))) ridden[row * Side + col] = 200;
            return new SkiLineGround(ReliefMapTests.Set(16, 4, -2048, z ?? Face), -Edge, -Edge, Side, Side, ridden);
        }

        static double Centre(int cell) => (cell + 0.5) * SkiLineGround.Res - Edge;

        static List<SkiLine> Ride(SkiLineGround ground) => SkiLineRider.Day(ground, 880);

        /// <summary>every metre or so of a line, along its arcs</summary>
        static IEnumerable<(double X, double Y)> Along(SkiLine line)
        {
            for (int k = 0; k + 1 < line.Points.Count; k++)
            {
                SkiLinePoint a = line.Points[k], b = line.Points[k + 1];
                double cx = b.X - a.X, cy = b.Y - a.Y, l = Geom2D.Length(cx, cy);
                for (double t = 0; t < 1; t += 0.25)
                {
                    double bow = 4 * a.Bow * t * (1 - t);
                    yield return (a.X + cx * t - cy / l * bow, a.Y + cy * t + cx / l * bow);
                }
            }
        }

        static void NoneOffIt(SkiLineGround ground, List<SkiLine> lines)
        {
            Assert.That(lines, Is.Not.Empty);
            foreach (var line in lines)
                foreach (var (x, y) in Along(line))
                {
                    // the arc between two steps can cut the corner of a cell
                    bool open = false;
                    for (int k = 0; k < 9; k++) open |= ground.Open(x + (k % 3 - 1) * 0.3, y + (k / 3 - 1) * 0.3);
                    Assert.That(open, $"{x:F1}, {y:F1}");
                }
        }

        [Test]
        public void TheyTurnDownTheFaceAndSomeCrossItsTop()
        {
            var lines = Ride(Ground());
            Assert.That(lines.Count(l => l.Traverse), Is.GreaterThan(3));
            foreach (var line in lines)
            {
                double dx = line.Points[^1].X - line.Points[0].X, dy = line.Points[^1].Y - line.Points[0].Y;
                Assert.That(dy, line.Traverse ? Is.LessThan(5) : Is.Negative, "downhill");
                if (line.Traverse) Assert.That(Math.Abs(dx), Is.GreaterThan(3 * -dy), "across the hill");
            }
            var down = lines.Where(l => !l.Traverse && l.Points[0].Y - l.Points[^1].Y > 200).ToList();
            Assert.That(down.Count, Is.GreaterThan(lines.Count / 3), "long ones");
            int turning = 0;
            foreach (var line in down)
            {
                int turns = 0;
                for (int k = 2; k < line.Points.Count; k++)
                    if ((line.Points[k].X - line.Points[k - 1].X) * (line.Points[k - 1].X - line.Points[k - 2].X) < 0) turns++;
                if (turns >= 6) turning++;
            }
            Assert.That(turning, Is.GreaterThan(down.Count * 0.8), "linked turns");
        }

        [Test]
        public void TheEvenGapsOfATextureAreNotThereAndMuchIsUntouched()
        {
            var lines = Ride(Ground());
            var crossings = new List<double>();
            foreach (var line in lines.Where(l => !l.Traverse && l.Rank < 0.4)) // late morning
            {
                int k = line.Points.FindIndex(p => p.Y < 200);
                if (k > 0) crossings.Add(line.Points[k].X);
            }
            crossings.Sort();
            var gaps = crossings.Zip(crossings.Skip(1), (a, b) => b - a).ToList();
            double mean = gaps.Average(), spread = Math.Sqrt(gaps.Average(g => (g - mean) * (g - mean)));
            Assert.That(spread / mean, Is.GreaterThan(0.6), "clusters and gaps");
            Assert.That(gaps.Max(), Is.GreaterThan(80), "a wide untouched one");
        }

        [Test]
        public void TheyStayOnTheOpenSnow()
        {
            var rnd = new Random(4);
            var trees = Enumerable.Range(0, 250).Select(_ => (X: rnd.NextDouble() * 1800 - 900, Y: rnd.NextDouble() * 1100 - 550)).ToList();
            var ground = Ground((x, y) => x < 700 && !trees.Any(t => Geom2D.Length(t.X - x, t.Y - y) < 7));
            var lines = Ride(ground);
            NoneOffIt(ground, lines);
            Assert.That(lines.Max(l => l.Points.Count), Is.GreaterThan(80), "and still get down through the trees");
        }

        [Test]
        public void AHoleInTheHeightsEndsThem()
        {
            var ground = Ground(null, (x, y) => y < 0 ? double.NaN : Face(x, y));
            var lines = Ride(ground);
            Assert.That(lines, Is.Not.Empty);
            foreach (var p in lines.SelectMany(l => l.Points))
            {
                Assert.That(double.IsNaN(p.X + p.Y + p.Bow), Is.False);
                Assert.That(p.Y, Is.GreaterThan(-20));
            }
        }

        [Test]
        public void NoFaceNoLines()
        {
            Assert.That(Ride(Ground((x, y) => false)), Is.Empty);
            Assert.That(Ride(Ground(null, (x, y) => 3000)), Is.Empty);
            Assert.IsNull(SkiLineGrid.Of(new List<SkiLine>()));
        }

        [Test]
        public void TheSameEveryTimeAndTheFirstRiddenFirst()
        {
            List<SkiLine> one = Ride(Ground()), two = Ride(Ground());
            Assert.That(one.SelectMany(l => l.Points), Is.EqualTo(two.SelectMany(l => l.Points)));
            Assert.That(one.Select(l => l.Rank), Is.Ordered.And.All.InRange(0, 1));
            Assert.That(one.Count(l => l.Rank < 1 / 6.5), Is.InRange(one.Count / 20, one.Count / 4), "a handful at 9:30");
        }

        /// <summary>how far the nearest named arc in (x, y)'s cell is, as the shader looks for it</summary>
        static double Nearest(SkiLineGrid grid, double x, double y)
        {
            int col = (int)Math.Floor((x - grid.MinX) / SkiLineGrid.Cell), row = (int)Math.Floor((y - grid.MinY) / SkiLineGrid.Cell);
            double best = double.PositiveInfinity;
            for (int k = 0; k < SkiLineGrid.Runs; k++)
            {
                int run = (int)grid.Cells[(row * grid.Width + col) * SkiLineGrid.Runs + k];
                for (int i = run / 16; i < run / 16 + run % 16; i++)
                {
                    double ax = grid.Points[i * 4] + grid.MinX, ay = grid.Points[i * 4 + 1] + grid.MinY;
                    double bx = grid.Points[i * 4 + 4] + grid.MinX, by = grid.Points[i * 4 + 5] + grid.MinY;
                    double cx = bx - ax, cy = by - ay, l2 = cx * cx + cy * cy;
                    double t = Math.Clamp(((x - ax) * cx + (y - ay) * cy) / l2, 0, 1);
                    best = Math.Min(best, Geom2D.Length(x - ax - cx * t, y - ay - cy * t));
                }
            }
            return best;
        }

        [Test]
        public void EveryCellNearALineNamesIt()
        {
            var lines = Ride(Ground()).Take(20).ToList();
            var grid = SkiLineGrid.Of(lines);
            Assert.AreEqual(0, grid.Dropped, "few enough lines for all of them");
            foreach (var line in lines)
                foreach (var p in line.Points)
                    for (int k = 0; k < 8; k++)
                    {
                        const double off = 4.4; // inside the reach
                        double x = p.X + off * Math.Cos(k * Math.PI / 4), y = p.Y + off * Math.Sin(k * Math.PI / 4);
                        Assert.That(Nearest(grid, x, y), Is.LessThan(off + 1e-3));
                    }
        }

        [Test]
        public void AFullCellKeepsTheFirstRidden()
        {
            SkiLine Straight(double rank)
            {
                var line = new SkiLine(rank, false);
                for (int k = 0; k < 5; k++) line.Points.Add(new SkiLinePoint(k * 4, 100 * rank * 0.01, 0, 1));
                return line;
            }
            var grid = SkiLineGrid.Of(new[] { 0.1, 0.2, 0.3, 0.4, 0.5 }.Select(Straight).ToList());
            Assert.That(grid.Dropped, Is.Positive);
            for (int k = 0; k < grid.Cells.Length; k++)
                if (grid.Cells[k] > 0) Assert.That(grid.Points[(int)grid.Cells[k] / 16 * 4 + 3] % 1, Is.LessThan(0.45));
        }

        [Test]
        public void WithoutHeightsOrAMaskThereIsNoGround()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-lines-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "meta.json"), "{\"slug\":\"bare\",\"zRange\":[0,1],\"terrain\":{}}");
                Assert.IsNull(SkiLineGround.Read(PackReader.Load(dir)));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void OnVailTheyKeepOffTreesRockAndGroomersFromAPackWithNothingLoaded()
        {
            string dir = Path.Combine(Environment.GetEnvironmentVariable("SBA_PACKS") ?? "none", "vail");
            if (!Directory.Exists(dir)) Assert.Ignore("no Vail pack (set SBA_PACKS)");
            var pack = PackReader.Load(dir);
            pack.Cover.Levels[^1].Load(dir);
            var ground = SkiLineGround.Read(pack);
            Assert.AreEqual(0, pack.Mid.LoadedCount, "the ride's own tiles are left alone");
            Assert.IsFalse(pack.Mask.Has(0, 0));
            var lines = Ride(ground);
            NoneOffIt(ground, lines);
            var first = lines.Where(l => l.Rank < 1 / 6.5).SelectMany(l => l.Points).Where(p => p.X > -1500 && p.X < 2700 && p.Y > -1500 && p.Y < 1000);
            Assert.That(first.Count(), Is.GreaterThan(500), "2 km of lines on the bowls by 9:30");
            pack.Mask.LoadAll();
            var s = new double[4];
            foreach (var p in lines.SelectMany(l => l.Points))
            {
                pack.Mask.Sample(p.X, p.Y, s);
                Assert.That(Math.Max(s[0], Math.Max(s[2], s[3])), Is.LessThan(0.26), $"{p.X}, {p.Y}");
            }
            // a full cell leaves out the last ridden, where four are there already: rare until noon
            var morning = SkiLineGrid.Of(lines.Where(l => l.Rank < 0.4).ToList());
            Assert.That(morning.Dropped, Is.LessThan(morning.Cells.Count(c => c > 0) / 50));
        }
    }
}
