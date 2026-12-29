using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// What the season's snow leaves of the ground's rock (<see cref="RockSnow"/>): the rule on made-up ground, then on
    /// packs/vail (SBA_PACKS; skipped without it), where China Bowl's rim goes white in February and Prima Cornice stays rock.
    /// </summary>
    public class RockSnowTests
    {
        /// <summary>rock shows where its weight passes 0.5, moved by the noise by 0.3 at most (RockCover)</summary>
        const double Never = 0.2, Specks = 0.45;
        const double Winter = 1.5; // m

        static double Rad(double deg) => deg * Math.PI / 180;

        [Test]
        public void NoSnowLeavesTheRockAsItWas()
        {
            foreach (var s in new[] { default, new RockSnow(0, 0), new RockSnow(0.2, 0.3) })
                foreach (double deg in new[] { 0.0, 20, 38, 42, 50, 70 })
                {
                    Assert.That(s.Mask(0.83, Rad(deg), 1), Is.EqualTo(0.83));
                    Assert.That(s.Steep(0.61, Rad(deg), 1), Is.EqualTo(0.61));
                    Assert.That(s.Talus(0.7), Is.EqualTo(0.7));
                    Assert.That(s.Crest, Is.EqualTo(Exposure.ScourWeight));
                }
        }

        [Test]
        public void AWintersSnowHidesALowWallAndNotACliff()
        {
            RockSnow wall = new RockSnow(Winter, 0), cliff = new RockSnow(Winter, 1);
            Assert.That(wall.Mask(1, Rad(30), 1), Is.LessThan(Never), "no rock on an open slope");
            Assert.That(wall.Mask(1, Rad(40), 1), Is.InRange(Never, Specks), "a few specks on a steep one");
            Assert.That(wall.Mask(1, Rad(47), 1), Is.InRange(0.5, 0.7), "pieces of its steepest ledges");
            Assert.That(wall.Steep(1, Rad(46), 1), Is.LessThan(Never), "a step in it holds snow");
            Assert.That(wall.Steep(1, Rad(58), 1), Is.EqualTo(1), "a sheer one does not");
            Assert.That(cliff.Mask(1, Rad(43), 1), Is.EqualTo(1), "a cliff keeps its rock");
            Assert.That(cliff.Steep(0.7, Rad(46), 1), Is.EqualTo(0.7));
            Assert.That(cliff.Talus(1), Is.EqualTo(0), "the talus under it is buried");
            Assert.That(cliff.Crest, Is.InRange(Never, Specks), "a scoured crest is down to specks");
        }

        [Test]
        public void MoreSnowNeverShowsMoreRock()
        {
            double mask = 1, steep = 1, crest = 1, talus = 1;
            for (double depth = 0; depth <= 3; depth += 0.05)
            {
                var s = new RockSnow(depth, 0.3);
                double m = s.Mask(1, Rad(41), 1), f = s.Steep(1, Rad(48), 1);
                Assert.That(m <= mask && f <= steep && s.Crest <= crest && s.Talus(1) <= talus, Is.True, $"at {depth:F2} m");
                (mask, steep, crest, talus) = (m, f, s.Crest, s.Talus(1));
            }
        }

        [Test]
        public void ACoarseChunkCallsAGentlerSlopeACliff()
        {
            Assert.That(RockSnow.Cliff(Rad(38), 12), Is.EqualTo(0), "China Bowl's rim");
            Assert.That(RockSnow.Cliff(Rad(48), 12), Is.EqualTo(1), "Prima Cornice");
            double near = RockSnow.Cliff(Rad(41), 12), far = RockSnow.Cliff(Rad(41), 128);
            Assert.That(far, Is.GreaterThan(near));
        }

        [Test]
        public void SouthFacesShowMoreInDecemberAndSpringThanInFebruary()
        {
            double Left(double month, SnowDay day)
            {
                // 40 degrees facing south, at China Bowl's height
                double depth = RockSnow.Depth(Snowpack.snowpackState(month, day, 0), 3350, 0, -Math.Tan(Rad(40)));
                return new RockSnow(depth, 0).Mask(1, Rad(40), 1);
            }
            double feb = Left(2, SnowDay.mid);
            Assert.That(feb, Is.LessThan(Specks));
            Assert.That(Left(12, SnowDay.mid), Is.GreaterThan(0.6));
            Assert.That(Left(4, SnowDay.spring), Is.GreaterThan(0.6));
            Assert.That(Left(11, SnowDay.mid), Is.EqualTo(1), "early November hides none of it");
            Assert.That(Left(7, SnowDay.mid), Is.EqualTo(1), "nor does July");
        }

        // ---------------------------------------------------------------- on Vail

        const double Side = 2; // m between the points counted

        /// <summary>the ground (m2) riding as rock or scree within `r` m of a point, under this snow</summary>
        static double RockArea(VailRide v, SnowpackState snow, double cx, double cy, double r)
        {
            v.LoadAround(cx, cy, r + 40);
            var g = v.Ground;
            var before = g.Snow;
            g.Snow = snow;
            try
            {
                double[] ex = new double[2], n = new double[3], c = new double[2];
                double sum = 0;
                for (double y = cy - r; y < cy + r; y += Side)
                    for (double x = cx - r; x < cx + r; x += Side)
                    {
                        g.exposureAt(x, y, ex);
                        g.groundNormal(x, y, n);
                        RockCover.rockCover(ex[0], ex[1], x, g.height(x, y, 1), -y, n[2], c);
                        sum += c[0] + c[1];
                    }
                return sum * Side * Side;
            }
            finally { g.Snow = before; }
        }

        static readonly SnowpackState February = Snowpack.snowpackState(2, SnowDay.mid, 0);

        [Test]
        public void ChinaBowlIsWhiteInFebruaryAndItsRimShowsInDecemberAndSpring()
        {
            var v = VailRide.Get(MogulShape.Default);
            double Area(SnowpackState s) => RockArea(v, s, 1350, 150, 400);
            double bare = Area(null), feb = Area(February), dec = Area(Snowpack.snowpackState(12, SnowDay.mid, 0)),
                spring = Area(Snowpack.snowpackState(4, SnowDay.spring, 0));
            TestContext.WriteLine($"rock over China Bowl's west side: bare {bare:F0} m2, February {feb:F0}, December {dec:F0}, spring {spring:F0}");
            Assert.That(bare, Is.GreaterThan(5000), "the pack's summer rock along the rim");
            Assert.That(feb, Is.GreaterThan(0).And.LessThan(0.3 * bare), "small pieces in mid-winter");
            Assert.That(dec, Is.GreaterThan(1.5 * feb));
            Assert.That(spring, Is.GreaterThan(1.5 * feb));
        }

        [Test]
        public void TheOutcropBelowTheRimIsAFewSmallPiecesInFebruary()
        {
            // the slabs seen from the china-bowl-north-rim and china-bowl-poppyfields (west) spots: about 60 to 100 m2 in photos
            var v = VailRide.Get(MogulShape.Default);
            double bare = RockArea(v, null, 1310, 85, 45), feb = RockArea(v, February, 1310, 85, 45);
            TestContext.WriteLine($"the outcrop: bare {bare:F0} m2, February {feb:F0}");
            Assert.That(bare, Is.GreaterThan(500));
            Assert.That(feb, Is.InRange(30, 200));
        }

        [Test]
        public void PrimaCorniceKeepsItsRockInFebruary()
        {
            var v = VailRide.Get(MogulShape.Default);
            double bare = RockArea(v, null, -652, 1650, 300), feb = RockArea(v, February, -652, 1650, 300);
            TestContext.WriteLine($"rock round Prima Cornice: bare {bare:F0} m2, February {feb:F0}");
            Assert.That(feb, Is.InRange(0.4 * bare, bare));
        }

        [Test]
        public void SnowChangingUnderAStillRiderChangesTheRockHeReads()
        {
            var v = VailRide.Get(MogulShape.Default);
            v.LoadAround(1350, 150, 440);
            var g = v.Ground;
            var before = g.Snow;
            try
            {
                g.Snow = null;
                double[] ex = new double[2];
                (double x, double y, double rock) at = (0, 0, 0);
                for (double y = -250; y < 550; y += 4)
                    for (double x = 950; x < 1750; x += 4)
                    {
                        // imagery rock no steeper than the snow lies on
                        if (g.exposureAt(x, y, ex)[0] <= at.rock || g.groundNormal(x, y)[2] < Math.Cos(Rad(38))) continue;
                        at = (x, y, ex[0]);
                    }
                Assert.That(at.rock, Is.GreaterThan(0.6));
                Assert.That(g.exposureAt(at.x, at.y, ex)[0], Is.EqualTo(at.rock));
                g.Snow = February;
                Assert.That(g.exposureAt(at.x, at.y, ex)[0], Is.LessThan(0.5 * at.rock), "the same spot, the cell not kept");
                g.Snow = null;
                Assert.That(g.exposureAt(at.x, at.y, ex)[0], Is.EqualTo(at.rock), "and back");
            }
            finally { g.Snow = before; }
        }
    }
}
