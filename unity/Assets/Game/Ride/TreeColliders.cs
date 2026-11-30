using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: the pack's trees as trunks in the collider, a cell at a time, the way TS Vegetation feeds it: each record
    /// (x, y, z, h, ...) is a cylinder of radius max(0.15, 0.02 h) from z - 1 to z + h, kind 0; a cell is in while its
    /// centre is within Reach plus 0.71 of a cell of the rider, and dropping it takes out only its own trunks (BUG-082).
    /// Reads are synchronous (a short hitch when a cell comes in); the far crowns (farTrees/) stand outside the pack and
    /// are never solid.
    /// </summary>
    public sealed class TreeColliders
    {
        /// <summary>m past a cell's half-diagonal; Vegetation keeps cells to its draw distance, the trunks only matter near</summary>
        public double Reach = 600;

        readonly PackReader pack;
        readonly ColliderFeed feed;
        readonly InstancesMeta inst;
        readonly HashSet<string> listed;
        /// <summary>the cells in, by index: their key (the feed owner) and centre</summary>
        readonly Dictionary<(int, int), (string key, double x, double y)> loaded = new Dictionary<(int, int), (string, double, double)>();
        readonly List<(int, int)> leaving = new List<(int, int)>();

        public TreeColliders(PackReader pack, ColliderFeed feed)
        {
            this.pack = pack; this.feed = feed;
            inst = pack.Meta.Instances;
            if (inst?.TreeCells != null) listed = new HashSet<string>(inst.TreeCells);
        }

        public int CellCount => loaded.Count;

        /// <summary>bring in the cells near (x, y) and drop the ones the rider has left</summary>
        public void Stream(double x, double y)
        {
            if (inst == null) return;
            double cs = inst.CellSize, r = Reach + cs * 0.71;
            leaving.Clear();
            foreach (var c in loaded) if (!Near(c.Value.x, c.Value.y, x, y, r)) leaving.Add(c.Key);
            foreach (var c in leaving) { feed.Drop(loaded[c].key); loaded.Remove(c); }
            int cx0 = Math.Max(0, (int)Math.Floor((x - r - inst.MinX) / cs)), cx1 = Math.Min(inst.CellsX - 1, (int)Math.Floor((x + r - inst.MinX) / cs));
            int cy0 = Math.Max(0, (int)Math.Floor((y - r - inst.MinY) / cs)), cy1 = Math.Min(inst.CellsY - 1, (int)Math.Floor((y + r - inst.MinY) / cs));
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    double ccx = inst.MinX + (cx + 0.5) * cs, ccy = inst.MinY + (cy + 0.5) * cs;
                    if (loaded.ContainsKey((cx, cy)) || !Near(ccx, ccy, x, y, r)) continue;
                    string key = $"{cx}_{cy}";
                    if (listed != null && !listed.Contains(key)) continue;
                    var d = pack.ReadRecords("trees", key); // read first: a cell that throws is not marked loaded, so it is retried
                    loaded.Add((cx, cy), (key, ccx, ccy));
                    for (int i = 0; i < d.Length; i += PackReader.RecordFloats)
                    {
                        double h = d[i + 3];
                        feed.Cylinder(key, d[i], d[i + 1], Math.Max(0.15, h * 0.02), d[i + 2] - 1, d[i + 2] + h);
                    }
                }
        }

        static bool Near(double cx, double cy, double x, double y, double r) => Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) <= r;
    }
}
