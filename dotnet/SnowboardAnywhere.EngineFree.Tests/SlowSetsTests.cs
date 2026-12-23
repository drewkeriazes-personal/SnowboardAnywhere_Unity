using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>how the SLOW banners are strung: staggered, up the run, with a way through on every width of run</summary>
    public sealed class SlowSetsTests
    {
        /// <summary>a run down to the south that bends east at (0, 0); its site is 20 m past the bend</summary>
        static Features Bent(bool lowestFirst)
        {
            var points = new List<double[]> { new[] { 0.0, 30, 100 }, new[] { 0.0, 0, 90 }, new[] { 100.0, 0, 60 } };
            if (lowestFirst) points.Reverse();
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = "Bent", Points = points.ToArray() });
            return f;
        }

        static SlowSignSite Site(double side = 1) =>
            new SlowSignSite { cx = 20, cy = 0, heading = Math.PI / 2, sx = 0, sy = -side, offset = 12, run = 0 };

        [Test]
        public void RowsClimbTheRunsLineOneFromEachSideInTurn([Values] bool lowestFirst)
        {
            var rows = SlowSets.Rows(Bent(lowestFirst), new[] { Site() });
            Assert.That(rows.Select(r => (Math.Round(r.X, 6), Math.Round(r.Y, 6))), Is.EqualTo(new[] { (20.0, 0.0), (6.0, 0.0) }));
            Assert.That(rows.Select(r => Math.Round(r.SideY, 6)), Is.EqualTo(new[] { -1.0, 1.0 }));
            Assert.That(rows.Select(r => r.First), Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void TwoSitesAcrossOnePointAreOneSetRoundTheBendAndStopAtTheRunsTop([Values] bool lowestFirst)
        {
            var rows = SlowSets.Rows(Bent(lowestFirst), new[] { Site(), Site(-1) });
            Assert.That(rows.Count, Is.EqualTo(4));
            Assert.That(rows.Count(r => r.First), Is.EqualTo(1));
            Assert.That((rows[2].X, rows[2].Y), Is.EqualTo((0.0, 8.0)).Within(1e-9), "28 m up is 8 m round the bend");
            Assert.That(rows[2].SideX, Is.EqualTo(-1).Within(1e-9), "square to the run where it stands, right of the way down");
            var top = Site(); top.cx = 0; top.cy = 10; top.heading = Math.PI; top.sx = -1; top.sy = 0;
            var other = Site(); other.cx = 0; other.cy = 10; other.heading = Math.PI; other.sx = 1; other.sy = 0;
            Assert.That(SlowSets.Rows(Bent(lowestFirst), new[] { top, other }).Count, Is.EqualTo(2), "the run starts 20 m up");
        }

        [Test]
        public void EveryWidthOfRunKeepsAWayThroughAndTheBannersInsideIt()
        {
            for (double edge = 5; edge <= 30; edge += 0.5)
            {
                var banners = SlowSets.Banners(edge);
                Assert.That(banners, Is.Not.Empty, $"{edge} m");
                Assert.That(banners[0].from, Is.GreaterThanOrEqualTo(edge < 6 ? SlowSets.LeastWay : SlowSets.Way),
                    $"{edge} m: the way through");
                Assert.That(banners.Last().to, Is.LessThanOrEqualTo(edge + 1e-9), $"{edge} m: on the groomed snow");
                for (int i = 1; i < banners.Count; i++)
                    Assert.That(banners[i].from - banners[i - 1].to, Is.EqualTo(SlowSets.Gap), $"{edge} m: a gap between them");
                foreach (var (from, to) in banners)
                    Assert.That((to - from) / SlowSets.Panel % 1, Is.Zero, $"{edge} m: whole words");
            }
            Assert.That(SlowSets.Banners(4), Is.Empty, "too narrow for a panel and a way past it");
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EachSitesFirstRowStandsWhereItsSignDid(string slug)
        {
            var f = PackReader.Load(Repo.PackDir(slug)).Features;
            var sites = SlowSignSites.Sites(f, slug);
            var rows = SlowSets.Rows(f, sites);
            var firsts = rows.Where(r => r.First).ToList();
            var points = sites.GroupBy(s => (s.cx, s.cy)).Select(g => g.First()).ToList();
            TestContext.Out.WriteLine($"{slug}: {sites.Count} sites, {firsts.Count} sets, {rows.Count} rows");
            Assert.That(firsts.Count, Is.EqualTo(points.Count));
            for (int i = 0; i < points.Count; i++)
            {
                Assert.That(Geom2D.Length(firsts[i].X - points[i].cx, firsts[i].Y - points[i].cy), Is.LessThan(1e-6));
                Assert.That(firsts[i].SideX * points[i].sx + firsts[i].SideY * points[i].sy, Is.GreaterThan(0.999), points[i].name);
            }
        }
    }
}
