using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Snowpack;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS shrub check (game/tools/shrubcheck.mjs, FEAT-159): the rider on an exact 15 degree plane through
    /// brush and into a young conifer's trunk, and the snowpack depth model.
    /// </summary>
    public class ShrubCheckTests
    {
        static readonly double T = Math.Tan(15 * D);

        /// <summary>ride straight down from y 0 at 12 m/s until y reaches `to`: the rider and the most brush felt</summary>
        static (Rider r, double brush) ride(Collider collider, double to = 40)
        {
            var r = new Rider(new PlaneGround(15), collider);
            r.surface.groomed = 1;
            r.reset(0, 0, 0);
            r.vy = 12; r.vz = -T * 12;
            double brush = 0, t = 0;
            while (r.y < to && t < 8) { r.update(DT, input()); brush = Math.Max(brush, r.surface.shrub); t += DT; }
            return (r, brush);
        }

        /// <summary>a willow clump (4 stems in a 2 m patch) across the line at y 18..22, `up` m above the snow</summary>
        static Collider clump(double up)
        {
            var c = new Collider();
            foreach (var (x, y) in new[] { (0.0, 18.0), (0.6, 19.5), (-0.5, 20.5), (0.2, 22.0) }) c.addBrush(x, y, 0.9, -T * y + up, 0.8);
            return c;
        }

        [Test]
        public void BrushAndTrunks()
        {
            var clear = ride(new Collider());
            var thru = ride(clump(1.5));
            double loss = clear.r.speed - thru.r.speed;
            check("willow clump slows a little", loss > 0.1 && loss < 1, $"{f(clear.r.speed)} m/s clear, {f(thru.r.speed)} through the willow (loss {f(loss)})");
            check("the board feels the brush", thru.brush > 0.4, $"surface.shrub peak {f(thru.brush)}");
            check("no deflection or crash in brush", Math.Abs(thru.r.x - clear.r.x) < 0.05 && thru.r.crashed <= 0, $"x {f(thru.r.x, 3)} vs {f(clear.r.x, 3)}, crashed {f(thru.r.crashed)}");
            var under = ride(clump(-0.5)); // well under: a 0.9 m clump on 15 degrees drops 0.24 m across its downhill side
            check("buried willow costs nothing", Math.Abs(clear.r.speed - under.r.speed) < 1e-6 && under.brush == 0, $"{f(under.r.speed, 3)} m/s, brush {under.brush}");

            // a young conifer standing 2.2 m above the snow: a trunk (radius 0.12 m) on the line at y 20
            double zg = -T * 20;
            var tree = new Collider();
            tree.add(0, 20, 0.12, zg - 1, zg + 2.2);
            var hit = ride(tree, 25);
            check("a tall young conifer is a trunk", hit.r.y < 21 || hit.r.crashed > 0 || Math.Abs(hit.r.x) > 0.3, $"y {f(hit.r.y)}, x {f(hit.r.x)}, crashed {f(hit.r.crashed)}, speed {f(hit.r.speed)}");
            // and one the snow has buried below 1.5 m: its entry switched off in place (as Shrubs does)
            var low = new Collider();
            var e = low.add(0, 20, 0.12, zg - 1, zg + 2.2);
            e[3] = e[4] = -1e9f;
            var pass = ride(low);
            check("a switched-off trunk lets the board by", Math.Abs(pass.r.speed - clear.r.speed) < 1e-6, $"{f(pass.r.speed, 3)} m/s");
            var gone = new Collider();
            var e2 = gone.add(0, 20, 0.12, zg - 1, zg + 2.2);
            var b2 = gone.addBrush(0, 20, 0.5, zg + 1, 1);
            gone.remove(e2); gone.removeBrush(b2);
            check("remove and removeBrush clear them", gone.cylinderCount == 0 && gone.brushAt(0, 20, zg, 0.35) == 0, $"count {gone.cylinderCount}");
        }

        [Test]
        public void SnowpackDepth()
        {
            SnowpackState feb = snowpackState(2, SnowDay.mid, 0), jul = snowpackState(7, SnowDay.mid, 0);
            double[] flat = { 0, 0 }, south = aspectOf(0, -0.4), north = aspectOf(0, 0.4); // a 22 degree slope facing south / north
            double d(SnowpackState st, double z, double[] a) => snowpackDepth(st, z, a[0], a[1]);
            check("deeper high up", d(feb, 3400, flat) > 1.5 && d(feb, 2450, flat) < 0.7, $"Feb flat: {f(d(feb, 2450, flat))} m at 2,450 m, {f(d(feb, 3000, flat))} at 3,000, {f(d(feb, 3400, flat))} at 3,400");
            check("low south faces thin, north faces deeper", d(feb, 2500, south) < 0.45 && d(feb, 2500, north) > d(feb, 2500, flat), $"Feb 2,500 m: south {f(d(feb, 2500, south))}, flat {f(d(feb, 2500, flat))}, north {f(d(feb, 2500, north))}");
            double spring = d(snowpackState(2, SnowDay.spring, 0), 2500, south);
            check("spring takes more off the south faces", spring < d(feb, 2500, south), $"{f(spring)} m");
            double storm = d(snowpackState(2, SnowDay.mid, 1), 3000, flat) - d(feb, 3000, flat);
            check("new snow adds", storm > 0.3, $"+{f(storm)} m after a storm");
            check("July is bare", d(jul, 3000, flat) == 0, $"{d(jul, 3000, flat)} m");
            double over = d(snowpackState(2, SnowDay.mid, 1, 0.5), 3400, south);
            check("the override sets one depth", over == 0.5, $"{over} m");
        }
    }
}
