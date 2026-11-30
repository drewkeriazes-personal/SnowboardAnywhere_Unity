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
    /// 128 m buckets, and each frame only the buckets under chunks that came or went (their rect grown by one grid step,
    /// which covers a neighbour's stitched edge) are draped again. TS rebuilt the ribbons when fine tiles landed, against
    /// the finest loaded heights; this follows what is drawn, so a ribbon never floats over or sinks under a coarse chunk.
    /// </summary>
    public sealed class Drape
    {
        const double Bucket = 128;

        public readonly Mesh mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        readonly double[] px, py, own;
        readonly double lift;
        readonly bool atLeastOwn, normals;
        readonly Vector3[] verts, nors;
        readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>();
        readonly double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        HashSet<TerrainChunk> drawn = new HashSet<TerrainChunk>(), drawnNow = new HashSet<TerrainChunk>();
        readonly List<(double x0, double y0, double x1, double y1)> dirty = new List<(double, double, double, double)>();
        readonly double[] n3 = new double[3];
        bool first = true;

        /// <summary>vertices at pack (x[i], y[i]) with their own heights z[i]; `normals`: the ground normal there (else none)</summary>
        public Drape(IList<double> x, IList<double> y, IList<double> z, IList<Color> color, IList<int> index, MeshTopology topology, double lift, bool atLeastOwn, bool normals)
        {
            int n = x.Count;
            px = new double[n]; py = new double[n]; own = new double[n];
            verts = new Vector3[n]; nors = normals ? new Vector3[n] : null;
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
        }

        static long Key(double bx, double by) => ((long)bx << 32) ^ (uint)(int)by;

        /// <summary>
        /// Mesh space: pack metres about the pack origin, x east, y up, z north; the owner's transform sits at
        /// WorldFrame.ToUnity(0, 0, 0)
        /// </summary>
        static Vector3 Local(double x, double y, double z) => new Vector3((float)x, (float)z, (float)y);

        /// <summary>drape again where the drawn chunks changed since the last call; true when the mesh changed</summary>
        public bool Update(TerrainLod terrain, Func<double, double, double[], double[]> groundNormal)
        {
            dirty.Clear();
            drawnNow.Clear();
            foreach (var c in terrain.Shown) drawnNow.Add(c);
            foreach (var c in drawnNow) if (!drawn.Contains(c)) Dirty(c);
            foreach (var c in drawn) if (!drawnNow.Contains(c)) Dirty(c);
            (drawn, drawnNow) = (drawnNow, drawn);
            if (first) { first = false; dirty.Clear(); dirty.Add((minX, minY, maxX, maxY)); }
            if (dirty.Count == 0 || verts.Length == 0) return false;
            int changed = 0;
            foreach (var (x0, y0, x1, y1) in dirty)
            {
                double ax = Math.Max(x0, minX), ay = Math.Max(y0, minY), bx = Math.Min(x1, maxX), by = Math.Min(y1, maxY);
                if (ax > bx || ay > by) continue;
                for (double j = Math.Floor(ay / Bucket); j <= Math.Floor(by / Bucket); j++)
                    for (double i = Math.Floor(ax / Bucket); i <= Math.Floor(bx / Bucket); i++)
                        if (buckets.TryGetValue(Key(i, j), out var l))
                            foreach (int v in l) { Place(v, terrain, groundNormal); changed++; }
            }
            if (changed == 0) return false;
            mesh.SetVertices(verts);
            if (normals) mesh.SetNormals(nors);
            return true;
        }

        void Dirty(TerrainChunk c) => dirty.Add((c.MinX - c.Res, c.MinY - c.Res, c.MinX + c.Size + c.Res, c.MinY + c.Size + c.Res));

        void Place(int v, TerrainLod terrain, Func<double, double, double[], double[]> groundNormal)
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
