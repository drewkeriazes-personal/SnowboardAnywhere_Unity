using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// The horizon labels' rules (TS ui/Labels.ts): which peaks and towns are kept, then the pick through a flat test
    /// view (an eye at the origin looking north, x east across the view, z up, 45 degrees either way), and the
    /// sight line (TS sightClear) on a sampled ridge.
    /// </summary>
    public class HorizonPickTests
    {
        const double W = 1000, H = 600;
        static readonly Box Resort = new Box { MinX = -1000, MinY = -1000, MaxX = 1000, MaxY = 1000 };

        /// <summary>north is ahead: nx is the bearing over 45 degrees,
        /// ny the rise over 45 degrees; behind (y &lt;= 0) is off the view</summary>
        static bool North(double x, double y, double z, out double nx, out double ny)
        {
            nx = x / Math.Max(1e-9, y);
            ny = z / Math.Max(1e-9, y);
            return y > 0;
        }

        static HorizonItem Peak(string name, double x, double y, double z) => new HorizonItem { Name = name,
            Kind = HorizonKind.Peak, X = x, Y = y, Z = z, Rank = z };
        static List<HorizonPlaced> Pick(IReadOnlyList<HorizonItem> items, bool metric = true, int maxPeaks = HorizonPick.FullPeaks) =>
            HorizonPick.Pick(items, 0, 0, 0, North, W, H, _ => true, metric, maxPeaks);

        [Test]
        public void KeepsAsTs()
        {
            var f = new Features();
            f.Peaks.Add(new PointFeature { Name = "In", X = 0, Y = 0, Z = 3000 });
            f.Peaks.Add(new PointFeature { Name = "", X = 10, Y = 10, Z = 4000 });
            for (int i = 0; i < 130; i++) f.Peaks.Add(new PointFeature { Name = $"Out{i}", X = 5000 + i, Y = 0, Z = 2000 + i });
            f.Labels.Add(new PointFeature { Name = "Big", Kind = "city", X = 1, Y = 1, Z = 0 });
            f.Labels.Add(new PointFeature { Name = "Mid", Kind = "town", X = 1, Y = 1, Z = 2500 });
            f.Labels.Add(new PointFeature { Name = "Small", Kind = "village", X = 1, Y = 1, Z = 2400 });
            f.Labels.Add(new PointFeature { Name = "Pass", Kind = "locality", X = 1, Y = 1, Z = 2400 });
            f.Labels.Add(new PointFeature { Name = null, Kind = "town", X = 1, Y = 1, Z = 2400 });
            var kept = HorizonPick.Keep(f, Resort, (x, y) => 1234);
            var peaks = kept.Where(k => k.Kind == HorizonKind.Peak).ToList();
            Assert.AreEqual("In", peaks[0].Name, "the resort's peaks first");
            Assert.AreEqual(121, peaks.Count, "no unnamed peak, and the 120 tallest outside");
            Assert.AreEqual("Out129", peaks[1].Name, "tallest first");
            Assert.False(peaks.Any(p => p.Name == "Out9"), "the shortest outside are dropped");
            var towns = kept.Where(k => k.Kind == HorizonKind.Town).ToList();
            CollectionAssert.AreEqual(new[] { "Big", "Mid", "Small" }, towns.Select(t => t.Name));
            CollectionAssert.AreEqual(new[] { 3.0, 2, 1 }, towns.Select(t => t.Rank));
            Assert.AreEqual(1234, towns[0].Z, "a town with no height stands on the ground");
            Assert.AreEqual(2500, towns[1].Z);
            Assert.AreEqual(2530, towns[1].AnchorZ, "a town's label 30 m up");
        }

        [Test]
        public void RangeViewAndCaps()
        {
            var items = new List<HorizonItem>
            {
                Peak("Near", 0, 200, 0), // inside 300 m
                Peak("Far", 0, 95000, 0), // past 90 km
                Peak("Behind", 0, -5000, 0),
                Peak("Edge", 5300, 5000, 0), // 1.06 of the view
                Peak("Ok", 1000, 5000, 0),
                new HorizonItem { Name = "FarTown", Kind = HorizonKind.Town, X = 0, Y = 61000, Rank = 3 },
            };
            CollectionAssert.AreEqual(new[] { "Ok" }, Pick(items).Select(p => p.Item.Name));
            // twelve peaks spread across the view, their names and heights clear of each other, each 100 m over the last so that
            // height outranks the 10 m a km that distance costs: the ten best only; six towns: four
            var many = Enumerable.Range(0, 12).Select(i => Peak(((char)('A' + i)).ToString(), -4730 + i * 860, 5000, 3000 + i * 100)).ToList();
            many.AddRange(Enumerable.Range(0, 6).Select(i => new HorizonItem { Name = $"T{i}", Kind = HorizonKind.Town,
                X = -4000 + i * 1500, Y = 5000, Z = -3000, Rank = 1 }));
            var p = Pick(many);
            Assert.AreEqual(10, p.Count(x => x.Item.Kind == HorizonKind.Peak));
            Assert.AreEqual(4, p.Count(x => x.Item.Kind == HorizonKind.Town));
            Assert.False(p.Any(x => x.Item.Name == "A" || x.Item.Name == "B"), "the two lowest peaks lose");
            var quiet = Pick(many, maxPeaks: HorizonPick.QuietPeaks).Where(x => x.Item.Kind == HorizonKind.Peak).Select(x => x.Item.Name);
            CollectionAssert.AreEqual(new[] { "L", "K", "J", "I", "H" }, quiet, "the quiet HUD: the five highest, last on the list");
            // far enough off, a higher peak ranks under a nearer one, so it is the one the quiet HUD leaves out
            var ranked = Enumerable.Range(0, 5).Select(i => Peak($"Near{i}", -4000 + i * 2000, 5000, 3000)).ToList();
            ranked.Insert(0, Peak("FarHigh", 9000, 60000, 3400)); // 400 m higher, 550 m of rank farther
            CollectionAssert.DoesNotContain(Pick(ranked, maxPeaks: HorizonPick.QuietPeaks).Select(x => x.Item.Name), "FarHigh");
            CollectionAssert.Contains(Pick(ranked).Select(x => x.Item.Name), "FarHigh", "and Full has room for");
        }

        [Test]
        public void OverlapsGoToTheHigherRank()
        {
            var a = Peak("Lower", 10, 5000, 2000);
            var b = Peak("Higher", 0, 5000, 2005);
            CollectionAssert.AreEqual(new[] { "Higher" }, Pick(new[] { a, b }).Select(p => p.Item.Name));
            // the same height, overlapping: 0.01 a metre nearer wins
            var c = Peak("Nearer", 0, 4000, 2000);
            var d = Peak("Farther", 0, 5000, 2000);
            CollectionAssert.AreEqual(new[] { "Nearer" }, Pick(new[] { d, c }).Select(p => p.Item.Name));
        }

        /// <summary>names that fit side by side, but not with the heights written after them</summary>
        [Test]
        public void TheHeightCountsInALabelsWidth()
        {
            var left = Peak("Mt Holy", -500, 5000, 3000);
            var right = Peak("Mt Lion", 500, 5000, 3001); // 100 px apart: 69 px of name each, 118 with the height
            CollectionAssert.AreEqual(new[] { "Mt Lion" }, Pick(new[] { left, right }).Select(p => p.Item.Name));
            HorizonItem Town(string name, double x) => new HorizonItem { Name = name, Kind = HorizonKind.Town, X = x, Y = 5000, Rank = 1 };
            Assert.AreEqual(2, Pick(new[] { Town("Avonton", -500), Town("Edwards", 500) }).Count, "a town has none");
        }

        [Test]
        public void ScreenFadeAndHeight()
        {
            var p = Pick(new[] { Peak("Top", 0, 50000, 0) }, metric: false)[0];
            Assert.AreEqual((W / 2, H / 2), (p.Sx, p.Sy), "dead ahead is the middle");
            Assert.AreEqual(1 - (50000 - 30000) / 60000.0 * 0.6, p.Opacity, 1e-12, "fades past 30 km");
            Assert.AreEqual(" 0 ft", p.Height);
            Assert.AreEqual(" 3505 m", HorizonPick.HeightText(3505.4, true));
            Assert.AreEqual(" 11500 ft", HorizonPick.HeightText(3505.2, false));
            var t = Pick(new[] { new HorizonItem { Name = "Town", Kind = HorizonKind.Town, X = 0, Y = 20000, Z = 0, Rank = 2 } })[0];
            Assert.AreEqual(1 - 5000 / 45000.0 * 0.6, t.Opacity, 1e-12, "a town fades past 15 km");
            Assert.AreEqual("", t.Height);
        }

        [Test]
        public void HiddenWhenTheSightLineIsBlocked()
        {
            var items = new[] { Peak("Hidden", 0, 5000, 0), Peak("Seen", 2000, 5000, 0) };
            var p = HorizonPick.Pick(items, 0, 0, 0, North, W, H, it => it.Name == "Seen", true);
            CollectionAssert.AreEqual(new[] { "Seen" }, p.Select(x => x.Item.Name));
        }

        /// <summary>between picks a label is projected again: behind the camera or past 1.05 of the view it is hidden</summary>
        [Test]
        public void ReprojectionHidesBehindAndOffScreen()
        {
            var it = Peak("P", 0, 5000, 0);
            Assert.True(HorizonPick.Screen(it, North, W, H, out _, out _));
            Assert.False(HorizonPick.Screen(Peak("Back", 0, -5000, 0), North, W, H, out _, out _), "behind");
            Assert.False(HorizonPick.Screen(Peak("Side", 5300, 5000, 0), North, W, H, out _, out _), "off the edge");
            Assert.False(HorizonPick.Screen(Peak("High", 0, 5000, 5300), North, W, H, out _, out _), "over the top");
        }

        /// <summary>TS sightClear: ground more than 15 m over the line blocks, a sample with no data is skipped</summary>
        [Test]
        public void SightLine()
        {
            Func<double, double, double> ridge = (x, y) => y > 2000 && y < 3000 ? 116 : 0;
            Assert.False(Pack.SightLine.Clear(ridge, 0, 0, 100, 0, 5000, 100), "a ridge 16 m over the line");
            Assert.True(Pack.SightLine.Clear((x, y) => y > 2000 && y < 3000 ? 115 : 0, 0, 0, 100, 0, 5000, 100),
                "15 m over is still clear");
            Assert.True(Pack.SightLine.Clear((x, y) => double.NaN, 0, 0, 0, 0, 5000, 0), "no data");
        }
    }
}
