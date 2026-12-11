using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The stand's generated stems as trunks in the rider's collider, only in the cells near the rider (port of the solid
    /// stems in game/src/world/Vegetation.ts setSolid): a cell's stems (its records past <see cref="TreeCell.CrownCount"/>)
    /// are <see cref="ColliderFeed.Trunk"/>s while the cell's centre is within <see cref="Reach"/> plus 0.71 of a cell of
    /// the rider, as <see cref="TreeColliders"/> makes the pack's detected crowns. A cell the stream
    /// regenerates at another Forest density, or drops, takes its old stems out with it. Each cell is its own collider
    /// owner, so the pack trunks of the same cell stay.
    /// </summary>
    public sealed class StemColliders
    {
        /// <summary>m from the rider past a cell's half-diagonal: stems farther out are drawn but not solid</summary>
        public const double Reach = 150;

        readonly Func<IReadOnlyDictionary<(int, int), TreeCell>> _cells;
        readonly ColliderFeed _feed;
        /// <summary>the cells whose stems are in the collider, by key: the cell they came from (its owner key)</summary>
        readonly Dictionary<(int, int), TreeCell> _solid = new Dictionary<(int, int), TreeCell>();
        readonly List<(int, int)> _leaving = new List<(int, int)>();

        /// <param name="cells">the streamed tree cells (null until the forest's stream starts)</param>
        public StemColliders(Func<IReadOnlyDictionary<(int, int), TreeCell>> cells, ColliderFeed feed)
        {
            _cells = cells;
            _feed = feed;
        }

        /// <summary>how many cells have their stems in the collider</summary>
        public int SolidCells => _solid.Count;

        /// <summary>per frame, before the sim steps: the stems near the rider (pack m) in, the rest out</summary>
        public void Update(double x, double y)
        {
            var cells = _cells();
            _leaving.Clear();
            foreach (var kv in _solid)
                if (cells == null || !cells.TryGetValue(kv.Key, out var now) || now != kv.Value || !Near(now, x, y)) _leaving.Add(kv.Key);
            foreach (var key in _leaving) { _feed.Drop(_solid[key]); _solid.Remove(key); }
            if (cells == null) return;
            foreach (var kv in cells)
            {
                var c = kv.Value;
                if (c.StemCount == 0 || _solid.ContainsKey(kv.Key) || !Near(c, x, y)) continue;
                _solid.Add(kv.Key, c);
                var d = c.Records;
                for (int i = c.CrownCount * PackReader.RecordFloats; i < d.Length; i += PackReader.RecordFloats)
                    _feed.Trunk(c, d[i], d[i + 1], d[i + 2], d[i + 3]);
            }
        }

        static bool Near(TreeCell c, double x, double y)
        {
            double dx = c.MinX + c.Size / 2 - x, dy = c.MinY + c.Size / 2 - y;
            return Math.Sqrt(dx * dx + dy * dy) - c.Size * 0.71 < Reach;
        }
    }
}
