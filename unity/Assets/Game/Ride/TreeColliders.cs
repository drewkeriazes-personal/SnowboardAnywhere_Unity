using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: the pack's trees as trunks in the collider, a cell at a time, the way TS Vegetation feeds it: each record
    /// (x, y, z, h, ...) is a cylinder of radius max(0.15, 0.02 h) from z - 1 to z + h, kind 0; a cell is in while its
    /// centre is within Reach plus 0.71 of a cell of the rider, and dropping it takes out only its own trunks (BUG-082).
    /// Reads are synchronous (a short hitch when a cell comes in); the far crowns (farTrees/) stand outside the pack and
    /// are never solid. With a <see cref="Burial"/> each trunk sinks by the snowpack at its base, as the drawn trees do, and
    /// with a <see cref="Cut"/> the trees that are not drawn are not solid.
    /// </summary>
    public sealed class TreeColliders
    {
        /// <summary>m past a cell's half-diagonal; Vegetation keeps cells to its draw distance, the trunks only matter near</summary>
        public double Reach { get; set; } = 600;

        readonly PackReader _pack;
        readonly ColliderFeed _feed;
        readonly InstancesMeta _inst;
        readonly HashSet<string> _listed;
        /// <summary>the cells in, by index: their key (the feed owner) and centre</summary>
        readonly Dictionary<(int, int), (string key, double x, double y)> _loaded = new Dictionary<(int, int), (string, double, double)>();
        readonly List<(int, int)> _leaving = new List<(int, int)>();

        public TreeColliders(PackReader pack, ColliderFeed feed)
        {
            _pack = pack; _feed = feed;
            _inst = pack.Meta.Instances;
            if (_inst?.TreeCells != null) _listed = new HashSet<string>(_inst.TreeCells);
        }

        public int CellCount => _loaded.Count;

        TreeBurial _burial;

        /// <summary>the snowpack the trunks sink into, as the drawn trees' (null: none); a new one reads the cells in again</summary>
        public TreeBurial Burial
        {
            get => _burial;
            set
            {
                if (value == _burial) return;
                _burial = value;
                DropAll();
            }
        }

        Func<float[], float[]> _cut;

        /// <summary>a cell's records to the ones that stand, as the drawn trees' (null: all); a new one reads the cells in again</summary>
        public Func<float[], float[]> Cut
        {
            get => _cut;
            set
            {
                _cut = value;
                DropAll();
            }
        }

        /// <summary>every trunk out; the next Stream reads the cells in again</summary>
        void DropAll()
        {
            foreach (var c in _loaded.Values) _feed.Drop(c.key);
            _loaded.Clear();
        }

        /// <summary>bring in the cells near (x, y) and drop the ones the rider has left</summary>
        public void Stream(double x, double y)
        {
            if (_inst == null) return;
            double cs = _inst.CellSize, r = Reach + cs * 0.71;
            _leaving.Clear();
            foreach (var c in _loaded) if (!Near(c.Value.x, c.Value.y, x, y, r)) _leaving.Add(c.Key);
            foreach (var c in _leaving) { _feed.Drop(_loaded[c].key); _loaded.Remove(c); }
            int cx0 = Math.Max(0, (int)Math.Floor((x - r - _inst.MinX) / cs)), cx1 = Math.Min(_inst.CellsX - 1, (int)Math.Floor((x + r - _inst.MinX) / cs));
            int cy0 = Math.Max(0, (int)Math.Floor((y - r - _inst.MinY) / cs)), cy1 = Math.Min(_inst.CellsY - 1, (int)Math.Floor((y + r - _inst.MinY) / cs));
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    double ccx = _inst.MinX + (cx + 0.5) * cs, ccy = _inst.MinY + (cy + 0.5) * cs;
                    if (_loaded.ContainsKey((cx, cy)) || !Near(ccx, ccy, x, y, r)) continue;
                    string key = $"{cx}_{cy}";
                    if (_listed != null && !_listed.Contains(key)) continue;
                    var d = _pack.ReadRecords("trees", key); // read first: a cell that throws is not marked loaded, so it is retried
                    if (_cut != null) d = _cut(d); // on the bare ground, before the snow
                    if (_burial != null) d = _burial.Bury(d);
                    _loaded.Add((cx, cy), (key, ccx, ccy));
                    for (int i = 0; i < d.Length; i += PackReader.RecordFloats) _feed.Trunk(key, d[i], d[i + 1], d[i + 2], d[i + 3]);
                }
        }

        static bool Near(double cx, double cy, double x, double y, double r) => Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) <= r;
    }
}
