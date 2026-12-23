using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>one row of a set of SLOW banners: the point of the run's line it is strung beside (pack metres), and the side</summary>
    public sealed class SlowRow
    {
        public double X, Y;
        /// <summary>the way riders travel there (radians clockwise from north), and the unit vector across to the row's side</summary>
        public double Heading, SideX, SideY;
        /// <summary>a first guess at how far out the run is groomed (m), and whether it is the lowest row of its set</summary>
        public double Offset;
        public bool First;

        /// <summary>the point `off` m out from the run's line</summary>
        public (double x, double y) Out(double off) => (X + SideX * off, Y + SideY * off);
    }

    /// <summary>
    /// How the SLOW banners are strung at a <see cref="SlowSignSites"/> site: rows staggered up the run from it, one from each
    /// side in turn, so riders come down between them, as on Whitefish's slow areas (skiwhitefish.com/slow-areas). The run's own
    /// line is left open: the time trials and the other riders follow it, and the poles are solid.
    /// </summary>
    public static class SlowSets
    {
        /// <summary>how far each row is above the one below it (m): two turns' room at a slow pace</summary>
        public const double RowEvery = 14;
        /// <summary>a banner's length, one SLOW, and the gap to the next one out in its row (m)</summary>
        public const double Panel = 2.5, Gap = 4;
        /// <summary>half the way left open down the run's line (m): as it should be, and at least, on a narrow run</summary>
        public const double Way = 3.5, LeastWay = 2.5;
        /// <summary>two panels a banner, and at most two banners out from the line in a row</summary>
        const int PanelsEach = 2, BannersEach = 2;

        /// <summary>
        /// the rows of every site; two sites facing each other across one point make one set twice as long. A row that would be off
        /// the top of its run is left out.
        /// </summary>
        public static List<SlowRow> Rows(Features f, IEnumerable<SlowSignSite> sites)
        {
            var rows = new List<SlowRow>();
            foreach (var at in sites.GroupBy(s => (s.cx, s.cy)))
            {
                var site = at.First();
                var line = f.Runs[site.run].Points;
                // right of the way down is (cos h, -sin h)
                double side = site.sx * Math.Cos(site.heading) - site.sy * Math.Sin(site.heading) > 0 ? 1 : -1;
                for (int i = 0; i < 2 * at.Count(); i++, side = -side)
                {
                    if (!(Up(line, site, i * RowEvery) is SlowRow row)) break;
                    row.Offset = site.offset; row.First = i == 0;
                    row.SideX = side * Math.Cos(row.Heading); row.SideY = -side * Math.Sin(row.Heading);
                    rows.Add(row);
                }
            }
            return rows;
        }

        /// <summary>the point `up` m up the run from the site, or null past its top</summary>
        static SlowRow Up(double[][] run, SlowSignSite site, double up)
        {
            double Z(double[] p) => p.Length > 2 ? p[2] : 0;
            var line = Z(run[0]) < Z(run[run.Length - 1]) ? run.Reverse().ToArray() : run;
            int k = 0;
            double least = double.PositiveInfinity;
            for (int i = 0; i + 1 < line.Length; i++) // the leg the site is on
            {
                double d = Geom2D.SegDist(site.cx, site.cy, line[i][0], line[i][1], line[i + 1][0], line[i + 1][1]);
                if (d < least) { least = d; k = i; }
            }
            double x = site.cx, y = site.cy, heading = site.heading;
            for (; ; k--)
            {
                double[] a = line[k], b = line[k + 1];
                double left = Geom2D.Length(x - a[0], y - a[1]);
                if (b[0] != a[0] || b[1] != a[1]) heading = Math.Atan2(b[0] - a[0], b[1] - a[1]);
                if (left >= up)
                    return new SlowRow { X = x - Math.Sin(heading) * up, Y = y - Math.Cos(heading) * up, Heading = heading };
                if (k == 0) return null;
                up -= left; x = a[0]; y = a[1];
            }
        }

        /// <summary>
        /// the banners of a row whose run is groomed `edge` m out from its line: how far out each starts and ends, whole panels long.
        /// None where the run is too narrow for a panel beside the way through.
        /// </summary>
        public static List<(double from, double to)> Banners(double edge)
        {
            var banners = new List<(double, double)>();
            double from = edge - Way >= Panel ? Way : Math.Max(LeastWay, edge - Panel);
            while (banners.Count < BannersEach)
            {
                int panels = Math.Min(PanelsEach, (int)Math.Floor((edge - from) / Panel + 1e-9));
                if (panels < 1) break;
                banners.Add((from, from + panels * Panel));
                from += panels * Panel + Gap;
            }
            return banners;
        }
    }
}
