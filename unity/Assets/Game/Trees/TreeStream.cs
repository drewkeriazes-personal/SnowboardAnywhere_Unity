using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-44: the tree cells round the camera, built off the main thread by <see cref="TreeGenerator"/> the way TS Vegetation
    /// streams them: every cell within <see cref="Reach"/> m with its detected crowns, and the stand's stems at
    /// <see cref="Forest"/> density in cells within <see cref="StemReach"/> m (kept until <see cref="StemHyst"/> m farther, so a
    /// cell does not regenerate at each crossing). U-45 draws <see cref="Cells"/> and listens to <see cref="CellReady"/> and
    /// <see cref="CellDropped"/>; <see cref="Instance"/> puts one tree in the Unity frame.
    /// </summary>
    public sealed class TreeStream
    {
        public readonly TreeGenerator Generator;
        /// <summary>m from the camera: the far edge cells load to (TS High: 9000 + the 700 m tail + 250 m ahead), where the stems stop (1500 + 1000), their hysteresis</summary>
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
        /// <summary>the density a cell's build last failed at: not retried (a bad .bin or stand PNG would re-read and log every frame) until the wanted density changes</summary>
        readonly Dictionary<(int, int), double> failed = new Dictionary<(int, int), double>();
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

        /// <summary>per frame, with the camera in pack metres: start the builds the camera now asks for, hand over the finished ones, drop the cells out of reach</summary>
        public void Update(double camX, double camY)
        {
            var inst = Generator.Pack.Meta.Instances;
            if (inst == null) return; // a pack with no instances: no cells
            double cs = inst.CellSize;
            foreach (var (cx, cy) in all)
            {
                double minX = inst.MinX + cx * cs, minY = inst.MinY + cy * cs;
                double dx = Math.Max(0, Math.Max(minX - camX, camX - minX - cs)), dy = Math.Max(0, Math.Max(minY - camY, camY - minY - cs));
                double d = Math.Sqrt(dx * dx + dy * dy);
                var key = (cx, cy);
                bool have = asked.TryGetValue(key, out var held);
                if (d > Reach) continue;
                double want = d < (have && held > 0 ? StemReach + StemHyst : StemReach) ? Forest : 0;
                if (building.TryGetValue(key, out var b)) { if (b.density == want) continue; }
                else if (have && held == want || failed.TryGetValue(key, out var f) && f == want) continue;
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
                    failed[key] = density;
                    Debug.LogException(t.Exception?.GetBaseException() ?? new TaskCanceledException(t));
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
                double dx = Math.Max(0, Math.Max(c.MinX - camX, camX - c.MinX - c.Size)), dy = Math.Max(0, Math.Max(c.MinY - camY, camY - c.MinY - c.Size));
                if (Math.Sqrt(dx * dx + dy * dy) > Reach + StemHyst) scratch.Add(kv.Key);
            }
            foreach (var key in scratch) { CellDropped?.Invoke(cells[key]); cells.Remove(key); asked.Remove(key); }
        }

        /// <summary>
        /// Tree i of a cell in the Unity frame: its base (sunk 0.3 m, as TS draws it), its yaw as degrees about Unity +y and
        /// its scale (crown radius across, height up). TS yaws are three.js angles about +y with z = -north; Unity's z is
        /// north, so the angle flips sign (and a mesh built in three.js coordinates flips z).
        /// </summary>
        public static (Vector3 pos, float yawDeg, Vector2 scale) Instance(TreeCell c, int i)
        {
            var d = c.Records;
            int o = i * 6;
            return (WorldFrame.ToUnity(d[o], d[o + 1], d[o + 2] - 0.3), -c.Yaw[i] * Mathf.Rad2Deg, new Vector2(c.Crown[i], d[o + 3]));
        }
    }
}
