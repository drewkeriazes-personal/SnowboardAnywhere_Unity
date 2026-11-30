using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// FEAT-437 (U-48): the tree wells (TS world/TreeWells.ts, FEAT-216) as the terrain draws them. <see cref="Sim"/> is the
    /// sim's <see cref="TreeWells"/>, the one the ridden <see cref="DemGround"/> adds (TerrainLod sets it on
    /// <see cref="TerrainMoguls.Ground"/>); it follows the rider each frame (<see cref="Follow"/>, TS wells.update). TS sinks
    /// each terrain vertex by the same texels in its vertex shader; here <see cref="Drawn"/>, a copy of them taken only
    /// between build batches, goes into the vertex heights of every chunk over the window (ChunkMesh.Build), and the
    /// chunks it touches are rebuilt. So at every vertex the drawn snow is the ridden snow, and the normals tilt into the well.
    /// </summary>
    public sealed class TerrainWells
    {
        /// <summary>the wells the sim rides (TS pack.wells): season with setSnow, as TS RideFrame does</summary>
        public readonly TreeWells Sim;
        /// <summary>the wells the chunks are built with; the workers read it, so it changes only while no build runs</summary>
        public readonly TreeWells Drawn = new TreeWells(null, null);
        bool changed;

        public TerrainWells(IWellGround ground, ITreeSource trees) { Sim = new TreeWells(ground, trees); }

        /// <summary>main thread, each frame: follow the rider (or the camera while it is detached), pack metres</summary>
        public void Follow(double x, double y) { if (Sim.update(x, y)) changed = true; }

        /// <summary>while no build runs: take the sim's latest stamp for drawing; the pack rect both windows cover (to rebuild), else false</summary>
        internal bool Take(out double x0, out double y0, out double x1, out double y1)
        {
            x0 = y0 = x1 = y1 = 0;
            if (!changed) return false;
            changed = false;
            bool had = !double.IsNaN(Drawn.x0);
            x0 = had ? Math.Min(Drawn.x0, Sim.x0) : Sim.x0;
            y0 = had ? Math.Min(Drawn.y0, Sim.y0) : Sim.y0;
            x1 = (had ? Math.Max(Drawn.x0, Sim.x0) : Sim.x0) + TreeWells.SIZE;
            y1 = (had ? Math.Max(Drawn.y0, Sim.y0) : Sim.y0) + TreeWells.SIZE;
            Array.Copy(Sim.data, Drawn.data, Sim.data.Length);
            Drawn.x0 = Sim.x0; Drawn.y0 = Sim.y0;
            return true;
        }
    }

    /// <summary>
    /// The trees the tree stream has built (U-44's TreeStream.Cells, keyed by cell), as TS Vegetation.forEachTree gives them
    /// to the wells: each tree's base, height, drawn crown radius and kit species.
    /// </summary>
    public sealed class TreeCellSource : ITreeSource
    {
        readonly Func<IReadOnlyDictionary<(int, int), TreeCell>> cells;
        readonly InstancesMeta inst;

        /// <summary>`cells`: the stream's cells now (null while it starts)</summary>
        public TreeCellSource(PackReader pack, Func<IReadOnlyDictionary<(int, int), TreeCell>> cells) { inst = pack.Meta.Instances; this.cells = cells; }

        public void forEachTree(double x0, double y0, double x1, double y1, TreeVisitor fn)
        {
            var all = cells();
            if (all == null || inst == null) return;
            double cs = inst.CellSize;
            int cx0 = (int)Math.Floor((x0 - inst.MinX) / cs), cx1 = (int)Math.Floor((x1 - inst.MinX) / cs);
            int cy0 = (int)Math.Floor((y0 - inst.MinY) / cs), cy1 = (int)Math.Floor((y1 - inst.MinY) / cs);
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (!all.TryGetValue((cx, cy), out var c)) continue;
                    var d = c.Records;
                    for (int i = 0, o = 0; i < c.Count; i++, o += PackReader.RecordFloats)
                        if (d[o] >= x0 && d[o] <= x1 && d[o + 1] >= y0 && d[o + 1] <= y1) fn(d[o], d[o + 1], d[o + 2], d[o + 3], c.Crown[i], c.Species[i]);
                }
        }
    }
}
