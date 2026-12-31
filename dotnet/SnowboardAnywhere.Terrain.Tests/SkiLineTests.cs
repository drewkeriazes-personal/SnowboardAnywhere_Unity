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
        const double Morning = 0.284; // the share ridden by 9:30
        const double Edge = Side * SkiLineGround.Res / 2;

        /// <summary>down to the south: level past 600 m either way, 1 in 2.5 between</summary>
        static double Face(double x, double y) => 3000 + 0.4 * Math.Clamp(y, -600, 600);

        static SkiLineGround Ground(Func<double, double, bool> open = null, Func<double, double, double> z = null,
            Func<double, double, bool> groomed = null, Func<double, double, bool> wood = null)
        {
            var ridden = new byte[Side * Side];
            for (int row = 0; row < Side; row++)
                for (int col = 0; col < Side; col++)
                    if (wood?.Invoke(Centre(col), Centre(row)) == true) ridden[row * Side + col] = 2;
                    else if (open == null || open(Centre(col), Centre(row)))
                        ridden[row * Side + col] = (byte)(groomed?.Invoke(Centre(col), Centre(row)) == true ? 1 : 200);
            return new SkiLineGround(ReliefMapTests.Set(16, 4, -2048, z ?? Face), -Edge, -Edge, Side, Side, ridden);
        }

        static double Centre(int cell) => (cell + 0.5) * SkiLineGround.Res - Edge;

        static List<SkiLine> Ride(SkiLineGround ground) => SkiLineRider.Day(ground);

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
                    if (AtAWood(line, x, y)) continue;
                    // the arc between two steps can cut the corner of a cell
                    bool open = false;
                    for (int k = 0; k < 9; k++) open |= ground.Rideable(x + (k % 3 - 1) * 0.5, y + (k / 3 - 1) * 0.5);
                    Assert.That(open, $"{x:F1}, {y:F1}");
                }
        }

        /// <summary>within a few steps of an end that is in the trees</summary>
        static bool AtAWood(SkiLine line, double x, double y) =>
            line.From == SkiLineMeets.Trees && Far(line.Points[0], x, y) < 13 ||
            line.To == SkiLineMeets.Trees && Far(line.Points[^1], x, y) < 6;

        static double Far(SkiLinePoint p, double x, double y) => Geom2D.Length(p.X - x, p.Y - y);

        /// <summary>one track from end to end: no step longer than an arc, and a rider's width all the way but where it is lost</summary>
        static void NoHole(SkiLine line)
        {
            for (int k = 0; k + 1 < line.Points.Count; k++)
            {
                string at = $"{line.From} to {line.To}, point {k}";
                Assert.That(Far(line.Points[k], line.Points[k + 1].X, line.Points[k + 1].Y), Is.InRange(2, 5), at);
                bool comesIn = line.From == SkiLineMeets.Ridge && k < 3;
                bool isLost = (line.To == SkiLineMeets.Flat || line.To == SkiLineMeets.Groomer) && k > line.Points.Count - 4;
                if (!comesIn && !isLost) Assert.That(line.Points[k].Width, Is.GreaterThanOrEqualTo(1), at);
            }
        }

        /// <summary>each end is on what it says it is on</summary>
        static void BothEndsTouch(SkiLineGround ground, List<SkiLine> lines)
        {
            var points = new Dictionary<(float, float), List<SkiLine>>();
            foreach (var line in lines)
                foreach (var p in line.Points)
                {
                    if (!points.TryGetValue((p.X, p.Y), out var there)) points[(p.X, p.Y)] = there = new List<SkiLine>();
                    there.Add(line);
                }
            foreach (var line in lines)
            {
                SkiLinePoint first = line.Points[0], last = line.Points[^1];
                string at = $"{(line.Traverse ? "traverse" : "line")} {line.Rank:F3}, {first.X:F0} {first.Y:F0} to {last.X:F0} {last.Y:F0}";
                // a line he drops in from, or runs into, is there before he is, and goes on
                bool Meets(SkiLinePoint p, bool top) => points[(p.X, p.Y)].Any(o => o != line && o.Traverse == top && o.Rank <= line.Rank);
                bool Groomed(SkiLinePoint p) => ground.Rideable(p.X, p.Y) && !ground.Open(p.X, p.Y);
                double Rise(double metres)
                {
                    // uphill from the first point, the way he came down
                    SkiLinePoint next = line.Points[1];
                    double dx = first.X - next.X, dy = first.Y - next.Y, l = Geom2D.Length(dx, dy);
                    if (line.Traverse)
                    {
                        ground.Fall(first.X, first.Y, out dx, out dy);
                        dx = -dx; dy = -dy;
                        l = Geom2D.Length(dx, dy);
                        if (l == 0) return 0; // level all round
                    }
                    ground.Fall(first.X + dx / l * metres, first.Y + dy / l * metres, out double e, out double n);
                    return -(e * dx + n * dy) / l;
                }
                Assert.That(line.From switch
                {
                    SkiLineMeets.Line => !line.Traverse && Meets(first, true),
                    SkiLineMeets.Groomer => Groomed(first),
                    SkiLineMeets.Trees => ground.InWood(first.X, first.Y),
                    SkiLineMeets.Ridge => Rise(15) < 0.12 && Rise(30) < 0.12,
                    _ => false
                }, $"starts on {line.From}: {at}");
                Assert.That(line.To switch
                {
                    // a traverse turns down with its last rider
                    SkiLineMeets.Line => line.Traverse
                        ? lines.Any(o => !o.Traverse && o.From == SkiLineMeets.Line && Far(o.Points[0], last.X, last.Y) == 0)
                        : Meets(last, false),
                    SkiLineMeets.Groomer => Groomed(last),
                    SkiLineMeets.Trees => ground.InWood(last.X, last.Y),
                    SkiLineMeets.Flat => ground.Fall(last.X, last.Y, out double e, out double n) && Geom2D.Length(e, n) < 0.11,
                    _ => false
                }, $"ends on {line.To}: {at}");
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
                if (line.Traverse) Assert.That(Math.Abs(dx), Is.GreaterThan((line.Points.Count > 25 ? 2 : 1) * -dy), "across the hill");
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
        public void TheyDropInHereAndThereAlongATraverse()
        {
            var lines = Ride(Ground());
            var gaps = new List<int>(); // in points, 4 m apart
            foreach (var top in lines.Where(l => l.Traverse))
            {
                var at = lines.Where(l => !l.Traverse).Select(l => top.Points.FindIndex(p =>
                    Geom2D.Length(p.X - l.Points[0].X, p.Y - l.Points[0].Y) < 1.1)).Where(k => k >= 0).OrderBy(k => k).ToList();
                gaps.AddRange(at.Zip(at.Skip(1), (a, b) => b - a));
            }
            Assert.That(gaps.Count(g => g <= 6), Is.GreaterThan(gaps.Count / 5), "some close behind each other");
            Assert.That(gaps.Where(g => g >= 12).Sum(), Is.GreaterThan(gaps.Sum() / 3), "then a gap");
        }

        [Test]
        public void TheyStayOnTheOpenSnow()
        {
            // rows of trees across the hill 36 m apart, each row between the last one's: nobody gets down with his eyes shut
            var trees = new List<(double X, double Y)>();
            for (int row = 0; row < 10; row++)
                for (double x = -1000 + row % 2 * 18; x < 1000; x += 36) trees.Add((x, 450 - row * 100));
            var ground = Ground((x, y) => x < 700 && !trees.Any(t => Geom2D.Length(t.X - x, t.Y - y) < 7));
            var lines = Ride(ground);
            NoneOffIt(ground, lines);
            var down = lines.Where(l => !l.Traverse).ToList();
            Assert.That(down.Select(l => l.Rank), Is.Unique, "nobody goes in one side of a tree and out of the other");
            Assert.That(down.Count(l => l.Points[0].Y - l.Points[^1].Y > 350), Is.GreaterThan(down.Count / 4), "and still get down");
        }

        [Test]
        public void ATrackGoesOnAcrossAGroomerOrIsLostOnIt()
        {
            // a road cut into the hill, 1 in 10 across
            var ground = Ground(null, (x, y) => Face(x, y) - 0.3 * Math.Clamp(y, -15, 15), (x, y) => Math.Abs(y) < 15);
            var lines = Ride(ground);
            NoneOffIt(ground, lines);
            var above = lines.Where(l => !l.Traverse && l.Points[0].Y > 30 && l.Points[^1].Y < 14).ToList();
            foreach (var line in above) NoHole(line);
            BothEndsTouch(ground, lines);
            int across = above.Count(l => l.Points[^1].Y < -30);
            Assert.That(across, Is.InRange(above.Count / 3, above.Count - 1), "most carry on under it, some stay on it");
            Assert.That(above.Count(l => l.To == SkiLineMeets.Groomer), Is.Positive);
        }

        [Test]
        public void NobodyIsLostOnAGroomedRunDownTheFace()
        {
            var ground = Ground(null, null, (x, y) => y > -200 && y < 200); // too wide to call a road
            var lines = Ride(ground);
            BothEndsTouch(ground, lines);
            var down = lines.Where(l => !l.Traverse).ToList();
            Assert.That(down.Count(l => l.Points[0].Y > 200 && l.Points[^1].Y < -200), Is.GreaterThan(5), "tracks go on over it");
            Assert.That(down.Where(l => Math.Abs(l.Points[^1].Y) < 200).All(l => l.To == SkiLineMeets.Line));
            Assert.That(down.Where(l => Math.Abs(l.Points[0].Y) < 200).All(l => l.From == SkiLineMeets.Line));
        }

        [Test]
        public void WhereARiderWouldNotStopThereIsNoTrack()
        {
            // the face runs out over rocks, with a wood across a third of it
            var ground = Ground((x, y) => y > -300, null, null, (x, y) => y <= -300 && x < -300);
            var lines = Ride(ground);
            BothEndsTouch(ground, lines);
            var down = lines.Where(l => !l.Traverse).ToList();
            Assert.That(down.Count(l => l.To == SkiLineMeets.Trees), Is.GreaterThan(3));
            Assert.That(down.Where(l => l.Points[^1].X > 0).All(l => l.To == SkiLineMeets.Line), "only the wood is a way out");
        }

        [Test]
        public void SomeRunIntoATrackAndStayInIt()
        {
            var ground = Ground(null, (x, y) => Face(x, y) + 0.0006 * x * x); // a gully, that takes them all together
            var lines = Ride(ground);
            Assert.That(lines.Count(l => !l.Traverse && l.To == SkiLineMeets.Line), Is.GreaterThan(5));
            foreach (var line in lines) NoHole(line);
            BothEndsTouch(ground, lines);
            Assert.AreEqual(0, SkiLineGrid.Of(lines).Dropped, "before there are more side by side than a cell can name");
        }

        [Test]
        public void NobodyRidesIntoAHoleInTheHeights()
        {
            var ground = Ground(null, (x, y) => y < 0 && x > 0 ? double.NaN : Face(x, y));
            var lines = Ride(ground);
            Assert.That(lines.Count(l => l.Points[^1].X < 0), Is.GreaterThan(20));
            BothEndsTouch(ground, lines);
            foreach (var p in lines.SelectMany(l => l.Points))
            {
                Assert.That(double.IsNaN(p.X + p.Y + p.Bow), Is.False);
                Assert.That(p.X < 20 || p.Y > -20, $"{p.X}, {p.Y}");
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
            Assert.That(one.Count(l => l.Rank < Morning), Is.InRange(one.Count / 12, one.Count / 3), "a handful at 9:30");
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
                    double cx = bx - ax, cy = by - ay, l = Geom2D.Length(cx, cy), bow = grid.Points[i * 4 + 2] / l;
                    double beside = ((x - ax) * cx + (y - ay) * cy) / (l * l);
                    for (int s = 0; s <= 65; s++)
                    {
                        double t = s == 65 ? Math.Clamp(beside, 0, 1) : s / 64.0;
                        double off = 4 * bow * t * (1 - t);
                        best = Math.Min(best, Geom2D.Length(x - ax - cx * t + cy * off, y - ay - cy * t - cx * off));
                    }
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
                        Assert.That(Nearest(grid, x, y), Is.LessThan(off + 0.12), "but for what the longer arcs are off by");
                    }
        }

        [Test]
        public void AFullCellKeepsTheFirstRidden()
        {
            SkiLine Straight(double rank)
            {
                var line = new SkiLine(rank, false, SkiLineMeets.Ridge, SkiLineMeets.Flat);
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

        /// <summary>Vail as a ride has it, the cover textures made and their pixels let go; skips the test without the pack</summary>
        static SkiLineGround Vail(out PackReader pack)
        {
            string dir = Path.Combine(Environment.GetEnvironmentVariable("SBA_PACKS") ?? "none", "vail");
            if (!Directory.Exists(dir)) Assert.Ignore("no Vail pack (set SBA_PACKS)");
            pack = PackReader.Load(dir);
            pack.Cover.HoldPixels();
            pack.Cover.LoadAll();
            pack.Cover.ReleasePixels();
            return SkiLineGround.Read(pack);
        }

        [Test]
        public void OnVailTheyKeepOffTreesAndRockFromAPackWithNothingLoaded()
        {
            var ground = Vail(out var pack);
            Assert.AreEqual(0, pack.Mid.LoadedCount, "the ride's own tiles are left alone");
            Assert.IsFalse(pack.Mask.Has(0, 0));
            var lines = Ride(ground);
            NoneOffIt(ground, lines);
            var first = lines.Where(l => l.Rank < Morning).SelectMany(l => l.Points)
                .Where(p => p.X > -1500 && p.X < 2700 && p.Y > -1500 && p.Y < 1000);
            Assert.That(first.Count(), Is.GreaterThan(500), "2 km of lines on the bowls by 9:30");
            pack.Mask.LoadAll();
            var s = new double[4];
            foreach (var line in lines)
                foreach (var p in line.Points)
                {
                    if (AtAWood(line, p.X, p.Y)) continue;
                    pack.Mask.Sample(p.X, p.Y, s);
                    Assert.That(Math.Max(s[0], s[3] * 0.4), Is.LessThan(0.26), $"{p.X}, {p.Y}");
                }
        }

        [Test]
        public void OnVailEveryLineIsAWholeRun()
        {
            var ground = Vail(out _);
            var lines = Ride(ground);
            Assert.That(lines.Count(l => !l.Traverse), Is.GreaterThan(300));
            foreach (var line in lines) NoHole(line);
            BothEndsTouch(ground, lines);
            var grid = SkiLineGrid.Of(lines);
            Assert.AreEqual(0, grid.Dropped, "a stretch the shader would not find");
            foreach (var p in lines.SelectMany(l => l.Points))
                Assert.That(Nearest(grid, p.X, p.Y), Is.LessThan(0.15), "the drawn arcs are where he rode");
        }
    }
}
