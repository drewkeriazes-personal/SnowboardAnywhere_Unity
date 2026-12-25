using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// Which squares of woodwork to have round the camera, and what becomes of each one asked for. It decides; its owner builds
    /// on a worker, uploads and draws. Called from one thread.
    /// </summary>
    public sealed class NearTiles
    {
        /// <summary>
        /// how far off (m, to a square's middle) its woodwork has faded out: 100 m from its nearest building, where a bracket is
        /// a pixel and a half at 1080p, and half the square's diagonal
        /// </summary>
        public const double Shown = 145;
        /// <summary>the share of <see cref="Shown"/> at which it starts to fade</summary>
        public const double Whole = 0.85;
        /// <summary>built this far ahead and dropped this far behind (m), over Shown</summary>
        const double Ahead = 60, Behind = 110;

        readonly Dictionary<(int x, int y), List<BuildingPlan>> _all = new Dictionary<(int, int), List<BuildingPlan>>();
        /// <summary>asked for, and not dropped since</summary>
        readonly HashSet<(int x, int y)> _held = new HashSet<(int, int)>();

        public NearTiles(BuildingMesh town)
        {
            foreach (var (key, plans) in town.Binned(BuildingMesh.TileSize)) _all[key] = plans;
        }

        public IReadOnlyList<BuildingPlan> Plans((int x, int y) key) => _all[key];

        /// <summary>is a square asked for still wanted? A build that ends after its square was dropped is thrown away</summary>
        public bool Holds((int x, int y) key) => _held.Contains(key);

        /// <summary>the camera is at (x, y), pack metres: the squares to build now, nearest first, and the ones to drop</summary>
        public void Follow(double x, double y, List<(int x, int y)> build, List<(int x, int y)> drop)
        {
            build.Clear();
            drop.Clear();
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y)) return;
            foreach (var k in _held) if (Away(k, x, y) > Shown + Behind) drop.Add(k);
            foreach (var k in drop) _held.Remove(k);
            const double Size = BuildingMesh.TileSize, Reach = Shown + Ahead;
            for (int i = (int)Math.Floor((x - Reach) / Size); i <= (int)Math.Floor((x + Reach) / Size); i++)
                for (int j = (int)Math.Floor((y - Reach) / Size); j <= (int)Math.Floor((y + Reach) / Size); j++)
                    if (_all.ContainsKey((i, j)) && !_held.Contains((i, j)) && Away((i, j), x, y) < Reach) build.Add((i, j));
            build.Sort((a, b) => Away(a, x, y).CompareTo(Away(b, x, y)));
            foreach (var k in build) _held.Add(k);
        }

        /// <summary>every square let go (Low, or the end)</summary>
        public void Clear() => _held.Clear();

        static double Away((int x, int y) k, double x, double y)
        {
            double dx = (k.x + 0.5) * BuildingMesh.TileSize - x, dy = (k.y + 0.5) * BuildingMesh.TileSize - y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
