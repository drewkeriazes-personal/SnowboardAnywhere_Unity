using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// U-47: the crowns and trunks a rider can brush or hit, over the streamed tree cells (TS Vegetation.crownContact and
    /// trunkAt over its near sets): the pack's trees and the stand's stems as they are drawn, the crown as the glade trim and
    /// the lean leave it (TrimLean.DrawnRadius), so a bare trunk sheds no snow from boughs that are not there.
    /// </summary>
    public sealed class TreeCrowns : ICrownSource
    {
        /// <summary>FEAT-217 CROWN_REACH: the widest crown a rider can brush, plus the body (m), and the most a crown leans over a tree line</summary>
        const double CrownReach = 8 + 2.5;

        readonly IReadOnlyDictionary<(int, int), TreeCell> cells;
        readonly InstancesMeta inst;
        readonly CrownHit contact = new CrownHit();
        // the tree the drawn-radius callback asks about
        TreeCell cell;
        int tree;
        double rx, ry;
        readonly Func<double, double, double> drawn;

        public TreeCrowns(IReadOnlyDictionary<(int, int), TreeCell> cells, InstancesMeta inst)
        {
            this.cells = cells; this.inst = inst;
            drawn = (yy, rr) => TrimLean.DrawnRadius(cell.Trim, cell.Lean, tree, cell.Records[tree * PackReader.RecordFloats + 3], cell.Crown[tree], yy, rr,
                rx - cell.Records[tree * PackReader.RecordFloats], ry - cell.Records[tree * PackReader.RecordFloats + 1]);
        }

        /// <summary>the cells whose trees can reach (x, y) within r m, and stand within z's band (any height when z is NaN)</summary>
        IEnumerable<TreeCell> Near(double x, double y, double z, double r)
        {
            double cs = inst.CellSize;
            int cx0 = (int)Math.Floor((x - r - inst.MinX) / cs), cx1 = (int)Math.Floor((x + r - inst.MinX) / cs);
            int cy0 = (int)Math.Floor((y - r - inst.MinY) / cs), cy1 = (int)Math.Floor((y + r - inst.MinY) / cs);
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                    if (cells.TryGetValue((cx, cy), out var c) && !(z > c.ZMax || z + 2 < c.ZMin)) yield return c;
        }

        public bool CrownContact(double x, double y, double z, CrownHit hit)
        {
            if (inst == null) return false;
            double best = 0;
            rx = x; ry = y;
            foreach (var c in Near(x, y, z, CrownReach))
            {
                var d = c.Records;
                cell = c;
                for (int i = 0, n = c.Count; i < n; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    double cr = c.Crown[i], grow = TrimLean.CrownGrow(c.Trim, c.Lean, i, cr), r = cr + grow + 0.5;
                    if (Math.Abs(d[o] - x) > r || Math.Abs(d[o + 1] - y) > r) continue;
                    tree = i;
                    double k = TreeBrush.CrownOverlap(c.Species[i], d[o], d[o + 1], d[o + 2], d[o + 3], cr, x, y, z, contact, grow > 0 ? drawn : null, grow);
                    if (k > best)
                    {
                        best = k;
                        hit.Set(d[o], d[o + 1], d[o + 2], d[o + 3], cr, c.Species[i], k, contact.At, contact.R);
                    }
                }
            }
            return best > 0;
        }

        public void TreesNear(double x, double y, double r, CrownHit hit, Action<CrownHit> visit)
        {
            if (inst == null) return;
            foreach (var c in Near(x, y, double.NaN, r))
            {
                var d = c.Records;
                for (int i = 0, n = c.Count; i < n; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    if (Math.Abs(d[o] - x) > r || Math.Abs(d[o + 1] - y) > r) continue;
                    hit.Set(d[o], d[o + 1], d[o + 2], d[o + 3], c.Crown[i], c.Species[i], 0, 0, 0);
                    visit(hit);
                }
            }
        }

        public bool TrunkAt(double x, double y, double z, double reach, CrownHit hit)
        {
            if (inst == null) return false;
            double best = double.PositiveInfinity;
            foreach (var c in Near(x, y, z, reach + 1))
            {
                var d = c.Records;
                for (int i = 0, n = c.Count; i < n; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    double h = d[o + 3];
                    if (Math.Abs(d[o] - x) > reach + 1 || Math.Abs(d[o + 1] - y) > reach + 1 || z < d[o + 2] - 1 || z > d[o + 2] + h) continue;
                    double gap = Geom2D.Length(d[o] - x, d[o + 1] - y) - Math.Max(0.15, h * 0.02);
                    if (gap < reach && gap < best)
                    {
                        best = gap;
                        hit.Set(d[o], d[o + 1], d[o + 2], h, c.Crown[i], c.Species[i], 1, z + 0.9, c.Crown[i]);
                    }
                }
            }
            return best < double.PositiveInfinity;
        }
    }
}
