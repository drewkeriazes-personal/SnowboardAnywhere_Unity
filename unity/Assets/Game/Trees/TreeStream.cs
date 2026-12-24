using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-44: the tree cells round the streaming focus and the look-ahead point, built off the main thread by
    /// <see cref="TreeGenerator"/> the way TS Vegetation streams them: every cell within <see cref="Reach"/> m with its
    /// detected crowns, and the stand's stems at <see cref="Forest"/> density in cells within <see cref="StemReach"/> m (kept
    /// until <see cref="StemHyst"/> m farther, so a cell does not regenerate at each crossing; the shaders hand every stem
    /// over to the crowns by <see cref="StemReach"/>, so a stem past it never draws, TreeBands.StemFade). U-45 draws
    /// <see cref="Cells"/> and listens to <see cref="CellReady"/> and <see cref="CellDropped"/>. A new
    /// <see cref="TreeGenerator.Burial"/> builds every held cell again.
    /// </summary>
    public sealed partial class TreeStream
    {
        public readonly TreeGenerator Generator;
        /// <summary>
        /// m from the nearer stream point: the far edge cells load to (TS High: 9000 + the 700 m tail + 250 m ahead), where
        /// the stems stop (1500 + 1000), their hysteresis
        /// </summary>
        public double Reach = 9950, StemReach = 2500, StemHyst = 250;
        /// <summary>the Forest setting (TS setStandDensity): the share of the stand density drawn as stems, 0..1</summary>
        public double Forest = 1;

        /// <summary>main thread, from Update: a cell's trees are in, new or regenerated at another density (a regenerated cell replaces the one under its key)</summary>
        public event Action<TreeCell> CellReady;
        /// <summary>main thread, from Update: a cell left the reach</summary>
        public event Action<TreeCell> CellDropped;

        public IReadOnlyDictionary<(int, int), TreeCell> Cells => cells;
        /// <summary>cells building on the thread pool</summary>
        public int Building => building.Count;

        readonly Dictionary<(int, int), TreeCell> cells = new Dictionary<(int, int), TreeCell>();
        readonly Dictionary<(int, int), (double density, Task<TreeCell> task)> building = new Dictionary<(int, int), (double, Task<TreeCell>)>();
        /// <summary>a failed build is tried again this many updates later (the terrain's RetryFrames), MaxTries times in all</summary>
        const int RetryUpdates = 120, MaxTries = 3;
        /// <summary>
        /// the density a cell's build last failed at, how often, and the update its next try waits for. After MaxTries it is
        /// left until the wanted density changes: a bad .bin or stand PNG would be read again for ever
        /// </summary>
        readonly Dictionary<(int, int), (double density, int tries, long retryAt)> failed =
            new Dictionary<(int, int), (double, int, long)>();
        long updates;
        /// <summary>
        /// the density each held cell was asked for. A cell's own Density is 0 when its stand gave no stems (no stand image,
        /// or one with no forest), so comparing that with the wanted density rebuilt such a cell every frame (U-45, bigsky)
        /// </summary>
        readonly Dictionary<(int, int), double> asked = new Dictionary<(int, int), double>();
        readonly List<(int cx, int cy)> all;
        readonly List<(int, int)> scratch = new List<(int, int)>();

        public TreeStream(TreeGenerator generator)
        {
            Generator = generator;
            all = new List<(int, int)>(generator.Cells());
        }

        /// <summary>
        /// per frame, with the focus (x, y) and the look-ahead point (pack m): start the builds now in reach of either, hand
        /// over the finished ones, drop the cells out of reach of both
        /// </summary>
        public void Update(double x, double y, double aheadX, double aheadY)
        {
            var inst = Generator.Pack.Meta.Instances;
            if (inst == null) return; // a pack with no instances: no cells
            updates++;
            double cs = inst.CellSize;
            double Near(double minX, double minY, double size) =>
                Math.Min(RecordCells.SquareDistance(minX, minY, size, x, y), RecordCells.SquareDistance(minX, minY, size, aheadX, aheadY));
            foreach (var (cx, cy) in all)
            {
                double minX = inst.MinX + cx * cs, minY = inst.MinY + cy * cs;
                double d = Near(minX, minY, cs);
                var key = (cx, cy);
                bool have = asked.TryGetValue(key, out var held);
                if (d > Reach) continue;
                double want = d < (have && held > 0 ? StemReach + StemHyst : StemReach) ? Forest : 0;
                if (building.TryGetValue(key, out var b)) { if (b.density == want) continue; }
                // a held cell sunk into another snowpack builds again (one that finishes in the old one, on the next update)
                else if (have && held == want && cells[key].Burial == Generator.Burial
                    || failed.TryGetValue(key, out var f) && f.density == want && (f.tries >= MaxTries || updates < f.retryAt)) continue;
                building[key] = (want, Task.Run(() => Generator.Build(cx, cy, want, trim: want > 0)));
            }
            scratch.Clear();
            foreach (var kv in building) if (kv.Value.task.IsCompleted) scratch.Add(kv.Key);
            foreach (var key in scratch)
            {
                var (density, t) = building[key];
                building.Remove(key);
                if (t.Status != TaskStatus.RanToCompletion)
                {
                    int tries = failed.TryGetValue(key, out var f) && f.density == density ? f.tries + 1 : 1;
                    failed[key] = (density, tries, updates + RetryUpdates);
                    if (tries == 1) Report(t.Exception?.GetBaseException() ?? new TaskCanceledException(t));
                    continue;
                }
                failed.Remove(key);
                cells[key] = t.Result;
                asked[key] = density;
                CellReady?.Invoke(t.Result);
            }
            scratch.Clear();
            foreach (var kv in cells)
            {
                var c = kv.Value;
                if (Near(c.MinX, c.MinY, c.Size) > Reach + StemHyst) scratch.Add(kv.Key);
            }
            foreach (var key in scratch) { CellDropped?.Invoke(cells[key]); cells.Remove(key); asked.Remove(key); }
        }

        /// <summary>a cell build's first failure, for the Unity log (TreeStream.Unity.cs)</summary>
        static partial void Report(Exception e);
    }
}
