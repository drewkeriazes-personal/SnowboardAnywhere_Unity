using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS tree well check (game/tools/wellcheck.mjs, FEAT-216): wells stamped round trees on an exact 15
    /// degree plane at 3,000 m, and the board ridden past a spruce drops into its well.
    /// </summary>
    public class WellCheckTests
    {
        static readonly double T = Math.Tan(15 * D);
        const double Z0 = 3000;
        static double plane(double x, double y) => Z0 - T * y;

        /// <summary>the plane, the groomed share `groomed` everywhere, and its trees [x, y, h, crown radius, species]</summary>
        sealed class Field : IWellGround, ITreeSource
        {
            public double groomed, stand;
            public (double x, double y, double h, double cr, int sp)[] trees;
            public double[] fallAt(double x, double y, double[] o) { o[0] = 0; o[1] = T; return o; }
            public double groomedAt(double x, double y) => groomed;
            public double StandAt(double x, double y) => stand;
            public void forEachTree(double x0, double y0, double x1, double y1, TreeVisitor fn)
            {
                foreach (var t in trees) if (t.x >= x0 && t.x <= x1 && t.y >= y0 && t.y <= y1) fn(t.x, t.y, plane(t.x, t.y), t.h, t.cr, t.sp);
            }
        }

        static TreeWells field((double, double, double, double, int)[] trees, SnowpackState st, SnowDay day = SnowDay.mid,
            double groomed = 0, double stand = 0)
        {
            var fd = new Field { trees = trees, groomed = groomed, stand = stand };
            var w = new TreeWells(fd, fd);
            w.setSnow(st, day);
            w.update(0, 20);
            return w;
        }

        static readonly (double, double, double, double, int)[] spruce = { (0, 20, 22, 2.9, 0) };
        static double dip(TreeWells w) => w.at(0.3, 20) - w.at(3, 20);

        /// <summary>ride straight down past the spruce, the board's line 0.8 m to its side: the lowest it sank against the plane</summary>
        static double ride(TreeWells w)
        {
            Func<double, double, double> g = (x, y) => plane(x, y) + (w != null ? w.at(x, y) : 0);
            var r = new Rider(FnGround.Central(g, 0.25), null);
            r.Reset(0.8, 0, 0);
            r.Vy = 8; r.Vz = -T * 8;
            double low = 0, t = 0;
            while (r.Y < 30 && t < 8) { r.Update(DT, input()); if (r.Y > 18 && r.Y < 22) low = Math.Min(low, r.Z - plane(r.X, r.Y)); t += DT; }
            return low;
        }

        [Test]
        public void Wells()
        {
            var feb = Snowpack.snowpackState(2, SnowDay.mid, 0);
            var pow = field(spruce, feb);
            check("a spruce in February powder has a well", pow.count == 1 && dip(pow) < -0.5 && dip(pow) > -1.01, $"{f(pow.at(0.3, 20))} m by the trunk, {f(pow.at(3, 20))} m at 3 m");
            var groom = field(spruce, feb, SnowDay.mid, 1);
            check("level on a groomer", Math.Abs(dip(groom)) < 1e-3, $"{f(dip(groom), 3)} m");
            var aspen = field(new (double, double, double, double, int)[] { (0, 20, 22, 2.9, 1) }, feb);
            check("an aspen has none", aspen.count == 0 && dip(aspen) == 0, $"{f(dip(aspen), 3)} m");
            var spring = field(spruce, Snowpack.snowpackState(4, SnowDay.spring, 0), SnowDay.spring);
            check("a spring day's well is shallower", dip(spring) > 0.5 * dip(pow) && dip(spring) < 0, $"{f(dip(spring))} m");
            var jul = field(spruce, Snowpack.snowpackState(7, SnowDay.mid, 0));
            check("none in July", dip(jul) == 0, $"{f(dip(jul), 3)} m");

            var glade = field(spruce, feb, stand: 0.2);
            var timber = field(spruce, feb, stand: 1);
            check("a lone spruce in a glade keeps a deeper well than one in closed timber",
                dip(glade) < dip(timber) - 0.1 && dip(timber) < 0, $"glade {f(dip(glade))} m, timber {f(dip(timber))} m");
            check("open ground is the well it was", dip(field(spruce, feb, stand: 0)) == dip(pow), $"{f(dip(pow))} m");

            double clear = ride(null), past = ride(pow);
            check("the board drops into the well", past < clear - 0.1, $"lowest {f(past)} m against the plane ({f(clear)} with no well)");
        }
    }
}
