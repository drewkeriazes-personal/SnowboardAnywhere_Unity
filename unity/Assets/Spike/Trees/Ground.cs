using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>
    /// The simplest ground under the spike's trees: 1 km chunks of PackReader DEM heights, 4 m near the camera, 16 m to
    /// 4 km and 64 m beyond, with skirts over the cracks. A stand-in only; U-14 puts the trees on U-11's terrain.
    /// </summary>
    public static class Ground
    {
        const float Chunk = 1000, Skirt = 25;

        static void LoadTiles(HeightSet s, double x0, double y0, double x1, double y1)
        {
            if (s == null) return;
            double t = s.Meta.Res * s.Meta.TileSize;
            for (int ty = Math.Max(0, (int)Math.Floor((y0 - s.Meta.MinY) / t)); ty <= Math.Min(s.Meta.TilesY - 1, (int)Math.Floor((y1 - s.Meta.MinY) / t)); ty++)
                for (int tx = Math.Max(0, (int)Math.Floor((x0 - s.Meta.MinX) / t)); tx <= Math.Min(s.Meta.TilesX - 1, (int)Math.Floor((x1 - s.Meta.MinX) / t)); tx++)
                    s.LoadTile(tx, ty);
        }

        /// <summary>Meshes in the Unity frame (pack x, z, y) covering <paramref name="reach"/> m round (cx, cy)</summary>
        public static List<Mesh> Build(PackReader pack, double cx, double cy, double reach)
        {
            LoadTiles(pack.Fine, cx - 1300, cy - 1300, cx + 1300, cy + 1300);
            foreach (var s in new[] { pack.Coarse, pack.Mid, pack.Far }) LoadTiles(s, cx - reach, cy - reach, cx + reach, cy + reach);

            int i0 = (int)Math.Floor((cx - reach) / Chunk), i1 = (int)Math.Floor((cx + reach) / Chunk);
            int j0 = (int)Math.Floor((cy - reach) / Chunk), j1 = (int)Math.Floor((cy + reach) / Chunk);
            int ni = i1 - i0 + 1, count = ni * (j1 - j0 + 1);
            var verts = new Vector3[count][];
            var steps = new int[count];
            Parallel.For(0, count, k =>
            {
                double x0 = (i0 + k % ni) * Chunk, y0 = (j0 + k / ni) * Chunk;
                double dx = Math.Max(0, Math.Max(x0 - cx, cx - x0 - Chunk)), dy = Math.Max(0, Math.Max(y0 - cy, cy - y0 - Chunk));
                double d = Math.Sqrt(dx * dx + dy * dy);
                int n = (int)(Chunk / (d < 1200 ? 4 : d < 4000 ? 16 : 64)) + 1;
                double step = Chunk / (n - 1);
                var v = new Vector3[n * n];
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        double x = x0 + i * step, y = y0 + j * step;
                        v[j * n + i] = new Vector3((float)x, (float)pack.DemHeight(x, y), (float)y);
                    }
                verts[k] = v; steps[k] = n;
            });

            var meshes = new List<Mesh>();
            for (int k = 0; k < count; k++) meshes.Add(MakeMesh(verts[k], steps[k]));
            return meshes;
        }

        static Mesh MakeMesh(Vector3[] grid, int n)
        {
            var v = new List<Vector3>(grid);
            var tri = new List<int>();
            for (int j = 0; j < n - 1; j++)
                for (int i = 0; i < n - 1; i++)
                {
                    int a = j * n + i;
                    tri.AddRange(new[] { a, a + n, a + 1, a + 1, a + n, a + n + 1 });
                }
            // the border, all the way round, each vertex with one dropped Skirt m below it; both windings, so it shows from either side
            var ring = new List<int>();
            for (int i = 0; i < n - 1; i++) ring.Add(i);
            for (int j = 0; j < n - 1; j++) ring.Add(j * n + n - 1);
            for (int i = n - 1; i > 0; i--) ring.Add((n - 1) * n + i);
            for (int j = n - 1; j > 0; j--) ring.Add(j * n);
            int s0 = v.Count;
            foreach (int r in ring) v.Add(grid[r] - new Vector3(0, Skirt, 0));
            for (int q = 0; q < ring.Count; q++)
            {
                int a = ring[q], b = ring[(q + 1) % ring.Count], a2 = s0 + q, b2 = s0 + (q + 1) % ring.Count;
                tri.AddRange(new[] { a, b, b2, a, b2, a2, a, b2, b, a, a2, b2 });
            }
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
