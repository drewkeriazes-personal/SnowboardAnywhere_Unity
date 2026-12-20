using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>
    /// FEAT-443 (U-54): a mesh laid on the drawn terrain (<see cref="TerrainLod.SurfaceHeight"/>, U-41) and kept on it as
    /// the LOD changes. Each vertex has a pack x, y and its own z for where nothing is drawn; its height is the surface
    /// there plus `lift` (with `atLeastOwn`, never below its own z: the piste overlay's max(z, ground)). Vertices sit in
    /// 128 m buckets, and each frame only the buckets under chunks that came, went or were rebuilt in place
    /// (<see cref="TerrainLod.ChunkRebuilt"/>; their rect grown by one grid step, which covers a neighbour's stitched edge)
    /// are draped again. TS rebuilt the ribbons when fine tiles landed, against the finest loaded heights; this follows
    /// what is drawn, so a ribbon never floats over or sinks under a coarse chunk. Dispose it to stop following the terrain.
    /// </summary>
    public sealed class Drape : IDisposable
    {
        const double Bucket = 128;

        public readonly Mesh mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        readonly TerrainLod terrain;
        readonly double[] px, py, own;
        readonly double lift;
        readonly bool atLeastOwn, normals;
        readonly Vector3[] verts, nors;
        readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>();
        readonly double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        HashSet<TerrainChunk> drawn = new HashSet<TerrainChunk>(), drawnNow = new HashSet<TerrainChunk>();
        // bucket keys to drape again; a set of the drape's own buckets, so rebuilds while no Update runs (the overlay
        // hidden) stay bounded
        readonly HashSet<long> dirty = new HashSet<long>();
        readonly double[] n3 = new double[3];

        /// <summary>
        /// vertices at pack (x[i], y[i]) with their own heights z[i], laid on <paramref name="terrain"/>; `normals`: the
        /// ground normal there (else none)
        /// </summary>
        public Drape(TerrainLod terrain, IList<double> x, IList<double> y, IList<double> z, IList<Color> color, IList<int> index,
            MeshTopology topology, double lift, bool atLeastOwn, bool normals)
        {
            int n = x.Count;
            px = new double[n]; py = new double[n]; own = new double[n];
            verts = new Vector3[n]; nors = normals ? new Vector3[n] : null;
            this.terrain = terrain;
            this.lift = lift; this.atLeastOwn = atLeastOwn; this.normals = normals;
            for (int i = 0; i < n; i++)
            {
                px[i] = x[i]; py[i] = y[i]; own[i] = z[i];
                minX = Math.Min(minX, px[i]); minY = Math.Min(minY, py[i]); maxX = Math.Max(maxX, px[i]); maxY = Math.Max(maxY, py[i]);
                long k = Key(Math.Floor(px[i] / Bucket), Math.Floor(py[i] / Bucket));
                if (!buckets.TryGetValue(k, out var l)) buckets[k] = l = new List<int>();
                l.Add(i);
                verts[i] = Local(px[i], py[i], double.IsNaN(own[i]) ? 0 : own[i] + lift);
                if (normals) nors[i] = Vector3.up;
            }
            mesh.SetVertices(verts);
            if (normals) mesh.SetNormals(nors);
            var cols = new Color[n];
            color.CopyTo(cols, 0);
            mesh.SetColors(cols);
            var idx = new int[index.Count];
            index.CopyTo(idx, 0);
            mesh.SetIndices(idx, topology, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f); // drawn wherever it is; culling a whole network buys nothing
            dirty.UnionWith(buckets.Keys); // the first Update drapes everything
            terrain.ChunkRebuilt += Dirty;
        }

        public void Dispose() => terrain.ChunkRebuilt -= Dirty;

        static long Key(double bx, double by) => ((long)bx << 32) ^ (uint)(int)by;

        /// <summary>
        /// Mesh space: pack metres about the pack origin, x east, y up, z north; the owner's transform sits at
        /// WorldFrame.ToUnity(0, 0, 0)
        /// </summary>
        static Vector3 Local(double x, double y, double z) => new Vector3((float)x, (float)z, (float)y);

        /// <summary>drape again where the drawn chunks changed or were rebuilt since the last call; true when the mesh changed</summary>
        public bool Update(Func<double, double, double[], double[]> groundNormal)
        {
            drawnNow.Clear();
            foreach (var c in terrain.Shown) drawnNow.Add(c);
            foreach (var c in drawnNow) if (!drawn.Contains(c)) Dirty(c);
            foreach (var c in drawn) if (!drawnNow.Contains(c)) Dirty(c);
            (drawn, drawnNow) = (drawnNow, drawn);
            if (dirty.Count == 0) return false;
            foreach (long k in dirty)
                foreach (int v in buckets[k]) Place(v, groundNormal);
            dirty.Clear();
            mesh.SetVertices(verts);
            if (normals) mesh.SetNormals(nors);
            return true;
        }

        /// <summary>mark the buckets under a chunk's rect grown by one grid step (a neighbour's stitched edge)</summary>
        void Dirty(TerrainChunk c)
        {
            double ax = Math.Max(c.MinX - c.Res, minX), ay = Math.Max(c.MinY - c.Res, minY);
            double bx = Math.Min(c.MinX + c.Size + c.Res, maxX), by = Math.Min(c.MinY + c.Size + c.Res, maxY);
            if (ax > bx || ay > by) return;
            for (double j = Math.Floor(ay / Bucket); j <= Math.Floor(by / Bucket); j++)
                for (double i = Math.Floor(ax / Bucket); i <= Math.Floor(bx / Bucket); i++)
                {
                    long k = Key(i, j);
                    if (buckets.ContainsKey(k)) dirty.Add(k);
                }
        }

        void Place(int v, Func<double, double, double[], double[]> groundNormal)
        {
            double h = terrain.SurfaceHeight(px[v], py[v]);
            double z = double.IsNaN(h) ? own[v] : atLeastOwn && !(own[v] <= h) ? own[v] : h; // NaN own: the surface
            verts[v] = Local(px[v], py[v], z + lift);
            if (normals) nors[v] = WorldFrame.Dir(groundNormal(px[v], py[v], n3));
        }

        /// <summary>the owner's position for the mesh space above, followed each frame (the frame origin may move)</summary>
        public static Vector3 Anchor => WorldFrame.ToUnity(0, 0, 0);
    }
}
