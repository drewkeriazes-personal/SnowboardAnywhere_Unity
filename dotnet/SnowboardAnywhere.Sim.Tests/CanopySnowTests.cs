using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Canopy interception (docs/research/canopy-snow.md section 2): a closed stand holds part of each storm in its crowns
    /// and has less settled base, so the snowpack and the loose powder are thinner under it; open ground (stand 0) keeps
    /// the depths it had before exactly.
    /// </summary>
    public class CanopySnowTests
    {
        static readonly double[] Up = { 0, 0, 1 };

        /// <summary>the research's table: the share of a storm reaching the ground (percent, rounded) by new snow and stand</summary>
        [TestCase(0.05, 82, 64, 40)]
        [TestCase(0.09, 82, 64, 40)]
        [TestCase(0.21, 83, 66, 43)]
        [TestCase(0.35, 90, 79, 66)]
        [TestCase(0.45, 92, 84, 73)]
        public void InterceptionTableFromTheResearch(double newSnow, int glade, int mid, int closed)
        {
            Assert.That(Math.Round(100 * Snowpack.ReachesGround(0.3, newSnow)), Is.EqualTo(glade), "stand 0.3");
            Assert.That(Math.Round(100 * Snowpack.ReachesGround(0.6, newSnow)), Is.EqualTo(mid), "stand 0.6");
            Assert.That(Math.Round(100 * Snowpack.ReachesGround(1, newSnow)), Is.EqualTo(closed), "stand 1");
        }

        [Test]
        public void StandZeroIsTodaysDepth()
        {
            foreach (int month in new[] { 1, 2, 4, 7, 12 })
            foreach (var day in new[] { SnowDay.fresh, SnowDay.mid, SnowDay.spring })
            foreach (double cover in new[] { 0, 0.25, 1 })
            {
                var st = Snowpack.snowpackState(month, day, cover);
                Assert.That(st.fresh, Is.EqualTo(0.35 * cover + (day == SnowDay.fresh ? 0.1 : 0)), "the day's new snow");
                foreach (double z in new[] { 2000, 3000, 3500 })
                foreach (var (s, n) in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (0.4, 0.0) })
                {
                    double was = Math.Max(0, st.@base * Snowpack.elevationK(z) * (1 - st.sun * s + 0.1 * n)) + st.fresh;
                    Assert.That(Snowpack.snowpackDepth(st, z, s, n), Is.EqualTo(was), $"month {month}, {day}, cover {cover}, z {z}");
                    Assert.That(Snowpack.snowpackDepth(st, z, s, n, 0), Is.EqualTo(was));
                }
            }
        }

        [Test]
        public void AClosedStandHasLessBaseAndHoldsPartOfTheStorm()
        {
            var st = Snowpack.snowpackState(2, SnowDay.fresh, 1); // a powder day in February: 0.45 m new
            double open = Snowpack.snowpackDepth(st, 3000, 0, 0), closed = Snowpack.snowpackDepth(st, 3000, 0, 0, 1);
            double baseOpen = open - st.fresh;
            Assert.That(closed, Is.EqualTo(0.7 * baseOpen + st.fresh - 0.12).Within(1e-12), "30 % less base, 0.12 m held");
            Assert.That(Snowpack.snowpackDepth(st, 3000, 0, 0, 0.3), Is.InRange(closed, open), "a glade between the two");
        }

        [Test]
        public void OverrideIgnoresTheStand()
        {
            var st = Snowpack.snowpackState(2, SnowDay.mid, 1, 0.8);
            Assert.That(Snowpack.snowpackDepth(st, 3000, 0, 0, 1), Is.EqualTo(0.8));
        }

        [Test]
        public void AStandOutOfRangeIsClamped()
        {
            Assert.That(Snowpack.Held(double.NaN, 0.3), Is.EqualTo(0), "NaN: open ground");
            Assert.That(Snowpack.Held(-1, 0.3), Is.EqualTo(0), "below 0: open ground");
            Assert.That(Snowpack.Held(2, 0.3), Is.EqualTo(Snowpack.Held(1, 0.3)), "past 1: closed");
            var st = Snowpack.snowpackState(2, SnowDay.mid, 1);
            Assert.That(Snowpack.snowpackDepth(st, 3000, 0, 0, double.NaN), Is.EqualTo(Snowpack.snowpackDepth(st, 3000, 0, 0)));
        }

        [Test]
        public void NoNewSnowNothingToHold()
        {
            Assert.That(Snowpack.ReachesGround(1, 0), Is.EqualTo(1));
            Assert.That(Depth(stand: 1, cover: 0, storm: 0, day: SnowDay.mid),
                Is.EqualTo(Depth(stand: 0, cover: 0, storm: 0, day: SnowDay.mid)));
        }

        /// <summary>
        /// Open off-piste ground on a powder day reads all powder, so the depth is the powder depth: on open ground
        /// (stand 0) exactly the old formula, under the 1 m mask's trees too.
        /// </summary>
        [Test]
        public void StandZeroPowderDepthIsUnchanged()
        {
            double shade = 0.5, trees = 1; // a flat spot reads half shade; canopy 0.6 is full trees
            Assert.That(Depth(stand: 0, cover: 1, storm: 0, day: SnowDay.fresh), Is.EqualTo(0.12 + 0.08 * shade + 0.1 * trees + 0.2 * 1));
        }

        /// <summary>under a closed stand on a powder day: no shelter edge, and the storm's part cut to what reaches the ground</summary>
        [Test]
        public void PowderIsShallowerUnderAClosedStand()
        {
            double open = Depth(stand: 0, cover: 1, storm: 0, day: SnowDay.fresh);
            double closed = Depth(stand: 1, cover: 1, storm: 0, day: SnowDay.fresh);
            Assert.That(closed, Is.EqualTo(0.12 + 0.08 * 0.5 + 0.2 * (1 - 0.12 / 0.45)).Within(1e-12));
            Assert.That(Depth(stand: 0.5, cover: 1, storm: 0, day: SnowDay.fresh), Is.InRange(closed, open));
        }

        [Test]
        public void AStormAloneIsHeldToo() =>
            Assert.That(Depth(stand: 1, cover: 0, storm: 1, day: SnowDay.mid),
                Is.LessThan(Depth(stand: 0, cover: 0, storm: 1, day: SnowDay.mid) - 0.05));

        /// <summary>the rider reads the stand of a ground that has one each step, and rides the shallower powder under it</summary>
        [Test]
        public void TheRiderReadsTheStandUnderIt()
        {
            Rider Ride(IGround g)
            {
                var r = new Rider(g, null);
                r.SnowWorld.newSnow = 1; r.SnowWorld.day = SnowDay.fresh;
                r.Reset(0, 0, 0);
                r.Update(1.0 / 60, new Input());
                return r;
            }
            var plane = Ride(new PlaneGround(20));
            var timber = Ride(new StandPlane(20, 1));
            Assert.That(plane.Surface.Stand, Is.EqualTo(0), "a ground without a stand is open");
            Assert.That(timber.Surface.Stand, Is.EqualTo(1));
            Assert.That(timber.Snow.depth, Is.LessThan(plane.Snow.depth - 0.03), "loose depth under the closed stand");
        }

        static double Depth(double stand, double cover, double storm, SnowDay day)
        {
            var s = new SurfaceInfo { Canopy = 0.6, Stand = stand };
            var w = new SnowWorld { hour = 10, newSnow = cover, storm = storm, day = day, zLow = 0, zHigh = 3000 };
            return SnowConditions.snowAt(s, Up, 0, w, new SnowState()).depth;
        }

        /// <summary>an exact plane with one stand everywhere</summary>
        sealed class StandPlane : IGround, IStandGround
        {
            readonly PlaneGround plane;
            readonly double stand;
            public StandPlane(double deg, double stand) { plane = new PlaneGround(deg); this.stand = stand; }
            public double StandAt(double x, double y) => stand;
            public double groundHeight(double x, double y, double z = double.NaN) => plane.groundHeight(x, y, z);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => plane.groundNormal(x, y, o, z);
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }
    }
}
