using System;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>A chunk of the quadtree, for hooks: where it is, its level, and what it draws (TerrainChunk.Unity.cs: its renderer).</summary>
    public sealed partial class TerrainChunk
    {
        public readonly int Level, X, Y;
        /// <summary>pack metres: south-west corner, side, grid spacing</summary>
        public readonly double MinX, MinY, Size, Res;

        internal enum State { None, Building, Ready, Built }
        internal State state;
        internal int lastUsed, shownFrame = -1, retryAfter;
        internal bool on, failed, stale, rebuilding; // stale: built with an older mogul season or tree wells, rebuilt (rebuilding) while it stays drawn
        internal int season; // the TerrainMoguls.Season its last build started with
        internal bool covered; // the cover levels were in when its last build started (chunks without the mask read them)
        internal double dist;
        internal float missed; // ChunkMesh.Output.Missed of its last build, m
        internal readonly ChunkMesh.Output built = new ChunkMesh.Output();
        // the perimeter and skirt vertices as uploaded (stitched); the grid heights in gridH are the chunk's own
        internal TerrainVertex[] ring;
        // built.Grid as uploaded: a rebuild's worker writes built.Grid while the old grid is still drawn
        internal float[] gridH;
        // the perimeter heights at their grid places on the drawn surface (SurfaceHeight; stitched vertices snap on the GPU)
        internal float[] ringH;
        internal uint stitch;

        internal TerrainChunk(int level, int x, int y, double minX, double minY, double size)
        {
            Level = level; X = x; Y = y; MinX = minX; MinY = minY; Size = size; Res = size / ChunkMesh.N;
        }

        /// <summary>built and uploaded (it may be rebuilding while it stays drawn)</summary>
        public bool IsBuilt => state == State.Built;

        /// <summary>the perimeter (<see cref="ChunkMesh.Ring"/>) and skirt vertices as drawn, stitched to coarser neighbours</summary>
        public ReadOnlySpan<TerrainVertex> Edge => ring;
    }
}
